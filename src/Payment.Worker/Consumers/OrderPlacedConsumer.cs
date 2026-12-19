using MassTransit;
using Shared.Contracts.Orders;

namespace Payment.Worker.Consumers;

public sealed class OrderPlacedConsumer(ILogger<OrderPlacedConsumer> logger) : IConsumer<OrderPlacedEvent>
{
    public async Task Consume(ConsumeContext<OrderPlacedEvent> context)
    {
        var orderId = context.Message.OrderId;
        logger.LogInformation("Payment approved for OrderPlacedEvent: {OrderId}", orderId);

        await context.Publish(new PaymentApproved(orderId, Guid.NewGuid(), DateTimeOffset.UtcNow));
    }
}
