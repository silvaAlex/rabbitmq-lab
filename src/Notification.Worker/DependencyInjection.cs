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
                cfg.ConfigureHost(configuration);

                cfg.ConfigureLabEndpoint("notifications", endpoint =>
                {
                    endpoint.UseMessageRetry(r =>
                    {
                        r.Ignore<ArgumentException>();
                        r.Intervals(
                            TimeSpan.FromSeconds(1),
                            TimeSpan.FromSeconds(5),
                            TimeSpan.FromSeconds(30));
                    });
                    endpoint.ConfigureConsumer<Consumers.OrderPlacedConsumer>(context);
                });
            });
        });

        return services;
    }
}
