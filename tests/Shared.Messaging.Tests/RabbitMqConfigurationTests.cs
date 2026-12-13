using Microsoft.Extensions.Configuration;
using Shared.Messaging;

namespace Shared.Messaging.Tests;

public sealed class RabbitMqConfigurationTests
{
    [Fact]
    public void FromConfiguration_ReadsRequiredSettings()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RABBITMQ_HOST"] = "rabbitmq",
                ["RABBITMQ_VHOST"] = "/",
                ["RABBITMQ_USERNAME"] = "guest",
                ["RABBITMQ_PASSWORD"] = "guest"
            })
            .Build();

        var result = RabbitMqConfiguration.FromConfiguration(configuration);

        Assert.Equal("rabbitmq", result.Host);
        Assert.Equal("/", result.VHost);
        Assert.Equal("guest", result.Username);
        Assert.Equal("guest", result.Password);
    }

    [Theory]
    [InlineData("RABBITMQ_HOST")]
    [InlineData("RABBITMQ_VHOST")]
    [InlineData("RABBITMQ_USERNAME")]
    [InlineData("RABBITMQ_PASSWORD")]
    public void FromConfiguration_ThrowsWhenRequiredSettingIsMissing(string missingKey)
    {
        var values = new Dictionary<string, string?>
        {
            ["RABBITMQ_HOST"] = "rabbitmq",
            ["RABBITMQ_VHOST"] = "/",
            ["RABBITMQ_USERNAME"] = "guest",
            ["RABBITMQ_PASSWORD"] = "guest"
        };
        values.Remove(missingKey);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();

        var exception = Assert.Throws<InvalidOperationException>(
            () => RabbitMqConfiguration.FromConfiguration(configuration));

        Assert.Contains(missingKey, exception.Message);
    }
}
