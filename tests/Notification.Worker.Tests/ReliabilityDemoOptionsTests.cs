using Microsoft.Extensions.Configuration;

namespace Notification.Worker.Tests;

public sealed class ReliabilityDemoOptionsTests
{
    [Fact]
    public void FromConfiguration_ParsesReliabilityDemoOptions()
    {
        var transientOrderId = Guid.NewGuid();
        var definitiveOrderId = Guid.NewGuid();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Reliability:TransientFailureOrderId"] = transientOrderId.ToString(),
                ["Reliability:TransientFailureAttempts"] = "3",
                ["Reliability:DefinitiveFailureOrderId"] = definitiveOrderId.ToString()
            })
            .Build();

        var options = ReliabilityDemoOptions.FromConfiguration(configuration);

        Assert.Equal(transientOrderId, options.TransientFailureOrderId);
        Assert.Equal(3, options.TransientFailureAttempts);
        Assert.Equal(definitiveOrderId, options.DefinitiveFailureOrderId);
    }

    [Fact]
    public void TryGetTransientAttempt_ReturnsTrueOnlyForConfiguredAttempts()
    {
        var orderId = Guid.NewGuid();
        var options = new ReliabilityDemoOptions
        {
            TransientFailureOrderId = orderId,
            TransientFailureAttempts = 2
        };

        Assert.True(options.TryGetTransientAttempt(orderId, out var firstAttempt));
        Assert.Equal(1, firstAttempt);
        Assert.True(options.TryGetTransientAttempt(orderId, out var secondAttempt));
        Assert.Equal(2, secondAttempt);
        Assert.False(options.TryGetTransientAttempt(orderId, out var thirdAttempt));
        Assert.Equal(3, thirdAttempt);
    }
}
