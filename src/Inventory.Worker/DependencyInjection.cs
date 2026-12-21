using MassTransit;
using Shared.Messaging;
using Shared.Persistence;

namespace Inventory.Worker;

public static class DependencyInjection
{
    public static IServiceCollection AddInventoryWorker(this IServiceCollection services, IConfiguration configuration)
    {
        var postgresOptions = PostgresOptions.FromConfiguration(configuration);
        services.AddSingleton(postgresOptions);
        services.AddSingleton<IDbConnectionFactory>(new DbConnectionFactory(postgresOptions.ConnectionString));
        services.AddSingleton<OutboxStore>();
        services.AddSingleton<IdempotencyStore>();
        services.AddSingleton<IdempotentOutboxAppender>();

        services.AddMassTransit(x =>
        {
            x.AddConsumer<Consumers.OrderPlacedConsumer>();

            x.UsingRabbitMq((context, cfg) =>
            {
                cfg.ConfigureHost(configuration);

                cfg.ReceiveEndpoint("orders.inventory", endpoint =>
                {
                    endpoint.ConfigureConsumer<Consumers.OrderPlacedConsumer>(context);
                });
            });
        });

        return services;
    }
}
