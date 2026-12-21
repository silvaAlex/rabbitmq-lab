namespace Order.Api.Application.Orders;

public interface IOrderRepository
{
    Task<OrderResponse?> GetByIdAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task CreateOrderWithOutboxAsync(OrderDraft draft, CancellationToken cancellationToken = default);
}
