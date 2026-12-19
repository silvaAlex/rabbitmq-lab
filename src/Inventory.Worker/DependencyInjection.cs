using MassTransit;
using Shared.Messaging;

namespace Inventory.Worker;

public static class DependencyInjection
{
    public static IServiceCollection AddInventoryWorker(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMassTransit(x =>
        {
            x.AddConsumer<Consumers.OrderPlacedConsumer>();

            x.UsingRabbitMq((context, cfg) =>
            {
                var rabbitMqConfig = RabbitMqConfiguration.FromConfiguration(configuration);
                cfg.Host(rabbitMqConfig.Host, rabbitMqConfig.VHost, h =>
                {
                    h.Username(rabbitMqConfig.Username);
                    h.Password(rabbitMqConfig.Password);
                });

                cfg.ReceiveEndpoint("orders.inventory", endpoint =>
                {
                    endpoint.ConfigureConsumer<Consumers.OrderPlacedConsumer>(context);
                });
            });
        });

        return services;
    }
}
