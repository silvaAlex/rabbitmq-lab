using Npgsql;
using Shared.Contracts;
using Shared.Contracts.Orders;
using System.Text.Json;

namespace Shared.Persistence;

public sealed class OutboxStore(IDbConnectionFactory connectionFactory)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task AppendAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        IOrderEvent message,
        CancellationToken cancellationToken = default,
        Guid? id = null)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO outbox_messages (id, event_type, payload, occurred_at)
            VALUES (@id, @eventType, @payload::jsonb, @occurredAt)
            """, connection, transaction);

        command.Parameters.AddWithValue("id", id ?? Guid.NewGuid());
        command.Parameters.AddWithValue("eventType", OutboxEventTypes.GetName(message));
        command.Parameters.AddWithValue("payload", JsonSerializer.Serialize(message, message.GetType(), JsonOptions));
        command.Parameters.AddWithValue("occurredAt", message.OccurredAt.UtcDateTime);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OutboxMessage>> ClaimAsync(
        string owner,
        TimeSpan leaseDuration,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = new NpgsqlCommand(
            """
            UPDATE outbox_messages
            SET lease_owner = @owner,
                lease_until = now() + @lease
            WHERE id IN (
                SELECT id
                FROM outbox_messages
                WHERE processed_at IS NULL
                    AND quarantined_at IS NULL
                    AND (lease_until IS NULL OR lease_until < now())
                ORDER BY created_at
                LIMIT @batchSize
                FOR UPDATE SKIP LOCKED
            )
            RETURNING id, event_type, payload::text, occurred_at, created_at, attempts
            """, connection);

        command.Parameters.AddWithValue("owner", owner);
        command.Parameters.AddWithValue("lease", leaseDuration);
        command.Parameters.AddWithValue("batchSize", batchSize);

        var messages = new List<OutboxMessage>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            messages.Add(new OutboxMessage(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                new DateTimeOffset(reader.GetDateTime(3)),
                new DateTimeOffset(reader.GetDateTime(4)),
                reader.GetInt32(5)));
        }

        return messages;
    }

    public async Task MarkPublishedAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            UPDATE outbox_messages
            SET processed_at = now(),
                lease_owner = NULL,
                lease_until = NULL,
                last_error = NULL
            WHERE id = @id
            """, connection);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task MarkFailedAsync(
        Guid id,
        string error,
        int maxAttempts,
        CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            UPDATE outbox_messages
            SET attempts = attempts + 1,
                last_error = @error,
                lease_owner = NULL,
                lease_until = NULL,
                quarantined_at = CASE WHEN attempts + 1 >= @maxAttempts THEN now() ELSE NULL END
            WHERE id = @id
            """, connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("error", error);
        command.Parameters.AddWithValue("maxAttempts", maxAttempts);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task ReleaseExpiredLeasesAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            UPDATE outbox_messages
            SET lease_owner = NULL,
                lease_until = NULL
            WHERE processed_at IS NULL
                AND quarantined_at IS NULL
                AND lease_until IS NOT NULL
                AND lease_until < now()
            """, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private NpgsqlConnection CreateConnection() => connectionFactory.Create();
}
