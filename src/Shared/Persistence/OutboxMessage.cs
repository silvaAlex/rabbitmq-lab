namespace Shared.Persistence;

public sealed record OutboxMessage(
    Guid Id,
    string EventType,
    string Payload,
    DateTimeOffset OccurredAt,
    DateTimeOffset CreatedAt,
    int Attempts);
