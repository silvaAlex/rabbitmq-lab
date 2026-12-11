namespace Notification.Worker;

public static class DependencyInjection
{
    public static IServiceCollection AddNotificationWorker(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMassTransit(x =>
        {
            x.AddConsumer<Consumers.OrderPlacedConsumer>();
            x.UsingRabbitMq((context, cfg) =>
            {
                configuration["RabbitMQ:Host"] ?? "localhost",
                configuration["RabbitMQ:VirtualHost"] ?? "/",
                cfg.Host(configuration["RabbitMQ:Host"] ?? "localhost", configuration["RabbitMQ:VirtualHost"] ?? "/", h =>
                {
                    h.Username(configuration["RabbitMQ:Username"]) ?? throw new InvalidOperationException("RabbitMQ username not configured."));
                    h.Password(configuration["RabbitMQ:Password"]) ?? throw new InvalidOperationException("RabbitMQ password not configured."));
                });

                cfg.configureEndpoints(context);
            });
        });

        return services;
    }
}