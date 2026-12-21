namespace Order.Api.Application.Orders;

public sealed class OrderConflictException(Guid orderId) : Exception($"Order '{orderId}' already exists.")
{
    public Guid OrderId { get; } = orderId;
}
