#!/usr/bin/env bash
#
# Verifica os cenários principais do Transactional Outbox.
#
# O script:
#   1. prepara as configurações e inicia PostgreSQL/RabbitMQ;
#   2. compila e inicia a API, o publisher e os workers;
#   3. valida persistência transacional, recuperação do broker,
#      idempotência e quarentena;
#   4. encerra os processos .NET ao terminar.
#
# Os GUIDs de teste são gerados a cada execução. Assim, não há IDs
# artificiais fixos nem risco de apagar dados de uma execução anterior.

set -Eeuo pipefail

# ---------------------------------------------------------------------------
# Configurações
# ---------------------------------------------------------------------------

ROOT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT_DIR"

DOTNET_BIN="${DOTNET_BIN:-/usr/bin/dotnet}"
API_URL="${API_URL:-http://127.0.0.1:5287}"
COMPOSE_FILE="${COMPOSE_FILE:-infra/docker-compose.yml}"

ENV_FILE="$ROOT_DIR/.env"

# ---------------------------------------------------------------------------
# Mensagens e validações básicas
# ---------------------------------------------------------------------------

log() {
    printf '\n\033[1;36m==> %s\033[0m\n' "$*"
}

success() {
    printf '    [OK] %s\n' "$*"
}

die() {
    printf '\n    [ERRO] %s\n' "$*" >&2
    exit 1
}

require_command() {
    command -v "$1" >/dev/null 2>&1 ||
        die "O comando '$1' não foi encontrado."
}

# ---------------------------------------------------------------------------
# GUIDs exclusivos desta execução
# ---------------------------------------------------------------------------

new_guid() {
    if [[ -r /proc/sys/kernel/random/uuid ]]; then
        cat /proc/sys/kernel/random/uuid
    elif command -v uuidgen >/dev/null 2>&1; then
        uuidgen | tr '[:upper:]' '[:lower:]'
    else
        die "Não foi possível gerar GUID. Instale uuid-runtime ou use Linux."
    fi
}

ORDER_ID="$(new_guid)"
OFFLINE_ORDER_ID="$(new_guid)"
CUSTOMER_ID="$(new_guid)"
PRODUCT_ID="$(new_guid)"
BAD_EVENT_ID="$(new_guid)"

# ---------------------------------------------------------------------------
# Arquivo .env
# ---------------------------------------------------------------------------

create_env_file_if_missing() {
    if [[ -f "$ENV_FILE" ]]; then
        return
    fi

    log "Criando .env com configurações padrão"
    cat > "$ENV_FILE" <<'ENV'
RABBITMQ_USER=guest
RABBITMQ_PASSWORD=guest
RABBITMQ_HOST=localhost
RABBITMQ_VHOST=/
POSTGRES_DB=rabbitmq_lab
POSTGRES_USER=rabbitmq_lab
POSTGRES_PASSWORD=rabbitmq_lab
TEST_DATA_PATH=/tmp/verify-outbox
ENV
    chmod 600 "$ENV_FILE"
}

