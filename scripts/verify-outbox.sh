#!/usr/bin/env bash
# Verificação ponta a ponta do Transactional Outbox do lab.
# Sobe PostgreSQL/RabbitMQ, executa API + publisher + workers e valida:
# 1. pedido e evento na mesma transação;
# 2. API persiste com RabbitMQ fora do ar e o publisher drena depois;
# 3. replay com o mesmo MessageId não duplica efeito;
# 4. evento desconhecido vai para quarentena.

set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT_DIR"

DOTNET_BIN="${DOTNET_BIN:-/usr/bin/dotnet}"
API_URL="${API_URL:-http://127.0.0.1:5287}"
COMPOSE_FILE="infra/docker-compose.yml"
RUN_DIR="/tmp/opencode/verify-outbox"
LOG_DIR="$RUN_DIR/logs"

ORDER_ID="aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"
OFFLINE_ORDER_ID="bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"
CUSTOMER_ID="cccccccc-cccc-cccc-cccc-cccccccccccc"
PRODUCT_ID="dddddddd-dddd-dddd-dddd-dddddddddddd"
BAD_EVENT_ID="eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee"

log()   { printf '\n\033[1;36m==> %s\033[0m\n' "$*"; }
ok()    { printf '    ok: %s\n' "$*"; }
fail()  { printf '\n    FALHA: %s\n' "$*" >&2; exit 1; }

require_cmd() {
  command -v "$1" >/dev/null 2>&1 || fail "comando '$1' não encontrado"
}

compose() {
  docker compose -f "$COMPOSE_FILE" "$@"
}

psql_query() {
  docker exec -i rabbitmq-lab-postgres \
    psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Atqc "$1"
}

pg_ready() {
  docker exec rabbitmq-lab-postgres \
    pg_isready -U "$POSTGRES_USER" -d "$POSTGRES_DB" >/dev/null 2>&1
}

rabbit_ready() {
  docker exec rabbitmq rabbitmq-diagnostics -q ping >/dev/null 2>&1
}

api_ready() {
  curl -fsS "$API_URL/" >/dev/null 2>&1
}

wait_until() {
  local label="$1" timeout="$2" check="$3"
  local deadline=$((SECONDS + timeout))
  while (( SECONDS < deadline )); do
    if eval "$check"; then
      ok "$label"
      return 0
    fi
    sleep 1
  done
  fail "timeout aguardando: $label (veja $LOG_DIR)"
}

ensure_env_var() {
  local key="$1" value="$2" current
  current="$(grep -m1 "^${key}=" .env 2>/dev/null | cut -d= -f2- || true)"
  if [[ -z "$current" ]]; then
    if grep -q "^${key}=" .env 2>/dev/null; then
      sed -i "s|^${key}=.*|${key}=${value}|" .env
    else
      printf '%s=%s\n' "$key" "$value" >> .env
    fi
    log "preenchido $key em .env com valor padrão de teste"
  fi
}

declare -A PIDS=()

start_service() {
  local label="$1" assembly="$2"
  shift 2
  local dll="src/$assembly/bin/Debug/net8.0/$assembly.dll"
  [[ -f "$dll" ]] || fail "DLL não encontrada: $dll (build falhou?)"

  env "$@" "$DOTNET_BIN" "$dll" > "$LOG_DIR/$label.log" 2>&1 &
  PIDS["$label"]=$!
  ok "$label iniciado (pid ${PIDS[$label]}, log $LOG_DIR/$label.log)"
}

stop_service() {
  local label="$1" pid="${PIDS[$1]:-}"
  if [[ -n "$pid" ]] && kill -0 "$pid" 2>/dev/null; then
    kill "$pid" 2>/dev/null || true
    wait "$pid" 2>/dev/null || true
  fi
}

restart_service() {
  stop_service "$1"
  local label="$1" assembly="$2"
  shift 2
  start_service "$label" "$assembly" "$@"
}

cleanup() {
  local label
  for label in "${!PIDS[@]}"; do
    stop_service "$label"
  done
}
trap cleanup EXIT

order_count() {
  psql_query "SELECT count(*) FROM orders WHERE id='$1';"
}

