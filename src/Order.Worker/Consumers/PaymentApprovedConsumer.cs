using MassTransit;
using Shared.Contracts.Orders;
using Shared.Persistence;

namespace Order.Worker.Consumers;

public sealed class PaymentApprovedConsumer(
    ILogger<PaymentApprovedConsumer> logger,
    OrderResultProcessor processor) : IConsumer<PaymentApproved>
{
    public async Task Consume(ConsumeContext<PaymentApproved> context)
    {
        var status = await processor.ApplyAsync(
            OrderResultEvent.PaymentApproved,
            context.Message.OrderId,
            context.MessageId ?? context.Message.PaymentId,
            null,
            context.CancellationToken);

        logger.LogInformation(
            "Order {OrderId} after PaymentApproved: {Status}",
            context.Message.OrderId,
            status ?? "duplicate ignored");
    }
}
