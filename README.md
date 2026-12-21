# Laboratório RabbitMQ

![ ](https://img.shields.io/badge/autor-Alex%20Junior-brightgreen)
![ ](https://img.shields.io/github/languages/count/silvaAlex/rabbitmq-lab)
![ ](https://img.shields.io/github/last-commit/silvaAlex/rabbitmq-lab)

## Objetivo

Demonstrar um fluxo de pedidos assíncrono com:

- desacoplamento por eventos e competing consumers;
- ACK, retry, DLQ e reprocessamento;
- idempotência por chave de negócio;
- publicação confiável com **Transactional Outbox** em PostgreSQL;
- observabilidade com OpenTelemetry e execução local via Docker Compose.

## Arquitetura

A API grava o pedido **e** o evento `OrderPlaced` na mesma transação PostgreSQL. Ela não fala com o RabbitMQ; quem publica é o `Outbox.Publisher`. Os workers consomem eventos, gravam resultados também via outbox e o `Order.Worker` consolida o estado do pedido na mesma transação da chave idempotente.

```mermaid
flowchart LR
    Client[Cliente] --> API[Order.Api]
    API --> DB[(PostgreSQL<br/>orders + outbox_messages)]
    DB --> PUB[Outbox.Publisher]
    PUB -->|OrderPlaced| RMQ((RabbitMQ))
    RMQ --> PW[Payment.Worker]
    RMQ --> IW[Inventory.Worker]
    RMQ --> NW[Notification.Worker]
    PW -->|PaymentApproved / PaymentFailed| DB
    IW -->|InventoryReserved / InventoryRejected| DB
    DB --> PUB
    PUB -->|resultados| RMQ
    RMQ --> OW[Order.Worker]
    OW --> DB
```

### Camadas (Clean Architecture)

- `Order.Api/Endpoints`: HTTP e DTOs.
- `Order.Api/Application/Orders`: caso de uso, comandos e contrato `IOrderRepository`.
- `Order.Api/Infrastructure/Orders`: persistência transacional (pedido + outbox).
- `Shared/Persistence`: stores reutilizáveis (outbox, idempotência, pedidos) e `IdempotentOutboxAppender`.
- `Workers`: consumers finos que delegam para services (`IdempotentOutboxAppender`, `OrderResultProcessor`).
- `Shared/Messaging` e `Shared/Observability`: configuração cross-cutting de RabbitMQ e telemetria.

## Fluxo de negócio

1. `POST /orders` cria o pedido com status `Pending` e grava `OrderPlaced` no outbox.
2. O publisher confirma a publicação no broker e marca a linha como processada.
3. Payment e Inventory gravam seus resultados no outbox de forma idempotente.
4. O publisher publica os resultados; `Order.Worker` atualiza `orders` na mesma transação da chave idempotente.
5. `Notification.Worker` reage a `OrderPlaced` e demonstra retry/DLQ.

### Eventos

`OrderPlaced`: `orderId`, `occurredAt`.

Eventos de resultado:

- `PaymentApproved`: `orderId`, `paymentId`, `occurredAt`.
- `PaymentFailed`: `orderId`, `reason`, `occurredAt`.
- `InventoryReserved`: `orderId`, `reservationId`, `occurredAt`.
- `InventoryRejected`: `orderId`, `reason`, `occurredAt`.

O `orderId` é a chave de correlação de negócio. O `id` da linha do outbox é reutilizado como `MessageId` do MassTransit, para que um reenvio após falha seja reconhecido como duplicata pelos consumers.

## Filas

| Fila | Consumer |
| --- | --- |
| `orders.payment` | `Payment.Worker` |
| `orders.inventory` | `Inventory.Worker` |
| `orders.update` | `Order.Worker` |
| `notifications` | `Notification.Worker` |

Exchanges e bindings são gerenciados pelo MassTransit. O publisher habilita **Publisher Confirmation**: `Publish()` só retorna após o broker confirmar a mensagem.

Consumers usam ack manual (`autoAck=false`, exposto como `ack_required=true` no broker): o MassTransit só confirma depois que `Consume()` termina. O prefetch é 5 em todos os endpoints, centralizado em `Shared.Messaging.DependencyInjection.DefaultPrefetchCount`.

### Versões de mensageria

- `MassTransit.RabbitMQ`: 8.5.11 (referência direta);
- `RabbitMQ.Client`: 7.2.2 (transitiva, usada pelo `MassTransit.RabbitMQ`);
- `RABBITMQ_USER` é a única variável de usuário do broker, compartilhada entre Compose e aplicação.

## Estado do pedido

```mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> PaymentApproved
    Pending --> PaymentFailed
    Pending --> InventoryReserved
    Pending --> InventoryRejected
    PaymentApproved --> Completed
    InventoryReserved --> Completed
    PaymentApproved --> CompensationPending
    InventoryRejected --> CompensationPending
    PaymentFailed --> CompensationPending
    CompensationPending --> Cancelled
    PaymentFailed --> Cancelled
```

Resultados fora de ordem são tratados: `Order.Worker` usa `payment_status` e `inventory_status` para decidir o status final.

## Outbox: como funciona

`outbox_messages` guarda `id`, `event_type`, `payload`, `occurred_at`, `processed_at`, `attempts`, `last_error`, `lease_owner`, `lease_until` e `quarantined_at`.

1. A API (ou worker) abre transação, grava a mudança de negócio e faz `INSERT` no outbox. Só depois faz `COMMIT`.
2. O publisher executa `ReleaseExpiredLeasesAsync` e `ClaimAsync`. O `Claim` usa `FOR UPDATE SKIP LOCKED`, permitindo vários publishers sem pegar a mesma linha.
3. Após `Publish()` confirmado, `MarkPublishedAsync` preenche `processed_at`.
4. Se falhar, `MarkFailedAsync` incrementa `attempts` e libera a lease. Ao atingir `MaxAttempts`, a linha vai para quarentena (`quarantined_at`) e `last_error` registra o motivo.

Opções em `OutboxPublisherOptions` (configuração `Outbox:*`): `BatchSize` (50), `PollIntervalMs` (200), `LeaseDurationSeconds` (30) e `MaxAttempts` (5).

### Trade-offs

- **Duplicatas são possíveis**: se o processo morre entre a confirmação do broker e o `processed_at`, a linha é reenviada. Por isso `processed_messages` e o `MessageId` estável são obrigatórios nos consumers.
- **At-least-once, não exactly-once**: idempotência é responsabilidade do consumidor, não do transporte.
- **Lease em vez de skip locked puro**: evita que uma linha travada por um publisher morto fique presa para sempre; o custo é um atraso de até `LeaseDuration` na recuperação.
- **Quarentena interrompe o reenvio automático**: evita loop infinito com evento inválido, mas exige intervenção para investigar/reprocessar.
- **Publisher é um ponto de atraso**: a API não depende dele para aceitar pedidos, mas o evento só sai quando ele estiver rodando.

### Recuperação

```sql
-- Pendências (não publicadas, não quarentenadas)
SELECT id, event_type, attempts, last_error
FROM outbox_messages
WHERE processed_at IS NULL AND quarantined_at IS NULL
ORDER BY created_at;

-- Quarentena
SELECT id, event_type, attempts, last_error, quarantined_at
FROM outbox_messages
WHERE quarantined_at IS NOT NULL;
```

Para reprocessar uma linha quarentenada depois de corrigir a causa:

```sql
UPDATE outbox_messages
SET quarantined_at = NULL,
    lease_owner = NULL,
    lease_until = NULL,
    attempts = 0,
    last_error = NULL
WHERE id = '...';
```

Para reprocessar uma linha já marcada como publicada (ex.: consumidores perderam o efeito), **não** apague a chave de idempotência do consumidor; isso causaria duplicação de efeito. Prefira um novo evento de correção com novo `id`.

Não há toggles de falha dentro dos workers. Cenários de falha são cobertos por testes de integração com Testcontainers.

## OpenTelemetry

`Shared.Observability.AddAppTelemetry` é chamado no startup de todos os executáveis. Configura:

- resource com `service.name` e `deployment.environment`;
- traces de ASP.NET Core, HttpClient, MassTransit e Npgsql;
- métricas de ASP.NET Core, HttpClient, runtime e MassTransit;
- logs via provider OpenTelemetry quando `OTEL_EXPORTER_OTLP_ENDPOINT` está definido;
- exportação OTLP para traces e métricas quando o endpoint está definido.

```bash
export OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317
```

Sem o endpoint, a telemetria é configurada localmente e não é exportada.

## Como executar

```bash
cp .env.local .env
# preencha RABBITMQ_USER/PASSWORD e POSTGRES_DB/USER/PASSWORD em .env

docker compose -f infra/docker-compose.yml up -d
```

Inicie os serviços (cada um carrega `.env` via `EnvironmentLoader`):

```bash
/usr/bin/dotnet run --project src/Order.Api
/usr/bin/dotnet run --project src/Outbox.Publisher
/usr/bin/dotnet run --project src/Payment.Worker
/usr/bin/dotnet run --project src/Inventory.Worker
/usr/bin/dotnet run --project src/Order.Worker
/usr/bin/dotnet run --project src/Notification.Worker
```

### API

```bash
curl -X POST http://localhost:5000/orders \
  -H 'Content-Type: application/json' \
  -H 'Idempotency-Key: 11111111-1111-1111-1111-111111111111' \
  -d '{
    "customerId": "22222222-2222-2222-2222-222222222222",
    "items": [{ "productId": "33333333-3333-3333-3333-333333333333", "quantity": 2, "unitPrice": 49.90 }]
  }'

curl http://localhost:5000/orders/11111111-1111-1111-1111-111111111111
```

`Idempotency-Key` é o `orderId`; reenviar a mesma chave retorna `409 Conflict`.

## Testes

```bash
/usr/bin/dotnet test RabbitMqLab.sln --nologo -v minimal
```

Inclui testes de integração (PostgreSQL + RabbitMQ via Testcontainers) para:

- atomicidade pedido + evento e rollback;
- concorrência entre publishers;
- drenagem e marcação como publicado;
- duplicata sem duplicar efeito;
- quarentena de evento inválido;
- resultados fora de ordem;
- kill do consumer depois de receber e antes do ack, com `Redelivered=true` e efeito final único.

### Verificação manual ponta a ponta

Para validar o lab de verdade, com API, publisher, workers, PostgreSQL e RabbitMQ rodando:

```bash
./scripts/verify-outbox.sh
```

O script cria/preenche `.env`, sobe o Compose, compila a solution e executa quatro cenários:

1. pedido e `OrderPlaced` gravados na mesma transação;
2. `POST /orders` aceito com RabbitMQ parado e drenagem após o broker voltar;
3. replay com o mesmo `MessageId` sem duplicar efeitos;
4. evento desconhecido enviado para quarentena.

Ele remove apenas os IDs fixos usados nos cenários e pode ser executado várias vezes. Os processos .NET são encerrados ao final; os contêineres permanecem rodando. Logs em `/tmp/opencode/verify-outbox/logs`. Para encerrar:

```bash
docker compose -f infra/docker-compose.yml down
```
