using MassTransit;
using Shared.Contracts.Orders;
using Shared.Persistence;

namespace Order.Worker.Consumers;

public sealed class InventoryReservedConsumer(
    ILogger<InventoryReservedConsumer> logger,
    OrderResultProcessor processor) : IConsumer<InventoryReserved>
{
    public async Task Consume(ConsumeContext<InventoryReserved> context)
    {
        var status = await processor.ApplyAsync(
            OrderResultEvent.InventoryReserved,
            context.Message.OrderId,
            context.MessageId ?? context.Message.ReservationId,
            null,
            context.CancellationToken);

        logger.LogInformation(
            "Order {OrderId} after InventoryReserved: {Status}",
            context.Message.OrderId,
            status ?? "duplicate ignored");
    }
}
