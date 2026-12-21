using Microsoft.Extensions.Configuration;

namespace Outbox.Publisher;

public sealed class OutboxPublisherOptions
{
    public int BatchSize { get; init; } = 50;
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(200);
    public TimeSpan LeaseDuration { get; init; } = TimeSpan.FromSeconds(30);
    public int MaxAttempts { get; init; } = 5;

    public static OutboxPublisherOptions FromConfiguration(IConfiguration configuration)
    {
        return new OutboxPublisherOptions
        {
            BatchSize = ReadInt(configuration, "Outbox:BatchSize", 50),
            PollInterval = TimeSpan.FromMilliseconds(ReadInt(configuration, "Outbox:PollIntervalMs", 200)),
            LeaseDuration = TimeSpan.FromSeconds(ReadInt(configuration, "Outbox:LeaseDurationSeconds", 30)),
            MaxAttempts = ReadInt(configuration, "Outbox:MaxAttempts", 5)
        };
    }

    private static int ReadInt(IConfiguration configuration, string key, int fallback)
    {
        return int.TryParse(configuration[key], out var value) && value > 0 ? value : fallback;
    }
}
