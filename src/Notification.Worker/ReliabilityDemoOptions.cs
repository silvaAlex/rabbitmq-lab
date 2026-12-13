namespace Notification.Worker;

public sealed class ReliabilityDemoOptions
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, int> _transientAttempts = new();

    public Guid? TransientFailureOrderId { get; init; }
    public int TransientFailureAttempts { get; init; } = 2;
    public Guid? DefinitiveFailureOrderId { get; init; }

    public static ReliabilityDemoOptions FromConfiguration(IConfiguration configuration)
    {
        return new ReliabilityDemoOptions
        {
            TransientFailureOrderId = ParseOptionalGuid(
                configuration["Reliability:TransientFailureOrderId"]),
            TransientFailureAttempts = ParseAttempts(
                configuration["Reliability:TransientFailureAttempts"]),
            DefinitiveFailureOrderId = ParseOptionalGuid(
                configuration["Reliability:DefinitiveFailureOrderId"])
        };
    }

    public bool TryGetTransientAttempt(Guid orderId, out int attempt)
    {
        lock (_sync)
        {
            _transientAttempts.TryGetValue(orderId, out attempt);
            attempt++;
            _transientAttempts[orderId] = attempt;
            return attempt <= TransientFailureAttempts;
        }
    }

    private static Guid? ParseOptionalGuid(string? value)
    {
        return Guid.TryParse(value, out var result) ? result : null;
    }

    private static int ParseAttempts(string? value)
    {
        return int.TryParse(value, out var attempts) && attempts > 0
            ? attempts
            : 2;
    }
}
