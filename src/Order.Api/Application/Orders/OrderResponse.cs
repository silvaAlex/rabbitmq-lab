namespace Order.Api.Application.Orders;

public sealed record OrderResponse(Guid Id, Guid CustomerId, decimal Total, string Status);
