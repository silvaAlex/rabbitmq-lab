namespace Shared.Contracts.Orders;

public sealed record PaymentApproved(Guid OrderId, Guid PaymentId, DateTimeOffset OccurredAt);

public sealed record PaymentFailed(Guid OrderId, string Reason, DateTimeOffset OccurredAt);

public sealed record InventoryReserved(Guid OrderId, Guid ReservationId, DateTimeOffset OccurredAt);

public sealed record InventoryRejected(Guid OrderId, string Reason, DateTimeOffset OccurredAt);
