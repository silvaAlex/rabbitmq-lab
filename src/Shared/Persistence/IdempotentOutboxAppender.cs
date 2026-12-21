using Shared.Contracts.Orders;

namespace Shared.Persistence;

/// <summary>
/// Marks a message as processed and appends the resulting event in the same transaction.
/// </summary>
public sealed class IdempotentOutboxAppender(
    IDbConnectionFactory connectionFactory,
    IdempotencyStore idempotency,
    OutboxStore outbox)
{
    public async Task<bool> AppendOnceAsync(
        string consumerName,
        string messageKey,
        IOrderEvent message,
        CancellationToken cancellationToken = default)
    {
        await using var connection = connectionFactory.Create();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        if (!await idempotency.TryMarkAsync(
                consumerName,
                messageKey,
                connection,
                transaction,
                cancellationToken))
        {
            return false;
        }

        await outbox.AppendAsync(connection, transaction, message, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
