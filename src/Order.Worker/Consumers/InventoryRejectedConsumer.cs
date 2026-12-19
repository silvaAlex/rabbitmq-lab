using MassTransit;
using Shared.Contracts.Orders;

namespace Order.Worker.Consumers;

public sealed class InventoryRejectedConsumer(ILogger<InventoryRejectedConsumer> logger, IOrderStateStore store)
    : IConsumer<InventoryRejected>
{
    public Task Consume(ConsumeContext<InventoryRejected> context)
    {
        var state = store.ApplyInventoryRejected(context.Message.OrderId, context.Message.Reason);
        logger.LogInformation("Order {OrderId} updated after InventoryRejected. Status={Status} Reason={Reason}", state.OrderId, state.Status, state.Reason);
        return Task.CompletedTask;
    }
}
