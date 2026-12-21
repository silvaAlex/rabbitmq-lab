namespace Shared.Contracts.Orders;

public sealed record PaymentApproved(Guid OrderId, Guid PaymentId, DateTimeOffset OccurredAt) : IOrderEvent;

public sealed record PaymentFailed(Guid OrderId, string Reason, DateTimeOffset OccurredAt) : IOrderEvent;

public sealed record InventoryReserved(Guid OrderId, Guid ReservationId, DateTimeOffset OccurredAt) : IOrderEvent;

public sealed record InventoryRejected(Guid OrderId, string Reason, DateTimeOffset OccurredAt) : IOrderEvent;
