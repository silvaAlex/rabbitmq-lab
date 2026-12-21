namespace Order.Api.Application.Orders;

public sealed record OrderDraft(Guid OrderId, Guid CustomerId, decimal Total, DateTimeOffset OccurredAt);
