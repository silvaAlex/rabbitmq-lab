using MassTransit;
using Microsoft.Extensions.Configuration;

namespace Shared.Messaging;

public static class DependencyInjection
{
    public const int DefaultPrefetchCount = 5;

    public static IBusRegistrationConfigurator AddRabbitMq(
        this IBusRegistrationConfigurator configurator,
        IConfiguration configuration)
    {
        configurator.UsingRabbitMq((context, cfg) =>
        {
            cfg.ConfigureHost(configuration, publisherConfirmation: true);
            cfg.ConfigureEndpoints(context);
        });

        return configurator;
    }

    public static void ConfigureLabEndpoint(
        this IRabbitMqBusFactoryConfigurator cfg,
        string queueName,
        Action<IReceiveEndpointConfigurator> configure)
    {
        cfg.ReceiveEndpoint(queueName, endpoint =>
        {
            endpoint.PrefetchCount = DefaultPrefetchCount;
            configure(endpoint);
        });
    }

    public static void ConfigureHost(
        this IRabbitMqBusFactoryConfigurator cfg,
        IConfiguration configuration,
        bool publisherConfirmation = true)
    {
        var rabbitMqConfig = RabbitMqConfiguration.FromConfiguration(configuration);

        cfg.Host(rabbitMqConfig.Host, rabbitMqConfig.VHost, h =>
        {
            h.Username(rabbitMqConfig.Username);
            h.Password(rabbitMqConfig.Password);
            h.PublisherConfirmation = publisherConfirmation;
        });
    }
}
