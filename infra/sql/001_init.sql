CREATE TABLE IF NOT EXISTS orders (
    id UUID PRIMARY KEY,
    customer_id UUID NOT NULL,
    total NUMERIC(18, 2) NOT NULL,
    status VARCHAR(50) NOT NULL DEFAULT 'Pending',
    payment_status VARCHAR(50) NULL,
    inventory_status VARCHAR(50) NULL,
    reason TEXT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS outbox_messages (
    id UUID PRIMARY KEY,
    event_type VARCHAR(200) NOT NULL,
    payload JSONB NOT NULL,
    occurred_at TIMESTAMPTZ NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    processed_at TIMESTAMPTZ NULL,
    attempts INT NOT NULL DEFAULT 0,
    last_error TEXT NULL,
    lease_owner VARCHAR(200) NULL,
    lease_until TIMESTAMPTZ NULL,
    quarantined_at TIMESTAMPTZ NULL
);

CREATE INDEX IF NOT EXISTS ix_outbox_pending
    ON outbox_messages (created_at)
    WHERE processed_at IS NULL AND quarantined_at IS NULL;

CREATE TABLE IF NOT EXISTS processed_messages (
    consumer_name VARCHAR(200) NOT NULL,
    message_key VARCHAR(300) NOT NULL,
    processed_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (consumer_name, message_key)
);
