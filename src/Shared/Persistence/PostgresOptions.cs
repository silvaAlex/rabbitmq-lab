using Microsoft.Extensions.Configuration;

namespace Shared.Persistence;

public sealed class PostgresOptions
{
    public required string ConnectionString { get; init; }

    public static PostgresOptions FromConfiguration(IConfiguration configuration)
    {
        var connectionString = configuration["POSTGRES_CONNECTION_STRING"]
            ?? BuildConnectionString(configuration);

        return new PostgresOptions { ConnectionString = connectionString };
    }

    private static string BuildConnectionString(IConfiguration configuration)
    {
        var database = Required(configuration, "POSTGRES_DB");
        var username = Required(configuration, "POSTGRES_USER");
        var password = Required(configuration, "POSTGRES_PASSWORD");
        var host = configuration["POSTGRES_HOST"] ?? "localhost";
        var port = configuration["POSTGRES_PORT"] ?? "5432";

        return $"Host={host};Port={port};Database={database};Username={username};Password={password};Timeout=5";
    }

    private static string Required(IConfiguration configuration, string key)
    {
        return configuration[key]
            ?? throw new InvalidOperationException($"Configuration key '{key}' is required but not found.");
    }
}
