using Contracts.Orders;
using MassTransit;

namespace Notification.Worker.Consumers;

public sealed class OrderPlacedConsumer(
    ILogger<OrderPlacedConsumer> logger)
    : IConsumer<OrderPlacedEvent>
{
    public Task Consume(ConsumeContext<OrderPlacedEvent> context)
    {
        logger.LogInformation(
            "OrderPlacedEvent received: {OrderId} at {OccurredAt}",
            context.Message.OrderId,
            context.Message.OccurredAt);

        return Task.CompletedTask;
    }
}