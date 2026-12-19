using MassTransit;
using Shared.Contracts.Orders;

namespace Order.Worker.Consumers;

public sealed class PaymentFailedConsumer(ILogger<PaymentFailedConsumer> logger, IOrderStateStore store)
    : IConsumer<PaymentFailed>
{
    public Task Consume(ConsumeContext<PaymentFailed> context)
    {
        var state = store.ApplyPaymentFailed(context.Message.OrderId, context.Message.Reason);
        logger.LogInformation("Order {OrderId} updated after PaymentFailed. Status={Status} Reason={Reason}", state.OrderId, state.Status, state.Reason);
        return Task.CompletedTask;
    }
}
