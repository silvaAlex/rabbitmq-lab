using Npgsql;
using NpgsqlTypes;

namespace Shared.Persistence;

public static class OrderStatus
{
    public const string Pending = "Pending";
    public const string PaymentApproved = "PaymentApproved";
    public const string PaymentFailed = "PaymentFailed";
    public const string InventoryReserved = "InventoryReserved";
    public const string InventoryRejected = "InventoryRejected";
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";
    public const string CompensationPending = "CompensationPending";
}

public static class OrderResultEvent
{
    public const string PaymentApproved = "PaymentApproved";
    public const string PaymentFailed = "PaymentFailed";
    public const string InventoryReserved = "InventoryReserved";
    public const string InventoryRejected = "InventoryRejected";
}

public sealed record OrderRow(Guid Id, Guid CustomerId, decimal Total, string Status);

public sealed class OrderStore(IDbConnectionFactory connectionFactory)
{
    public async Task<OrderRow> CreateAsync(
        Guid orderId,
        Guid customerId,
        decimal total,
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken = default)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO orders (id, customer_id, total, status)
            VALUES (@id, @customerId, @total, @status)
            """, connection, transaction);

        command.Parameters.AddWithValue("id", orderId);
        command.Parameters.AddWithValue("customerId", customerId);
        command.Parameters.AddWithValue("total", total);
        command.Parameters.AddWithValue("status", OrderStatus.Pending);

        await command.ExecuteNonQueryAsync(cancellationToken);
        return new OrderRow(orderId, customerId, total, OrderStatus.Pending);
    }

    public async Task<string?> ApplyResultAsync(
        Guid orderId,
        string eventType,
        string? reason,
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken = default)
    {
        await using var select = new NpgsqlCommand(
            """
            SELECT payment_status, inventory_status
            FROM orders
            WHERE id = @id
            FOR UPDATE
            """, connection, transaction);
        select.Parameters.AddWithValue("id", orderId);

        string? paymentStatus;
        string? inventoryStatus;
        await using (var reader = await select.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
                return null;

            paymentStatus = reader.IsDBNull(0) ? null : reader.GetString(0);
            inventoryStatus = reader.IsDBNull(1) ? null : reader.GetString(1);
        }

        var nextStatus = eventType switch
        {
            OrderResultEvent.PaymentApproved => (paymentStatus, inventoryStatus) switch
            {
                (_, "Reserved") => OrderStatus.Completed,
                (_, "Rejected") => OrderStatus.CompensationPending,
                _ => OrderStatus.PaymentApproved
            },
            OrderResultEvent.PaymentFailed => inventoryStatus switch
            {
                "Reserved" => OrderStatus.CompensationPending,
                "Rejected" => OrderStatus.Cancelled,
                _ => OrderStatus.Cancelled
            },
            OrderResultEvent.InventoryReserved => (paymentStatus, inventoryStatus) switch
            {
                ("Approved", _) => OrderStatus.Completed,
                ("Failed", _) => OrderStatus.CompensationPending,
                _ => OrderStatus.InventoryReserved
            },
            OrderResultEvent.InventoryRejected => paymentStatus switch
            {
                "Failed" => OrderStatus.Cancelled,
                "Approved" => OrderStatus.CompensationPending,
                _ => OrderStatus.InventoryRejected
            },
            _ => throw new InvalidOperationException($"Unknown order result event '{eventType}'.")
        };

        await using var update = new NpgsqlCommand(
            """
            UPDATE orders
            SET payment_status = CASE
                    WHEN @eventType = 'PaymentApproved' THEN 'Approved'
                    WHEN @eventType = 'PaymentFailed' THEN 'Failed'
                    ELSE payment_status
                END,
                inventory_status = CASE
                    WHEN @eventType = 'InventoryReserved' THEN 'Reserved'
                    WHEN @eventType = 'InventoryRejected' THEN 'Rejected'
                    ELSE inventory_status
                END,
                status = @nextStatus,
                reason = CASE WHEN @reason IS NULL THEN reason ELSE @reason END,
                updated_at = now()
            WHERE id = @id
            """, connection, transaction);

        update.Parameters.AddWithValue("id", orderId);
        update.Parameters.AddWithValue("eventType", eventType);
        update.Parameters.AddWithValue("nextStatus", nextStatus);
        update.Parameters.Add(new NpgsqlParameter("reason", NpgsqlDbType.Text)
        {
            Value = string.IsNullOrEmpty(reason) ? DBNull.Value : reason
        });

        await update.ExecuteNonQueryAsync(cancellationToken);
        return nextStatus;
    }

    public async Task<OrderRow?> GetAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        await using var connection = connectionFactory.Create();
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT id, customer_id, total, status FROM orders WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", orderId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            return null;

        return new OrderRow(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetDecimal(2),
            reader.GetString(3));
    }

    public async Task<OutboxCounts> CountAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = connectionFactory.Create();
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT
                (SELECT count(*) FROM orders),
                (SELECT count(*) FROM outbox_messages),
                (SELECT count(*) FROM outbox_messages WHERE processed_at IS NOT NULL)
            """, connection);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new OutboxCounts(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2));
    }
}

public sealed record OutboxCounts(long Orders, long Outbox, long Published);
