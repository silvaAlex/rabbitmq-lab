using Npgsql;

namespace Shared.Persistence;

public sealed class IdempotencyStore(IDbConnectionFactory connectionFactory)
{
    public async Task<bool> TryMarkAsync(
        string consumerName,
        string messageKey,
        NpgsqlConnection? connection = null,
        NpgsqlTransaction? transaction = null,
        CancellationToken cancellationToken = default)
    {
        if (connection is not null)
            return await TryMarkInTransactionAsync(consumerName, messageKey, connection, transaction!, cancellationToken);

        await using var ownedConnection = connectionFactory.Create();
        await ownedConnection.OpenAsync(cancellationToken);
        await using var ownedTransaction = await ownedConnection.BeginTransactionAsync(cancellationToken);
        var inserted = await TryMarkInTransactionAsync(
            consumerName, messageKey, ownedConnection, ownedTransaction, cancellationToken);
        await ownedTransaction.CommitAsync(cancellationToken);
        return inserted;
    }

    private static async Task<bool> TryMarkInTransactionAsync(
        string consumerName,
        string messageKey,
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO processed_messages (consumer_name, message_key)
            VALUES (@consumerName, @messageKey)
            ON CONFLICT DO NOTHING
            """, connection, transaction);

        command.Parameters.AddWithValue("consumerName", consumerName);
        command.Parameters.AddWithValue("messageKey", messageKey);

        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }
}
