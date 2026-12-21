using MassTransit;
using Shared.Contracts.Orders;
using Shared.Persistence;

namespace Inventory.Worker.Consumers;

public sealed class OrderPlacedConsumer(
    ILogger<OrderPlacedConsumer> logger,
    IdempotentOutboxAppender appender) : IConsumer<OrderPlacedEvent>
{
    public async Task Consume(ConsumeContext<OrderPlacedEvent> context)
    {
        var message = context.Message;
        var messageKey = context.MessageId?.ToString("N") ?? message.OrderId.ToString();

        var stored = await appender.AppendOnceAsync(
            "inventory",
            messageKey,
            new InventoryReserved(message.OrderId, Guid.NewGuid(), DateTimeOffset.UtcNow),
            context.CancellationToken);

        if (stored)
            logger.LogInformation("InventoryReserved stored in outbox: {OrderId}", message.OrderId);
        else
            logger.LogInformation("Duplicate OrderPlacedEvent ignored: {OrderId}", message.OrderId);
    }
}
