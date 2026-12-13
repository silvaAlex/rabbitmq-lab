using Microsoft.Extensions.Configuration;

namespace Shared.Messaging;

public class RabbitMqConfiguration
{
    public required string Host { get; set; } = null!;
    public required string VHost { get; set; } = null!;
    public required string Username { get; set; } = null!;
    public required string Password { get; set; } = null!;

    public static RabbitMqConfiguration FromConfiguration(IConfiguration configuration)
    {
        return new RabbitMqConfiguration
        {
            Host = GetRequiredConfiguration(configuration, "RABBITMQ_HOST"),
            VHost = GetRequiredConfiguration(configuration, "RABBITMQ_VHOST"),
            Username = GetRequiredConfiguration(configuration, "RABBITMQ_USERNAME"),
            Password = GetRequiredConfiguration(configuration, "RABBITMQ_PASSWORD")
        };
    }

    private static string GetRequiredConfiguration(IConfiguration configuration, string key)
    {
        return configuration[key] ?? 
            throw new InvalidOperationException($"Configuration key '{key}' is required but not found.");
    }
}
