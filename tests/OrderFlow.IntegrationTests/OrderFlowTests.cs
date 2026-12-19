using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Order.Worker;
using Shared.Contracts.Orders;

namespace OrderFlow.IntegrationTests;

public class OrderFlowTests
{
    [Fact]
    public async Task OrderPlacedEvent_Should_Flow_Through_Payment_Inventory_And_Order_Update()
    {
        await using var provider = new ServiceCollection()
            .AddSingleton<IOrderStateStore, InMemoryOrderStateStore>()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddMassTransitTestHarness(x =>
            {
                x.AddConsumer<Payment.Worker.Consumers.OrderPlacedConsumer>();
                x.AddConsumer<Inventory.Worker.Consumers.OrderPlacedConsumer>();
                x.AddConsumer<Order.Worker.Consumers.PaymentApprovedConsumer>();
                x.AddConsumer<Order.Worker.Consumers.PaymentFailedConsumer>();
                x.AddConsumer<Order.Worker.Consumers.InventoryReservedConsumer>();
                x.AddConsumer<Order.Worker.Consumers.InventoryRejectedConsumer>();
            })
            .BuildServiceProvider(true);

        var harness = provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        var orderId = Guid.NewGuid();
        await harness.Bus.Publish(new OrderPlacedEvent(orderId, DateTimeOffset.UtcNow));

        Assert.True(await harness.Consumed.Any<OrderPlacedEvent>());
        Assert.True(await harness.Published.Any<PaymentApproved>(m => m.Context.Message.OrderId == orderId));
        Assert.True(await harness.Published.Any<InventoryReserved>(m => m.Context.Message.OrderId == orderId));
        Assert.True(await harness.Consumed.Any<PaymentApproved>(m => m.Context.Message.OrderId == orderId));
        Assert.True(await harness.Consumed.Any<InventoryReserved>(m => m.Context.Message.OrderId == orderId));

        var store = provider.GetRequiredService<IOrderStateStore>();
        var result = store.Get(orderId);
        Assert.NotNull(result);
        Assert.Equal(OrderStatus.Completed, result.Status);
    }
}
