namespace Notification.Worker.Tests;

public sealed class InMemoryOrderIdempotencyStoreTests
{
    [Fact]
    public void TryMarkProcessed_AllowsOnlyFirstProcessingForOrder()
    {
        var store = new InMemoryOrderIdempotencyStore();
        var orderId = Guid.NewGuid();

        Assert.True(store.TryMarkProcessed(orderId));
        Assert.False(store.TryMarkProcessed(orderId));
    }

    [Fact]
    public void TryMarkProcessed_KeepsDifferentOrdersIndependent()
    {
        var store = new InMemoryOrderIdempotencyStore();

        Assert.True(store.TryMarkProcessed(Guid.NewGuid()));
        Assert.True(store.TryMarkProcessed(Guid.NewGuid()));
    }
}
