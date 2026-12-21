using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Order.Worker;
using Outbox.Publisher;
using Shared.Contracts.Orders;
using Shared.Messaging;
using Shared.Persistence;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace OrderFlow.IntegrationTests;

public sealed class OutboxFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres;
    private readonly RabbitMqContainer _rabbit;

    public ServiceProvider Provider { get; private set; } = null!;

    public string PostgresConnectionString => _postgres.GetConnectionString();

    public string RabbitMqConnectionString => _rabbit.GetConnectionString();

    public async Task CloseRabbitMqConnectionsAsync()
    {
        await _rabbit.ExecAsync(new[] { "rabbitmqctl", "close_all_connections", "consumer killed before ack" });
    }

    public OutboxFixture()
    {
        var schemaPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "infra", "sql", "001_init.sql"));

        _postgres = new PostgreSqlBuilder()
            .WithImage("postgres:17-alpine")
            .WithBindMount(schemaPath, "/docker-entrypoint-initdb.d/001_init.sql")
            .Build();

        _rabbit = new RabbitMqBuilder()
            .WithImage("rabbitmq:4-management-alpine")
            .Build();
    }

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _rabbit.StartAsync());

        var services = new ServiceCollection();
        services.AddLogging(b =>
        {
            b.SetMinimumLevel(LogLevel.Debug);
            b.AddProvider(new FileLoggerProvider());
        });

        services.AddSingleton<IDbConnectionFactory>(
            new DbConnectionFactory(_postgres.GetConnectionString()));
        services.AddSingleton<OutboxStore>();
        services.AddSingleton<IdempotencyStore>();
        services.AddSingleton<IdempotentOutboxAppender>();
        services.AddSingleton<OrderStore>();
        services.AddSingleton<OrderResultProcessor>();
        services.AddSingleton(new OutboxPublisherOptions
        {
            BatchSize = 10,
            PollInterval = TimeSpan.FromMilliseconds(50),
            LeaseDuration = TimeSpan.FromSeconds(5),
            MaxAttempts = 3
        });

        services.AddMassTransit(x =>
        {
            x.AddConsumer<Payment.Worker.Consumers.OrderPlacedConsumer>();
            x.AddConsumer<Inventory.Worker.Consumers.OrderPlacedConsumer>();
            x.AddConsumer<Order.Worker.Consumers.PaymentApprovedConsumer>();
            x.AddConsumer<Order.Worker.Consumers.PaymentFailedConsumer>();
            x.AddConsumer<Order.Worker.Consumers.InventoryReservedConsumer>();
            x.AddConsumer<Order.Worker.Consumers.InventoryRejectedConsumer>();

            x.UsingRabbitMq((context, cfg) =>
            {
                cfg.Host(new Uri(_rabbit.GetConnectionString()), h =>
                    h.PublisherConfirmation = true);

                cfg.ConfigureLabEndpoint("test.orders.payment", e =>
                    e.ConfigureConsumer<Payment.Worker.Consumers.OrderPlacedConsumer>(context));
                cfg.ConfigureLabEndpoint("test.orders.inventory", e =>
                    e.ConfigureConsumer<Inventory.Worker.Consumers.OrderPlacedConsumer>(context));
                cfg.ConfigureLabEndpoint("test.orders.update", e =>
                {
                    e.ConfigureConsumer<Order.Worker.Consumers.PaymentApprovedConsumer>(context);
                    e.ConfigureConsumer<Order.Worker.Consumers.PaymentFailedConsumer>(context);
                    e.ConfigureConsumer<Order.Worker.Consumers.InventoryReservedConsumer>(context);
                    e.ConfigureConsumer<Order.Worker.Consumers.InventoryRejectedConsumer>(context);
                });
            });
        });

        Provider = services.BuildServiceProvider();
        await Provider.GetRequiredService<IBusControl>().StartAsync();
    }

    public async Task ResetAsync()
    {
        await using var connection = Provider.GetRequiredService<IDbConnectionFactory>().Create();
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            "TRUNCATE orders, outbox_messages, processed_messages", connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        if (Provider is not null)
        {
            await Provider.GetRequiredService<IBusControl>().StopAsync();
            await Provider.DisposeAsync();
        }

        await Task.WhenAll(_postgres.DisposeAsync().AsTask(), _rabbit.DisposeAsync().AsTask());
    }
}
