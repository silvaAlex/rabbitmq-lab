using MassTransit;
using Shared.Contracts.Orders;
using Shared.Persistence;

namespace Order.Worker.Consumers;

public sealed class InventoryRejectedConsumer(
    ILogger<InventoryRejectedConsumer> logger,
    OrderResultProcessor processor) : IConsumer<InventoryRejected>
{
    public async Task Consume(ConsumeContext<InventoryRejected> context)
    {
        var status = await processor.ApplyAsync(
            OrderResultEvent.InventoryRejected,
            context.Message.OrderId,
            context.MessageId ?? Guid.NewGuid(),
            context.Message.Reason,
            context.CancellationToken);

        logger.LogInformation(
            "Order {OrderId} after InventoryRejected: {Status}",
            context.Message.OrderId,
            status ?? "duplicate ignored");
    }
}