# Lê somente uma variável KEY=VALUE, sem executar o conteúdo do .env.
# Isso evita que linhas ou valores do arquivo sejam interpretados como comandos
# pelo shell (erro que pode ocorrer ao usar "source .env").
read_env_value() {
    local key="$1"
    local value

    value="$(
        awk -v wanted="$key" '
            /^[[:space:]]*#/ { next }
            {
                separator = index($0, "=")
                if (separator == 0) next

                name = substr($0, 1, separator - 1)
                if (name == wanted) {
                    value = substr($0, separator + 1)
                    sub(/\r$/, "", value)
                    print value
                    exit
                }
            }
        ' "$ENV_FILE"
    )"

    # Remove aspas externas simples ou duplas, se existirem.
    if [[ "$value" == \"*\" ]]; then
        value="${value:1:${#value}-2}"
    elif [[ "$value" == \'*\' ]]; then
        value="${value:1:${#value}-2}"
    fi

    printf '%s' "$value"
}

ensure_env_value() {
    local key="$1"
    local default_value="$2"
    local current_value

    current_value="$(read_env_value "$key")"

    if [[ -n "$current_value" ]]; then
        return
    fi

    if grep -qE "^[[:space:]]*${key}=" "$ENV_FILE"; then
        # Atualiza uma chave vazia sem executar o arquivo.
        sed -i "s|^[[:space:]]*${key}=.*|${key}=${default_value}|" "$ENV_FILE"
    else
        printf '%s=%s\n' "$key" "$default_value" >> "$ENV_FILE"
    fi

    success "Configuração padrão aplicada: $key"
}

load_environment() {
    ensure_env_value RABBITMQ_USER "guest"
    ensure_env_value RABBITMQ_PASSWORD "guest"
    ensure_env_value RABBITMQ_HOST "localhost"
    ensure_env_value RABBITMQ_VHOST "/"
    ensure_env_value POSTGRES_DB "rabbitmq_lab"
    ensure_env_value POSTGRES_USER "rabbitmq_lab"
    ensure_env_value POSTGRES_PASSWORD "rabbitmq_lab"
    ensure_env_value TEST_DATA_PATH "/tmp/verify-outbox"

    RABBITMQ_USER="$(read_env_value RABBITMQ_USER)"
    RABBITMQ_PASSWORD="$(read_env_value RABBITMQ_PASSWORD)"
    RABBITMQ_HOST="$(read_env_value RABBITMQ_HOST)"
    RABBITMQ_VHOST="$(read_env_value RABBITMQ_VHOST)"
    POSTGRES_DB="$(read_env_value POSTGRES_DB)"
    POSTGRES_USER="$(read_env_value POSTGRES_USER)"
    POSTGRES_PASSWORD="$(read_env_value POSTGRES_PASSWORD)"
    TEST_DATA_PATH="$(read_env_value TEST_DATA_PATH)"

    [[ -n "$POSTGRES_USER" ]] || die "POSTGRES_USER está vazio ou ausente no .env."
    [[ -n "$POSTGRES_DB" ]] || die "POSTGRES_DB está vazio ou ausente no .env."
    [[ -n "$POSTGRES_PASSWORD" ]] || die "POSTGRES_PASSWORD está vazio ou ausente no .env."

    TEST_DATA_PATH="${TEST_DATA_PATH:-/tmp/verify-outbox}"

    export RABBITMQ_USER RABBITMQ_PASSWORD RABBITMQ_HOST RABBITMQ_VHOST
    export POSTGRES_DB POSTGRES_USER POSTGRES_PASSWORD TEST_DATA_PATH
}

# ---------------------------------------------------------------------------
# Docker e PostgreSQL
# ---------------------------------------------------------------------------

compose() {
    docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" "$@"
}

psql_query() {
    docker exec -i rabbitmq-lab-postgres \
        psql -v ON_ERROR_STOP=1 \
        -U "$POSTGRES_USER" \
        -d "$POSTGRES_DB" \
        -Atqc "$1"
}

postgres_is_ready() {
    docker exec rabbitmq-lab-postgres \
        pg_isready -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
        >/dev/null 2>&1
}

rabbitmq_is_ready() {
    docker exec rabbitmq rabbitmq-diagnostics -q ping \
        >/dev/null 2>&1
}

api_is_ready() {
    curl -fsS "$API_URL/" >/dev/null 2>&1
}

wait_for() {
    local description="$1"
    local timeout="$2"
    local check_command="$3"
    local deadline=$((SECONDS + timeout))

    while (( SECONDS < deadline )); do
        if eval "$check_command"; then
            success "$description"
            return 0
        fi
        sleep 1
    done

    die "Tempo esgotado aguardando: $description. Consulte os logs em $LOG_DIR."
}

# ---------------------------------------------------------------------------
# Processos .NET
# ---------------------------------------------------------------------------

declare -A PIDS=()

start_service() {
    local service_name="$1"
    local assembly_name="$2"
    shift 2

    local dll_path="src/${assembly_name}/bin/Debug/net8.0/${assembly_name}.dll"
    local log_path="$LOG_DIR/${service_name}.log"

    [[ -f "$dll_path" ]] ||
        die "DLL não encontrada: $dll_path. Verifique se o build foi concluído."

    env "$@" "$DOTNET_BIN" "$dll_path" >"$log_path" 2>&1 &
    PIDS["$service_name"]=$!

    success "$service_name iniciado (PID ${PIDS[$service_name]}). Log: $log_path"
}

stop_service() {
    local service_name="$1"
    local pid="${PIDS[$service_name]:-}"

    if [[ -n "$pid" ]] && kill -0 "$pid" 2>/dev/null; then
        kill "$pid" 2>/dev/null || true
        wait "$pid" 2>/dev/null || true
    fi

    unset 'PIDS[$service_name]'
}

restart_service() {
    local service_name="$1"
    local assembly_name="$2"
    shift 2

    stop_service "$service_name"
    start_service "$service_name" "$assembly_name" "$@"
}

cleanup() {
    local service_name

    for service_name in "${!PIDS[@]}"; do
        stop_service "$service_name"
    done
}

trap cleanup EXIT

# ---------------------------------------------------------------------------
# Consultas usadas nas verificações
# ---------------------------------------------------------------------------

order_count() {
    psql_query "SELECT count(*) FROM orders WHERE id='$1';"
}

outbox_order_count() {
    psql_query "
        SELECT count(*)
        FROM outbox_messages
        WHERE event_type='OrderPlaced'
          AND payload->>'orderId'='$1';
    "
}

outbox_processed_at() {
    psql_query "
        SELECT processed_at
        FROM outbox_messages
        WHERE event_type='OrderPlaced'
          AND payload->>'orderId'='$1';
    "
}

order_status() {
    psql_query "SELECT status FROM orders WHERE id='$1';"
}

idempotency_count() {
    psql_query "
        SELECT count(*)
        FROM processed_messages
        WHERE consumer_name IN ('payment', 'inventory')
          AND message_key='$1';
    "
}

is_quarantined() {
    [[ -n "$(psql_query "SELECT quarantined_at FROM outbox_messages WHERE id='$1';")" ]]
}

create_order() {
    local idempotency_key="$1"

    curl -fsS -X POST "$API_URL/orders" \
        -H 'Content-Type: application/json' \
        -H "Idempotency-Key: $idempotency_key" \
        -d "{\"customerId\":\"$CUSTOMER_ID\",\"items\":[{\"productId\":\"$PRODUCT_ID\",\"quantity\":2,\"unitPrice\":49.90}]}" \
        >/dev/null
}

# ---------------------------------------------------------------------------
# Início da execução
# ---------------------------------------------------------------------------

require_command docker
require_command curl
require_command "$DOTNET_BIN"

[[ -f "$COMPOSE_FILE" ]] || die "Compose não encontrado: $COMPOSE_FILE"

log "Preparando configurações"
create_env_file_if_missing
load_environment

LOG_DIR="$TEST_DATA_PATH/logs"
mkdir -p "$LOG_DIR"

log "Diretório dos artefatos de teste: $TEST_DATA_PATH"
log "GUIDs gerados para esta execução"
printf '    Pedido online : %s\n' "$ORDER_ID"
printf '    Pedido offline: %s\n' "$OFFLINE_ORDER_ID"
printf '    Cliente       : %s\n' "$CUSTOMER_ID"
printf '    Produto       : %s\n' "$PRODUCT_ID"
printf '    Evento inválido: %s\n' "$BAD_EVENT_ID"

# ---------------------------------------------------------------------------
# Infraestrutura
# ---------------------------------------------------------------------------

log "Iniciando PostgreSQL e RabbitMQ"
compose up -d

wait_for "PostgreSQL disponível" 60 postgres_is_ready
wait_for "RabbitMQ disponível" 60 rabbitmq_is_ready

# ---------------------------------------------------------------------------
# Build
# ---------------------------------------------------------------------------

log "Compilando a solution"
if ! "$DOTNET_BIN" build RabbitMqLab.sln --nologo -v minimal \
    >"$LOG_DIR/build.log" 2>&1; then
    die "Build falhou. Consulte $LOG_DIR/build.log."
fi
success "Build concluído"

# ---------------------------------------------------------------------------
# Inicialização da aplicação
# ---------------------------------------------------------------------------

log "Iniciando API, publisher e workers"
start_service order-api Order.Api ASPNETCORE_URLS="$API_URL"
start_service outbox-publisher Outbox.Publisher
start_service payment-worker Payment.Worker
start_service inventory-worker Inventory.Worker
start_service order-worker Order.Worker
start_service notification-worker Notification.Worker

wait_for "API respondendo em $API_URL" 60 api_is_ready
sleep 3

# ---------------------------------------------------------------------------
# Cenário 1: pedido e evento na mesma transação
# ---------------------------------------------------------------------------

log "Cenário 1/4: pedido e evento persistidos na mesma transação"

create_order "$ORDER_ID"

[[ "$(order_count "$ORDER_ID")" == "1" ]] ||
    die "O pedido não foi persistido."

[[ "$(outbox_order_count "$ORDER_ID")" == "1" ]] ||
    die "O evento OrderPlaced não foi persistido no Outbox."

success "Pedido e evento encontrados no PostgreSQL."

# ---------------------------------------------------------------------------
# Cenário 2: API continua persistindo sem RabbitMQ
# ---------------------------------------------------------------------------

log "Cenário 2/4: persistência com RabbitMQ indisponível"

compose stop rabbitmq >/dev/null
wait_for "RabbitMQ parado" 30 '! rabbitmq_is_ready'

create_order "$OFFLINE_ORDER_ID"

[[ "$(order_count "$OFFLINE_ORDER_ID")" == "1" ]] ||
    die "O pedido não foi persistido com RabbitMQ parado."

[[ "$(outbox_order_count "$OFFLINE_ORDER_ID")" == "1" ]] ||
    die "O evento não foi persistido com RabbitMQ parado."

success "API persistiu o pedido e o evento sem o broker."

log "Restaurando RabbitMQ e reiniciando publisher/workers"
compose start rabbitmq >/dev/null
wait_for "RabbitMQ recuperado" 60 rabbitmq_is_ready

restart_service outbox-publisher Outbox.Publisher

for worker in payment-worker inventory-worker order-worker notification-worker; do
    case "$worker" in
        payment-worker)     assembly="Payment.Worker" ;;
        inventory-worker)   assembly="Inventory.Worker" ;;
        order-worker)       assembly="Order.Worker" ;;
        notification-worker) assembly="Notification.Worker" ;;
    esac

    restart_service "$worker" "$assembly"
