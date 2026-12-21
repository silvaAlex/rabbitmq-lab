namespace Shared.Contracts.Orders;

public interface IOrderEvent
{
    Guid OrderId { get; }
    DateTimeOffset OccurredAt { get; }
}

public sealed record OrderPlacedEvent(Guid OrderId, DateTimeOffset OccurredAt) : IOrderEvent;
