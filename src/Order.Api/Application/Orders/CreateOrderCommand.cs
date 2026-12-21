namespace Order.Api.Application.Orders;

public sealed record CreateOrderItem(Guid ProductId, int Quantity, decimal UnitPrice);

public sealed record CreateOrderCommand(Guid CustomerId, IReadOnlyList<CreateOrderItem> Items);
