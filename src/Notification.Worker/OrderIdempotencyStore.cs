namespace Notification.Worker;

public interface IOrderIdempotencyStore
{
    bool TryMarkProcessed(Guid orderId);
}

public sealed class InMemoryOrderIdempotencyStore : IOrderIdempotencyStore
{
    private readonly object _sync = new();
    private readonly HashSet<Guid> _processedOrderIds = new();

    public bool TryMarkProcessed(Guid orderId)
    {
        lock (_sync)
        {
            return _processedOrderIds.Add(orderId);
        }
    }
}
