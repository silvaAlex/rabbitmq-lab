using MassTransit;
using Shared.Contracts.Orders;
using Shared.Persistence;

namespace Order.Worker.Consumers;

public sealed class PaymentFailedConsumer(
    ILogger<PaymentFailedConsumer> logger,
    OrderResultProcessor processor) : IConsumer<PaymentFailed>
{
    public async Task Consume(ConsumeContext<PaymentFailed> context)
    {
        var status = await processor.ApplyAsync(
            OrderResultEvent.PaymentFailed,
            context.Message.OrderId,
            context.MessageId ?? Guid.NewGuid(),
            context.Message.Reason,
            context.CancellationToken);

        logger.LogInformation(
            "Order {OrderId} after PaymentFailed: {Status}",
            context.Message.OrderId,
            status ?? "duplicate ignored");
    }
}
