using MassTransit;
using Microsoft.Extensions.Configuration;

namespace Shared.Messaging;

public static class DependencyInjection
{
    public static IBusRegistrationConfigurator AddRabbitMq(this IBusRegistrationConfigurator configurator, IConfiguration configuration)
    {
        var rabbitMqConfig = RabbitMqConfiguration.FromConfiguration(configuration);

        configurator.UsingRabbitMq((context, cfg) =>
        {
            cfg.Host(rabbitMqConfig.Host, rabbitMqConfig.VHost, h =>
            {
                h.Username(rabbitMqConfig.Username);
                h.Password(rabbitMqConfig.Password);
            });
        });

        return configurator;
    }
}