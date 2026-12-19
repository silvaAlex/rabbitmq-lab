using MassTransit;
using Shared.Contracts.Orders;

namespace Order.Worker.Consumers;

public sealed class PaymentApprovedConsumer(ILogger<PaymentApprovedConsumer> logger, IOrderStateStore store)
    : IConsumer<PaymentApproved>
{
    public Task Consume(ConsumeContext<PaymentApproved> context)
    {
        var state = store.ApplyPaymentApproved(context.Message.OrderId, context.Message.PaymentId);
        logger.LogInformation("Order {OrderId} updated after PaymentApproved. Status={Status}", state.OrderId, state.Status);
        return Task.CompletedTask;
    }
}
