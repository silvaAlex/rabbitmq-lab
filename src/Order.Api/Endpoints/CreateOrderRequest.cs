namespace Order.Api.Endpoints;

public sealed record CreateOrderItemRequest(Guid ProductId, int Quantity, decimal UnitPrice);

public sealed record CreateOrderRequest(Guid CustomerId, IReadOnlyList<CreateOrderItemRequest> Items);
