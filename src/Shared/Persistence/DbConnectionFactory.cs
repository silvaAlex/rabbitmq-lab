using Npgsql;

namespace Shared.Persistence;

public interface IDbConnectionFactory
{
    NpgsqlConnection Create();
}

public sealed class DbConnectionFactory(string connectionString) : IDbConnectionFactory
{
    public NpgsqlConnection Create() => new(connectionString);
}