done

sleep 3

wait_for "Publisher processou o evento pendente" 90 \
    "outbox_processed_at '$OFFLINE_ORDER_ID' | grep -q ."

success "Evento pendente publicado após a recuperação do broker."

# ---------------------------------------------------------------------------
# Cenário 3: replay não duplica efeitos
# ---------------------------------------------------------------------------

log "Cenário 3/4: replay com o mesmo MessageId"

wait_for "Pedido inicial concluído" 90 \
    "order_status '$ORDER_ID' | grep -q 'Completed'"

OUTBOX_ID="$(
    psql_query "
        SELECT id
        FROM outbox_messages
        WHERE event_type='OrderPlaced'
          AND payload->>'orderId'='$ORDER_ID'
        ORDER BY created_at
        LIMIT 1;
    "
)"

[[ -n "$OUTBOX_ID" ]] || die "Não foi encontrado o registro do Outbox para replay."

# Os consumidores usam o GUID do Outbox sem hífens como chave idempotente.
MESSAGE_KEY="${OUTBOX_ID//-/}"

COUNT_BEFORE="$(idempotency_count "$MESSAGE_KEY")"
STATUS_BEFORE="$(order_status "$ORDER_ID")"

psql_query "
    UPDATE outbox_messages
    SET processed_at=NULL,
        lease_owner=NULL,
        lease_until=NULL,
        quarantined_at=NULL,
        attempts=0,
        last_error=NULL
    WHERE id='$OUTBOX_ID';
