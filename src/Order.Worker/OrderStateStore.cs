namespace Order.Worker;

public enum OrderStatus
{
    Pending,
    PaymentApproved,
    PaymentFailed,
    InventoryReserved,
    InventoryRejected,
    Completed,
    Cancelled,
    CompensationPending
}

public sealed record OrderState(
    Guid OrderId,
    OrderStatus Status,
    string? PaymentId = null,
    string? ReservationId = null,
    string? Reason = null);

public interface IOrderStateStore
{
    OrderState? Get(Guid orderId);
    OrderState ApplyPaymentApproved(Guid orderId, Guid paymentId);
    OrderState ApplyPaymentFailed(Guid orderId, string reason);
    OrderState ApplyInventoryReserved(Guid orderId, Guid reservationId);
    OrderState ApplyInventoryRejected(Guid orderId, string reason);
}

public sealed class InMemoryOrderStateStore : IOrderStateStore
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, OrderState> _orders = new();

    public OrderState? Get(Guid orderId)
    {
        lock (_sync)
        {
            return _orders.TryGetValue(orderId, out var state) ? state : null;
        }
    }

    public OrderState ApplyPaymentApproved(Guid orderId, Guid paymentId)
    {
        lock (_sync)
        {
            var current = GetOrCreate(orderId);
            var next = current.Status switch
            {
                OrderStatus.InventoryReserved => current with { Status = OrderStatus.Completed, PaymentId = paymentId.ToString() },
                OrderStatus.InventoryRejected => current with { Status = OrderStatus.CompensationPending, PaymentId = paymentId.ToString() },
                _ => current with { Status = OrderStatus.PaymentApproved, PaymentId = paymentId.ToString() }
            };
            _orders[orderId] = next;
            return next;
        }
    }

    public OrderState ApplyPaymentFailed(Guid orderId, string reason)
    {
        lock (_sync)
        {
            var current = GetOrCreate(orderId);
            var next = current with { Status = OrderStatus.Cancelled, Reason = reason };
            _orders[orderId] = next;
            return next;
        }
    }

    public OrderState ApplyInventoryReserved(Guid orderId, Guid reservationId)
    {
        lock (_sync)
        {
            var current = GetOrCreate(orderId);
            var next = current.Status switch
            {
                OrderStatus.PaymentApproved => current with { Status = OrderStatus.Completed, ReservationId = reservationId.ToString() },
                OrderStatus.PaymentFailed => current with { Status = OrderStatus.CompensationPending, ReservationId = reservationId.ToString() },
                _ => current with { Status = OrderStatus.InventoryReserved, ReservationId = reservationId.ToString() }
            };
            _orders[orderId] = next;
            return next;
        }
    }

    public OrderState ApplyInventoryRejected(Guid orderId, string reason)
    {
        lock (_sync)
        {
            var current = GetOrCreate(orderId);
            var next = current.Status switch
            {
                OrderStatus.PaymentApproved => current with { Status = OrderStatus.CompensationPending, Reason = reason },
                _ => current with { Status = OrderStatus.InventoryRejected, Reason = reason }
            };
            _orders[orderId] = next;
            return next;
        }
    }

    private OrderState GetOrCreate(Guid orderId)
    {
        if (_orders.TryGetValue(orderId, out var state))
            return state;

        return new OrderState(orderId, OrderStatus.Pending);
    }
}