outbox_order_count() {
  psql_query "SELECT count(*) FROM outbox_messages WHERE event_type='OrderPlaced' AND payload->>'orderId'='$1';"
}

outbox_processed() {
  psql_query "SELECT processed_at FROM outbox_messages WHERE event_type='OrderPlaced' AND payload->>'orderId'='$1';"
}

order_status() {
  psql_query "SELECT status FROM orders WHERE id='$1';"
}

idempotency_count() {
  psql_query "SELECT count(*) FROM processed_messages WHERE consumer_name IN ('payment','inventory') AND message_key='$1';"
}

quarantined() {
  [[ -n "$(psql_query "SELECT quarantined_at FROM outbox_messages WHERE id='$1';")" ]]
}

post_order() {
  curl -fsS -X POST "$API_URL/orders" \
    -H 'Content-Type: application/json' \
    -H "Idempotency-Key: $1" \
    -d "{\"customerId\":\"$CUSTOMER_ID\",\"items\":[{\"productId\":\"$PRODUCT_ID\",\"quantity\":2,\"unitPrice\":49.90}]}" \
    >/dev/null
}

require_cmd docker
require_cmd curl
require_cmd "$DOTNET_BIN"

mkdir -p "$LOG_DIR"

log "Preparando .env"
if [[ ! -f .env ]]; then
  printf '%s\n' \
    'RABBITMQ_USER=' 'RABBITMQ_PASSWORD=' 'RABBITMQ_HOST=localhost' 'RABBITMQ_VHOST=/' \
    'POSTGRES_DB=' 'POSTGRES_USER=' 'POSTGRES_PASSWORD=' > .env
fi
ensure_env_var RABBITMQ_USER guest
ensure_env_var RABBITMQ_PASSWORD guest
ensure_env_var RABBITMQ_HOST localhost
ensure_env_var RABBITMQ_VHOST /
ensure_env_var POSTGRES_DB rabbitmq_lab
ensure_env_var POSTGRES_USER rabbitmq_lab
ensure_env_var POSTGRES_PASSWORD rabbitmq_lab

set -a
# shellcheck disable=SC1091
source .env
set +a

# O compose usa RABBITMQ_USER; o código usa RABBITMQ_USERNAME.
ensure_env_var RABBITMQ_USERNAME "$RABBITMQ_USER"
set -a
# shellcheck disable=SC1091
source .env
set +a

log "Subindo PostgreSQL e RabbitMQ"
compose up -d
wait_until "PostgreSQL pronto" 60 pg_ready
wait_until "RabbitMQ pronto" 60 rabbit_ready

log "Limpando apenas os IDs fixos usados por este script"
psql_query "DELETE FROM processed_messages WHERE message_key IN (SELECT replace(id::text, '-', '') FROM outbox_messages WHERE payload->>'orderId' IN ('$ORDER_ID', '$OFFLINE_ORDER_ID'));" >/dev/null
psql_query "DELETE FROM outbox_messages WHERE id='$BAD_EVENT_ID' OR payload->>'orderId' IN ('$ORDER_ID', '$OFFLINE_ORDER_ID');" >/dev/null
psql_query "DELETE FROM orders WHERE id IN ('$ORDER_ID', '$OFFLINE_ORDER_ID');" >/dev/null
ok "dados de execuções anteriores removidos"

log "Compilando a solution"
"$DOTNET_BIN" build RabbitMqLab.sln --nologo -v minimal > "$LOG_DIR/build.log" 2>&1 \
  || fail "build falhou (veja $LOG_DIR/build.log)"

log "Iniciando serviços do lab"
start_service order-api Order.Api ASPNETCORE_URLS="$API_URL"
start_service outbox-publisher Outbox.Publisher
start_service payment-worker Payment.Worker
start_service inventory-worker Inventory.Worker
start_service order-worker Order.Worker
start_service notification-worker Notification.Worker
wait_until "API pronta em $API_URL" 60 api_ready
sleep 3

log "Teste 1: pedido e OrderPlaced gravados na mesma transação"
post_order "$ORDER_ID"
[[ "$(order_count "$ORDER_ID")" == "1" ]] || fail "pedido não persistido"
[[ "$(outbox_order_count "$ORDER_ID")" == "1" ]] || fail "evento outbox não persistido"
ok "orders=1 e outbox_messages=1 para $ORDER_ID"

