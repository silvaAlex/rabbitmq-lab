using System.Collections.Concurrent;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Shared.Contracts.Orders;
using Shared.Messaging;
using Shared.Persistence;

namespace OrderFlow.IntegrationTests;

public sealed record RedeliveryProbeEvent(Guid ProbeId);

public sealed class RedeliveryProbeState
{
    public ConcurrentQueue<bool> Deliveries { get; } = new();
    public TaskCompletionSource FirstDelivery { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ReleaseFirst { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Redelivery { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

public sealed class RedeliveryProbeConsumer(
    IdempotentOutboxAppender appender,
    RedeliveryProbeState state) : IConsumer<RedeliveryProbeEvent>
{
    public async Task Consume(ConsumeContext<RedeliveryProbeEvent> context)
    {
        var redelivered = context.ReceiveContext.Redelivered;
        state.Deliveries.Enqueue(redelivered);

        var messageKey = context.MessageId!.Value.ToString("N");
        await appender.AppendOnceAsync(
            "redelivery-probe",
            messageKey,
            new PaymentApproved(context.Message.ProbeId, Guid.NewGuid(), DateTimeOffset.UtcNow),
            context.CancellationToken);

        if (redelivered)
        {
            state.Redelivery.TrySetResult();
            return;
        }

        state.FirstDelivery.TrySetResult();
        await state.ReleaseFirst.Task.WaitAsync(context.CancellationToken);
    }
}

public sealed class ConsumerRedeliveryTests(OutboxFixture fixture) : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _fixture = fixture;

    [Fact]
    public async Task Kill_Before_Ack_Redelivers_Without_Duplicate_Effect()
    {
        await _fixture.ResetAsync();

        var probeId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var state = new RedeliveryProbeState();

        await using var first = BuildProvider(state);
        await first.GetRequiredService<IBusControl>().StartAsync();

        await first.GetRequiredService<IPublishEndpoint>().Publish(
            new RedeliveryProbeEvent(probeId),
            context => context.MessageId = messageId);

        await WaitUntilAsync(() => state.FirstDelivery.Task.IsCompleted, TimeSpan.FromSeconds(20));
        Assert.Equal(1, await CountProcessedAsync(messageId));

        // Efeito já commitado, mas Consume() ainda não retornou: sem ack.
        await _fixture.CloseRabbitMqConnectionsAsync();
        state.ReleaseFirst.TrySetResult();
        await first.GetRequiredService<IBusControl>().StopAsync();

        await using var second = BuildProvider(state);
        await second.GetRequiredService<IBusControl>().StartAsync();

        await WaitUntilAsync(() => state.Redelivery.Task.IsCompleted, TimeSpan.FromSeconds(20));

        Assert.Equal(new[] { false, true }, state.Deliveries.ToArray());
        Assert.Equal(1, await CountProcessedAsync(messageId));
        Assert.Equal(1, await CountOutboxAsync(probeId));
    }

    private ServiceProvider BuildProvider(RedeliveryProbeState state)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDbConnectionFactory>(new DbConnectionFactory(_fixture.PostgresConnectionString));
        services.AddSingleton<OutboxStore>();
        services.AddSingleton<IdempotencyStore>();
        services.AddSingleton<IdempotentOutboxAppender>();
        services.AddSingleton(state);

        services.AddMassTransit(x =>
        {
            x.AddConsumer<RedeliveryProbeConsumer>();

            x.UsingRabbitMq((context, cfg) =>
            {
                cfg.Host(new Uri(_fixture.RabbitMqConnectionString), h => h.PublisherConfirmation = true);
                cfg.ConfigureLabEndpoint("test.redelivery", endpoint =>
                    endpoint.ConfigureConsumer<RedeliveryProbeConsumer>(context));
            });
        });

        return services.BuildServiceProvider();
    }

    private async Task<int> CountProcessedAsync(Guid messageId)
    {
        await using var connection = _fixture.Provider.GetRequiredService<IDbConnectionFactory>().Create();
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT count(*) FROM processed_messages
            WHERE consumer_name = 'redelivery-probe' AND message_key = @key
            """, connection);
        command.Parameters.AddWithValue("key", messageId.ToString("N"));
        return (int)(long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<int> CountOutboxAsync(Guid probeId)
    {
        await using var connection = _fixture.Provider.GetRequiredService<IDbConnectionFactory>().Create();
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT count(*) FROM outbox_messages
            WHERE event_type = 'PaymentApproved' AND payload->>'orderId' = @id
            """, connection);
        command.Parameters.AddWithValue("id", probeId.ToString());
        return (int)(long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
                return;
            await Task.Delay(100);
        }

        throw new TimeoutException($"Condition was not met within {timeout}.");
    }
}
