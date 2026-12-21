using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Outbox.Publisher;
using Shared.Contracts.Orders;
using Shared.Persistence;

namespace OrderFlow.IntegrationTests;

public sealed class OutboxIntegrationTests(OutboxFixture fixture) : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _fixture = fixture;

    [Fact]
    public async Task Order_And_Event_Are_Persisted_In_The_Same_Transaction()
    {
        await _fixture.ResetAsync();
        var factory = _fixture.Provider.GetRequiredService<IDbConnectionFactory>();
        var orders = _fixture.Provider.GetRequiredService<OrderStore>();
        var outbox = _fixture.Provider.GetRequiredService<OutboxStore>();

        var orderId = Guid.NewGuid();
        await using var connection = factory.Create();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await orders.CreateAsync(orderId, Guid.NewGuid(), 99.80m, connection, transaction);
        await outbox.AppendAsync(connection, transaction, new OrderPlacedEvent(orderId, DateTimeOffset.UtcNow));
        await transaction.CommitAsync();

        Assert.NotNull(await orders.GetAsync(orderId));
        Assert.Equal(1, await CountAsync("outbox_messages", "event_type = 'OrderPlaced'"));
    }

    [Fact]
    public async Task Rollback_Does_Not_Persist_Order_Or_Event()
    {
        await _fixture.ResetAsync();
        var factory = _fixture.Provider.GetRequiredService<IDbConnectionFactory>();
        var orders = _fixture.Provider.GetRequiredService<OrderStore>();
        var outbox = _fixture.Provider.GetRequiredService<OutboxStore>();

        var orderId = Guid.NewGuid();
        await using var connection = factory.Create();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await orders.CreateAsync(orderId, Guid.NewGuid(), 10m, connection, transaction);
        await outbox.AppendAsync(connection, transaction, new OrderPlacedEvent(orderId, DateTimeOffset.UtcNow));
        await transaction.RollbackAsync();

        Assert.Null(await orders.GetAsync(orderId));
        Assert.Equal(0, await CountAsync("outbox_messages"));
    }

    [Fact]
    public async Task Two_Publishers_Do_Not_Claim_The_Same_Message()
    {
        await _fixture.ResetAsync();
        var outbox = _fixture.Provider.GetRequiredService<OutboxStore>();

        await InsertOutboxAsync(new OrderPlacedEvent(Guid.NewGuid(), DateTimeOffset.UtcNow));

        var first = await outbox.ClaimAsync("publisher-1", TimeSpan.FromSeconds(30), 10);
        var second = await outbox.ClaimAsync("publisher-2", TimeSpan.FromSeconds(30), 10);

        Assert.Single(first);
        Assert.Empty(second);
    }

    [Fact]
    public async Task Publisher_Drains_Pending_Messages_And_Marks_Them_Published()
    {
        await _fixture.ResetAsync();
        await InsertOutboxAsync(new OrderPlacedEvent(Guid.NewGuid(), DateTimeOffset.UtcNow));

        await WithPublisherAsync(async () =>
        {
            await WaitUntilAsync(async () =>
                await CountAsync("outbox_messages", "processed_at IS NOT NULL") >= 1,
                TimeSpan.FromSeconds(15));
        });

        Assert.True(await CountAsync("outbox_messages", "processed_at IS NOT NULL") >= 1);
    }

    [Fact]
    public async Task Duplicate_Delivery_Does_Not_Duplicate_Business_Effect()
    {
        await _fixture.ResetAsync();
        var publishEndpoint = _fixture.Provider.GetRequiredService<IPublishEndpoint>();
        var orderId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var message = new OrderPlacedEvent(orderId, DateTimeOffset.UtcNow);

        await using (var connection = _fixture.Provider.GetRequiredService<IDbConnectionFactory>().Create())
        {
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await _fixture.Provider.GetRequiredService<OrderStore>()
                .CreateAsync(orderId, Guid.NewGuid(), 99.80m, connection, transaction);
            await transaction.CommitAsync();
        }

        // Simulates a publisher that got the confirm but crashed before marking processed_at.
        await publishEndpoint.Publish(message, context => context.MessageId = messageId);
        await publishEndpoint.Publish(message, context => context.MessageId = messageId);
        await InsertOutboxAsync(new OrderPlacedEvent(orderId, DateTimeOffset.UtcNow), messageId);

        await WithPublisherAsync(async () =>
        {
            await WaitUntilAsync(async () =>
                (await StatusAsync(orderId)) == OrderStatus.Completed,
                TimeSpan.FromSeconds(20));
        });

        Assert.Equal(1, await CountOutboxAsync("PaymentApproved"));
        Assert.Equal(1, await CountOutboxAsync("InventoryReserved"));
        Assert.Equal(1, await CountProcessedAsync("payment", messageId.ToString("N")));
        Assert.Equal(1, await CountProcessedAsync("inventory", messageId.ToString("N")));
        Assert.Equal(2, await CountAsync("processed_messages", "consumer_name = 'order-update'"));
    }

    [Fact]
    public async Task Invalid_Event_Is_Quarantined_And_Recorded()
    {
        await _fixture.ResetAsync();

        await using var connection = _fixture.Provider.GetRequiredService<IDbConnectionFactory>().Create();
        await connection.OpenAsync();
        await using (var command = new NpgsqlCommand(
            """
            INSERT INTO outbox_messages (id, event_type, payload, occurred_at)
            VALUES (@id, 'UnknownEvent', '{}'::jsonb, now())
            """, connection))
        {
            command.Parameters.AddWithValue("id", Guid.NewGuid());
            await command.ExecuteNonQueryAsync();
        }

        await WithPublisherAsync(async () =>
        {
            await WaitUntilAsync(async () =>
                await CountAsync("outbox_messages", "quarantined_at IS NOT NULL") == 1,
                TimeSpan.FromSeconds(15));
        });

        Assert.Equal(1, await CountAsync("outbox_messages", "quarantined_at IS NOT NULL"));
        Assert.Equal(1, await CountAsync("outbox_messages", "last_error IS NOT NULL"));
    }

    [Fact]
    public async Task Out_Of_Order_Results_Still_Complete_The_Order()
    {
        await _fixture.ResetAsync();
        var orderId = Guid.NewGuid();
        var factory = _fixture.Provider.GetRequiredService<IDbConnectionFactory>();
        var orders = _fixture.Provider.GetRequiredService<OrderStore>();

        await using (var connection = factory.Create())
        {
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await orders.CreateAsync(orderId, Guid.NewGuid(), 50m, connection, transaction);
            await transaction.CommitAsync();
        }

        // Inventory result arrives before the payment result.
        await InsertOutboxAsync(new InventoryReserved(orderId, Guid.NewGuid(), DateTimeOffset.UtcNow));
        await InsertOutboxAsync(new PaymentApproved(orderId, Guid.NewGuid(), DateTimeOffset.UtcNow));

        await WithPublisherAsync(async () =>
        {
            await WaitUntilAsync(async () =>
                (await StatusAsync(orderId)) == OrderStatus.Completed,
                TimeSpan.FromSeconds(20));
        });

        Assert.Equal(OrderStatus.Completed, await StatusAsync(orderId));
    }

    private async Task WithPublisherAsync(Func<Task> action)
    {
        var publisher = new OutboxPublisherService(
            _fixture.Provider.GetRequiredService<OutboxStore>(),
            _fixture.Provider.GetRequiredService<IPublishEndpoint>(),
            _fixture.Provider.GetRequiredService<OutboxPublisherOptions>(),
            _fixture.Provider.GetRequiredService<ILogger<OutboxPublisherService>>());

        await publisher.StartAsync(CancellationToken.None);
        try
        {
            await action();
        }
        finally
        {
            await publisher.StopAsync(CancellationToken.None);
        }
    }

    private async Task InsertOutboxAsync(IOrderEvent message, Guid? id = null)
    {
        await using var connection = _fixture.Provider.GetRequiredService<IDbConnectionFactory>().Create();
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await _fixture.Provider.GetRequiredService<OutboxStore>()
            .AppendAsync(connection, transaction, message, id: id);
        await transaction.CommitAsync();
    }

    private async Task<int> CountAsync(string table, string? where = null)
    {
        await using var connection = _fixture.Provider.GetRequiredService<IDbConnectionFactory>().Create();
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            $"SELECT count(*) FROM {table}" + (where is null ? "" : $" WHERE {where}"), connection);
        return (int)(long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> CountOutboxAsync(string eventType)
    {
        await using var connection = _fixture.Provider.GetRequiredService<IDbConnectionFactory>().Create();
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM outbox_messages WHERE event_type = @eventType", connection);
        command.Parameters.AddWithValue("eventType", eventType);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> CountProcessedAsync(string consumerName, string messageKey)
    {
        await using var connection = _fixture.Provider.GetRequiredService<IDbConnectionFactory>().Create();
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT count(*)
            FROM processed_messages
            WHERE consumer_name = @consumerName AND message_key = @messageKey
            """, connection);
        command.Parameters.AddWithValue("consumerName", consumerName);
        command.Parameters.AddWithValue("messageKey", messageKey);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<string?> StatusAsync(Guid orderId)
    {
        await using var connection = _fixture.Provider.GetRequiredService<IDbConnectionFactory>().Create();
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT status FROM orders WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", orderId);
        return await command.ExecuteScalarAsync() as string;
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
                return;
            await Task.Delay(100);
        }

        throw new TimeoutException($"Condition was not met within {timeout}.");
    }
}
