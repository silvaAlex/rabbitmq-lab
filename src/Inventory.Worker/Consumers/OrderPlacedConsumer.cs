using MassTransit;
using Shared.Contracts.Orders;
using Shared.Persistence;

namespace Inventory.Worker.Consumers;

public sealed class OrderPlacedConsumer(
    ILogger<OrderPlacedConsumer> logger,
    IDbConnectionFactory connectionFactory,
    IdempotencyStore idempotency,
    OutboxStore outbox) : IConsumer<OrderPlacedEvent>
{
    public async Task Consume(ConsumeContext<OrderPlacedEvent> context)
    {
        var message = context.Message;
        var ct = context.CancellationToken;
        var messageKey = context.MessageId?.ToString("N") ?? message.OrderId.ToString();

        await using var connection = connectionFactory.Create();
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        if (!await idempotency.TryMarkAsync("inventory", messageKey, connection, transaction, ct))
        {
            logger.LogInformation("Duplicate OrderPlacedEvent ignored: {OrderId}", message.OrderId);
            return;
        }

        await outbox.AppendAsync(
            connection,
            transaction,
            new InventoryReserved(message.OrderId, Guid.NewGuid(), DateTimeOffset.UtcNow),
            ct);
        await transaction.CommitAsync(ct);

        logger.LogInformation("InventoryReserved stored in outbox: {OrderId}", message.OrderId);
    }
}
