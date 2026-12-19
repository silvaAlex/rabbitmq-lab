using MassTransit;
using Shared.Contracts.Orders;

namespace Inventory.Worker.Consumers;

public sealed class OrderPlacedConsumer(ILogger<OrderPlacedConsumer> logger) : IConsumer<OrderPlacedEvent>
{
    public async Task Consume(ConsumeContext<OrderPlacedEvent> context)
    {
        var orderId = context.Message.OrderId;
        logger.LogInformation("Inventory reserved for OrderPlacedEvent: {OrderId}", orderId);

        await context.Publish(new InventoryReserved(orderId, Guid.NewGuid(), DateTimeOffset.UtcNow));
    }
}
