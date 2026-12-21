using Shared.Persistence;

namespace Order.Worker;

public sealed class OrderResultProcessor(
    IDbConnectionFactory connectionFactory,
    IdempotencyStore idempotency,
    OrderStore orders)
{
    public async Task<string?> ApplyAsync(
        string eventType,
        Guid orderId,
        Guid messageId,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        await using var connection = connectionFactory.Create();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        if (!await idempotency.TryMarkAsync(
                "order-update",
                $"{eventType}:{messageId:N}",
                connection,
                transaction,
                cancellationToken))
        {
            return null;
        }

        var status = await orders.ApplyResultAsync(
            orderId,
            eventType,
            reason,
            connection,
            transaction,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return status;
    }
}
