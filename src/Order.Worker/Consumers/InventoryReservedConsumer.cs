using MassTransit;
using Shared.Contracts.Orders;

namespace Order.Worker.Consumers;

public sealed class InventoryReservedConsumer(ILogger<InventoryReservedConsumer> logger, IOrderStateStore store)
    : IConsumer<InventoryReserved>
{
    public Task Consume(ConsumeContext<InventoryReserved> context)
    {
        var state = store.ApplyInventoryReserved(context.Message.OrderId, context.Message.ReservationId);
        logger.LogInformation("Order {OrderId} updated after InventoryReserved. Status={Status}", state.OrderId, state.Status);
        return Task.CompletedTask;
    }
}