" >/dev/null

wait_for "Replay processado" 60 \
    "psql_query \"SELECT processed_at FROM outbox_messages WHERE id='$OUTBOX_ID';\" | grep -q ."

sleep 3

COUNT_AFTER="$(idempotency_count "$MESSAGE_KEY")"
STATUS_AFTER="$(order_status "$ORDER_ID")"

[[ "$COUNT_BEFORE" == "2" ]] ||
    die "Esperadas 2 chaves idempotentes antes do replay; encontradas: $COUNT_BEFORE."

[[ "$COUNT_AFTER" == "$COUNT_BEFORE" ]] ||
    die "O replay alterou a quantidade de chaves idempotentes: $COUNT_BEFORE -> $COUNT_AFTER."

[[ "$STATUS_AFTER" == "$STATUS_BEFORE" ]] ||
    die "O status do pedido mudou após replay: $STATUS_BEFORE -> $STATUS_AFTER."

success "Replay não duplicou efeitos nem alterou o status do pedido."

# ---------------------------------------------------------------------------
# Cenário 4: evento desconhecido vai para quarentena
# ---------------------------------------------------------------------------

log "Cenário 4/4: evento desconhecido enviado para quarentena"

psql_query "
    INSERT INTO outbox_messages (id, event_type, payload, occurred_at)
    VALUES ('$BAD_EVENT_ID', 'Bogus', '{}'::jsonb, now());
" >/dev/null

wait_for "Evento inválido em quarentena" 60 "is_quarantined '$BAD_EVENT_ID'"

ERROR_TEXT="$(
    psql_query "SELECT last_error FROM outbox_messages WHERE id='$BAD_EVENT_ID';"
)"

[[ -n "$ERROR_TEXT" ]] ||
    die "O evento foi para quarentena, mas não registrou last_error."

success "Evento inválido foi quarentenado com o erro registrado."

# ---------------------------------------------------------------------------
# Resultado
# ---------------------------------------------------------------------------

log "Verificação concluída: 4/4 cenários passaram."
log "Logs disponíveis em: $LOG_DIR"
log "Os contêineres permanecem em execução; os processos .NET serão encerrados."

printf '\nPara encerrar os contêineres, execute:\n'
printf '  docker compose --env-file .env -f %s down\n' "$COMPOSE_FILE"