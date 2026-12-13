using MassTransit;
using Shared.Messaging;

namespace Notification.Worker;


public static class DependencyInjection
{
    public static IServiceCollection AddNotificationWorker(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<ReliabilityDemoOptions>(
            ReliabilityDemoOptions.FromConfiguration(configuration));
        services.AddSingleton<IOrderIdempotencyStore, InMemoryOrderIdempotencyStore>();

        services.AddMassTransit(x =>
        {
            x.AddConsumer<Consumers.OrderPlacedConsumer>();
            x.UsingRabbitMq((context, cfg) =>
            {
                ConfigureRabbitMq(cfg, configuration);
                ConfigureConsumers(cfg, context);
            });
        });

        return services;
    }

    private static void ConfigureRabbitMq(IRabbitMqBusFactoryConfigurator cfg, IConfiguration configuration)
    {
        var rabbitMqConfig = RabbitMqConfiguration.FromConfiguration(configuration);

        cfg.Host(rabbitMqConfig.Host, rabbitMqConfig.VHost, h =>
        {
            h.Username(rabbitMqConfig.Username);
            h.Password(rabbitMqConfig.Password);
        });
    }

    private static void ConfigureRetry(IRabbitMqReceiveEndpointConfigurator endpoint)
    {
        endpoint.UseMessageRetry(r =>
        {
            r.Ignore<ArgumentException>();
            r.Intervals(
                TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(30));
        });
    }

    private static void ConfigureConsumers(IRabbitMqBusFactoryConfigurator cfg, IBusRegistrationContext context)
    {
       cfg.ReceiveEndpoint("notifications", endpoint =>
        {
            ConfigureRetry(endpoint);
            endpoint.ConfigureConsumer<Consumers.OrderPlacedConsumer>(context);
        });
    }


}