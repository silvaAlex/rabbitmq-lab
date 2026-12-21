using MassTransit;
using Shared.Messaging;
using Shared.Persistence;

namespace Order.Worker;

public static class DependencyInjection
{
    public static IServiceCollection AddOrderWorker(this IServiceCollection services, IConfiguration configuration)
    {
        var postgresOptions = PostgresOptions.FromConfiguration(configuration);
        services.AddSingleton(postgresOptions);
        services.AddSingleton<IDbConnectionFactory>(new DbConnectionFactory(postgresOptions.ConnectionString));
        services.AddSingleton<IdempotencyStore>();
        services.AddSingleton<OrderStore>();
        services.AddSingleton<OrderResultProcessor>();

        services.AddMassTransit(x =>
        {
            x.AddConsumer<Consumers.PaymentApprovedConsumer>();
            x.AddConsumer<Consumers.PaymentFailedConsumer>();
            x.AddConsumer<Consumers.InventoryReservedConsumer>();
            x.AddConsumer<Consumers.InventoryRejectedConsumer>();

            x.UsingRabbitMq((context, cfg) =>
            {
                cfg.ConfigureHost(configuration);

                cfg.ConfigureLabEndpoint("orders.update", endpoint =>
                {
                    endpoint.ConfigureConsumer<Consumers.PaymentApprovedConsumer>(context);
                    endpoint.ConfigureConsumer<Consumers.PaymentFailedConsumer>(context);
                    endpoint.ConfigureConsumer<Consumers.InventoryReservedConsumer>(context);
                    endpoint.ConfigureConsumer<Consumers.InventoryRejectedConsumer>(context);
                });
            });
        });

        return services;
    }
}
