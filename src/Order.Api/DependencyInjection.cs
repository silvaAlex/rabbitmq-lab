using MassTransit;
using Shared.Messaging;

namespace Order.Api;

public static class DependencyInjection
{
    public static IServiceCollection AddApiServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMassTransit(x =>
        {
            x.AddRabbitMq(configuration);
        });

        return services;
    }
}