using Shared.Contracts.Orders;
using MassTransit;

namespace Notification.Worker.Consumers;

public sealed class OrderPlacedConsumer(
    ILogger<OrderPlacedConsumer> logger,
    IOrderIdempotencyStore idempotencyStore,
    ReliabilityDemoOptions demoOptions)
    : IConsumer<OrderPlacedEvent>
{
    public Task Consume(ConsumeContext<OrderPlacedEvent> context)
    {
        var orderId = context.Message.OrderId;

        if (demoOptions.DefinitiveFailureOrderId == orderId)
        {
            throw new ArgumentException(
                $"Definitive reliability demo failure for OrderId {orderId}.",
                nameof(orderId));
        }

        if (demoOptions.TransientFailureOrderId == orderId &&
            demoOptions.TryGetTransientAttempt(orderId, out var attempt))
        {
            throw new InvalidOperationException(
                $"Transient reliability demo failure for OrderId {orderId}. Attempt {attempt}/{demoOptions.TransientFailureAttempts}.");
        }

        if (!idempotencyStore.TryMarkProcessed(orderId))
        {
            logger.LogInformation(
                "Duplicate OrderPlacedEvent ignored by idempotency: {OrderId}",
                orderId);
            return Task.CompletedTask;
        }

        logger.LogInformation(
            "OrderPlacedEvent processed: {OrderId} at {OccurredAt}",
            orderId,
            context.Message.OccurredAt);

        return Task.CompletedTask;
    }
}