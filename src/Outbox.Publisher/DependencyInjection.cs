using MassTransit;
using Outbox.Publisher;
using Shared.Messaging;
using Shared.Persistence;

namespace Outbox.Publisher;

public static class DependencyInjection
{
    public static IServiceCollection AddOutboxPublisher(this IServiceCollection services, IConfiguration configuration)
    {
        var postgresOptions = PostgresOptions.FromConfiguration(configuration);
        services.AddSingleton(postgresOptions);
        services.AddSingleton<IDbConnectionFactory>(new DbConnectionFactory(postgresOptions.ConnectionString));
        services.AddSingleton<OutboxStore>();
        services.AddSingleton(OutboxPublisherOptions.FromConfiguration(configuration));
        services.AddHostedService<OutboxPublisherService>();

        services.AddMassTransit(x =>
        {
            x.UsingRabbitMq((context, cfg) =>
            {
                // Publisher Confirmation: Publish() only completes after the broker acknowledges the message.
                cfg.ConfigureHost(configuration, publisherConfirmation: true);
                cfg.ConfigureEndpoints(context);
            });
        });

        return services;
    }
}