log "Teste 2: API persiste com RabbitMQ fora do ar; publisher drena depois"
compose stop rabbitmq >/dev/null
wait_until "RabbitMQ parado" 30 '! rabbit_ready'
post_order "$OFFLINE_ORDER_ID"
[[ "$(order_count "$OFFLINE_ORDER_ID")" == "1" ]] || fail "pedido não persistiu sem broker"
[[ "$(outbox_order_count "$OFFLINE_ORDER_ID")" == "1" ]] || fail "evento não persistiu sem broker"
ok "POST aceito sem broker; pedido e evento no PostgreSQL"

compose start rabbitmq >/dev/null
wait_until "RabbitMQ de volta" 60 rabbit_ready
restart_service outbox-publisher Outbox.Publisher
for worker in payment-worker inventory-worker order-worker notification-worker; do
  case "$worker" in
    payment-worker) assembly=Payment.Worker ;;
    inventory-worker) assembly=Inventory.Worker ;;
    order-worker) assembly=Order.Worker ;;
    notification-worker) assembly=Notification.Worker ;;
  esac
  restart_service "$worker" "$assembly"
done
sleep 3
wait_until "publisher drenou a pendência" 90 "outbox_processed '$OFFLINE_ORDER_ID' | grep -q ."
ok "pendência publicada após a recuperação do broker"

log "Teste 3: replay com o mesmo MessageId não duplica efeito"
wait_until "pedido inicial consolidado" 90 "order_status '$ORDER_ID' | grep -q 'Completed'"
OUTBOX_ID="$(psql_query "SELECT id FROM outbox_messages WHERE event_type='OrderPlaced' AND payload->>'orderId'='$ORDER_ID' ORDER BY created_at LIMIT 1;")"
[[ -n "$OUTBOX_ID" ]] || fail "id do outbox não encontrado para replay"
MESSAGE_KEY="${OUTBOX_ID//-/}"

BEFORE="$(idempotency_count "$MESSAGE_KEY")"
STATUS_BEFORE="$(order_status "$ORDER_ID")"
psql_query "UPDATE outbox_messages SET processed_at=NULL, lease_owner=NULL, lease_until=NULL, quarantined_at=NULL, attempts=0, last_error=NULL WHERE id='$OUTBOX_ID';" >/dev/null
wait_until "replay publicado" 60 "psql_query \"SELECT processed_at FROM outbox_messages WHERE id='$OUTBOX_ID';\" | grep -q ."
sleep 3
AFTER="$(idempotency_count "$MESSAGE_KEY")"
STATUS_AFTER="$(order_status "$ORDER_ID")"

[[ "$BEFORE" == "2" ]] || fail "esperava 2 chaves idempotentes antes do replay, achou $BEFORE"
[[ "$AFTER" == "$BEFORE" ]] || fail "replay criou novas chaves: antes=$BEFORE depois=$AFTER"
[[ "$STATUS_AFTER" == "$STATUS_BEFORE" ]] || fail "status mudou após replay: $STATUS_BEFORE -> $STATUS_AFTER"
ok "chaves idempotentes e status inalterados após replay"

log "Teste 4: evento desconhecido vai para quarentena"
psql_query "INSERT INTO outbox_messages (id, event_type, payload, occurred_at) VALUES ('$BAD_EVENT_ID', 'Bogus', '{}'::jsonb, now());" >/dev/null
wait_until "evento inválido quarentenado" 60 "quarantined '$BAD_EVENT_ID'"
ERROR_TEXT="$(psql_query "SELECT last_error FROM outbox_messages WHERE id='$BAD_EVENT_ID';")"
[[ -n "$ERROR_TEXT" ]] || fail "quarentena sem last_error"
ok "quarentena registrada com last_error"

log "Verificação concluída: 4/4 cenários passaram."
log "Logs em $LOG_DIR. Contêineres permanecem rodando; processos .NET são encerrados ao sair."
log "Para derrubar: docker compose -f $COMPOSE_FILE down"
