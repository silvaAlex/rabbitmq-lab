# Laboratório RabbitMQ

![ ](https://img.shields.io/badge/autor-Alex%20Junior-brightgreen)
![ ](https://img.shields.io/github/languages/count/silvaAlex/rabbitmq-lab)
![ ](https://img.shields.io/github/last-commit/silvaAlex/rabbitmq-lab)

## Objetivo

Construir um fluxo de pedidos assíncrono que demonstre:

- comunicação desacoplada por eventos;
- exchanges, filas, bindings e competing consumers;
- ACK, retry, DLQ e reprocessamento;
- idempotência por chave de negócio;
- publicação confiável com Transactional Outbox;
- observabilidade e execução local via Docker Compose.

## Arquitetura assumida

O domínio é um e-commerce simplificado. A API registra o pedido; os workers executam pagamento, reserva de estoque, atualização do pedido e notificação. O RabbitMQ é o transporte dos eventos.

```mermaid
flowchart LR
    Client[Cliente] --> API[Order API]
    API --> DB[(PostgreSQL)]
    API -->|OrderCreated| EX((orders topic exchange))
    EX --> PQ[Payment queue]
    EX --> IQ[Inventory queue]
    EX --> NQ[Notification queue]
    PQ --> PW[Payment Worker]
    IQ --> IW[Inventory Worker]
    NQ --> NW[Notification Worker]
    PW -->|PaymentApproved / PaymentFailed| OEX((order-events exchange))
    IW -->|InventoryReserved / InventoryRejected| OEX
    OEX --> OWQ[Order Update queue]
    OWQ --> OW[Order Worker]
    OW --> DB
```

## Fluxo de negócio

1. Cliente envia `POST /orders`.
2. `Order.Api` cria o pedido com status `Pending`.
3. A API publica `OrderCreated`.
4. `Payment.Worker` processa pagamento e publica `PaymentApproved` ou `PaymentFailed`.
5. `Inventory.Worker` publica `InventoryReserved` ou `InventoryRejected`.
6. `Order.Worker` consolida os resultados e atualiza o pedido.
7. `Notification.Worker` reage aos eventos que precisam de comunicação ao cliente.

## Topologia RabbitMQ

```mermaid
flowchart TB
    OE((orders<br/>topic exchange))
    PE((payment.events<br/>topic exchange))
    QP[orders.payment]
    QI[orders.inventory]
    QN[orders.notification]
    QO[orders.update]
    QE[orders_error]

    OE -->|order.created| QP
    OE -->|order.created| QI
    OE -->|order.*| QN
    PE -->|payment.* / inventory.*| QO
    QP -. falha não tratada .-> QE
    QI -. falha não tratada .-> QE
    QO -. falha não tratada .-> QE
```

### `OrderCreated`

```json
{
  "orderId": "UUID",
  "customerId": "UUID",
  "items": [
    { "productId": "UUID", "quantity": 2, "unitPrice": 49.90 }
  ],
  "total": 99.80,
  "occurredAt": "2026-12-10T12:00:00Z"
}
```

### Eventos de resultado

- `PaymentApproved`: `orderId`, `paymentId`, `occurredAt`.
- `PaymentFailed`: `orderId`, `reason`, `occurredAt`.
- `InventoryReserved`: `orderId`, `reservationId`, `occurredAt`.
- `InventoryRejected`: `orderId`, `reason`, `occurredAt`.

Inclua `orderId` em todos os eventos para correlação e idempotência de negócio. O envelope do MassTransit possui identificadores próprios; não confunda `MessageId` de transporte com a chave de negócio `orderId`.

## Estado do pedido

```mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> PaymentApproved
    Pending --> PaymentFailed
    PaymentApproved --> InventoryReserved
    PaymentApproved --> InventoryRejected
    InventoryReserved --> Completed
    PaymentFailed --> Cancelled
    InventoryRejected --> CompensationPending
    CompensationPending --> Cancelled
```

## Como executar

```bash
docker compose -f infra/docker-compose.yml up -d
```
