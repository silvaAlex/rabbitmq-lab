using MassTransit;
using Shared.Messaging;
using Shared.Persistence;

namespace Payment.Worker;

public static class DependencyInjection
{
    public static IServiceCollection AddPaymentWorker(this IServiceCollection services, IConfiguration configuration)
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

                cfg.ReceiveEndpoint("orders.payment", endpoint =>
                {
                    endpoint.ConfigureConsumer<Consumers.OrderPlacedConsumer>(context);
                });
            });
        });

        return services;
    }
}
