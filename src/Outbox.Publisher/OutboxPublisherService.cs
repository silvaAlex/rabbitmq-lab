using MassTransit;
using Shared.Contracts;
using Shared.Persistence;

namespace Outbox.Publisher;

public sealed class OutboxPublisherService(
    OutboxStore outbox,
    IPublishEndpoint publishEndpoint,
    OutboxPublisherOptions options,
    ILogger<OutboxPublisherService> logger) : BackgroundService
{
    private readonly string _owner = $"{Environment.MachineName}:{Guid.NewGuid():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "Outbox publisher {Owner} started. Batch={BatchSize}, Lease={Lease}, MaxAttempts={MaxAttempts}",
            _owner, options.BatchSize, options.LeaseDuration, options.MaxAttempts);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await outbox.ReleaseExpiredLeasesAsync(stoppingToken);

                var messages = await outbox.ClaimAsync(
                    _owner,
                    options.LeaseDuration,
                    options.BatchSize,
                    stoppingToken);

                if (messages.Count == 0)
                {
                    await Task.Delay(options.PollInterval, stoppingToken);
                    continue;
                }

                foreach (var message in messages)
                {
                    await PublishAsync(message, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Outbox publisher cycle failed. Retrying after poll interval.");
                await Task.Delay(options.PollInterval, stoppingToken);
            }
        }
    }

    private async Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var payload = OutboxEventTypes.Deserialize(message.EventType, message.Payload);
            var messageType = payload.GetType();

            // Publish() awaits the broker confirmation (PublisherConfirmation is enabled on the host).
            // The outbox row id is reused as the broker message id so a re-publish after a crash is a duplicate.
            await publishEndpoint.Publish(
                payload,
                messageType,
                context => context.MessageId = message.Id,
                cancellationToken);
            await outbox.MarkPublishedAsync(message.Id, cancellationToken);

            logger.LogInformation(
                "Outbox message {Id} ({EventType}) published and marked as processed.",
                message.Id,
                message.EventType);
        }
        catch (Exception ex)
        {
            await outbox.MarkFailedAsync(message.Id, ex.ToString(), options.MaxAttempts, cancellationToken);
            logger.LogError(
                ex,
                "Outbox message {Id} ({EventType}) failed. Attempts={Attempts}",
                message.Id,
                message.EventType,
                message.Attempts + 1);
        }
    }
}
