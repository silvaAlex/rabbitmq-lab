using MassTransit;
using Shared.Messaging;

namespace Order.Worker;

public static class DependencyInjection
{
    public static IServiceCollection AddOrderWorker(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IOrderStateStore, InMemoryOrderStateStore>();

        services.AddMassTransit(x =>
        {
            x.AddConsumer<Consumers.PaymentApprovedConsumer>();
            x.AddConsumer<Consumers.PaymentFailedConsumer>();
            x.AddConsumer<Consumers.InventoryReservedConsumer>();
            x.AddConsumer<Consumers.InventoryRejectedConsumer>();

            x.UsingRabbitMq((context, cfg) =>
            {
                var rabbitMqConfig = RabbitMqConfiguration.FromConfiguration(configuration);
                cfg.Host(rabbitMqConfig.Host, rabbitMqConfig.VHost, h =>
                {
                    h.Username(rabbitMqConfig.Username);
                    h.Password(rabbitMqConfig.Password);
                });

                cfg.ReceiveEndpoint("orders.update", endpoint =>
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
