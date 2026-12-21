using Order.Api.Application.Orders;
using Order.Api.Infrastructure.Orders;
using Shared.Persistence;

namespace Order.Api;

public static class DependencyInjection
{
    public static IServiceCollection AddApiServices(this IServiceCollection services, IConfiguration configuration)
    {
        var postgresOptions = PostgresOptions.FromConfiguration(configuration);

        services.AddSingleton(postgresOptions);
        services.AddSingleton<IDbConnectionFactory>(new DbConnectionFactory(postgresOptions.ConnectionString));
        services.AddSingleton<OutboxStore>();
        services.AddSingleton<OrderStore>();
        services.AddSingleton<IdempotencyStore>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<OrderService>();

        return services;
    }
}
