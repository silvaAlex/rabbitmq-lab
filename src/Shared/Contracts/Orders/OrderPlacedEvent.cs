namespace Shared.Contracts.Orders;

public sealed record OrderPlacedEvent(Guid OrderId, DateTimeOffset OccurredAt);