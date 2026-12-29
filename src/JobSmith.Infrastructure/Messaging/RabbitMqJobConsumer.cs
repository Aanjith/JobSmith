using JobSmith.Application.Abstractions;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace JobSmith.Infrastructure.Messaging;

public sealed class RabbitMqJobConsumer(
    RabbitMqConnection connection, RabbitMqOptions options, ILogger<RabbitMqJobConsumer> logger) : IJobConsumer
{
    private const int GuidLength = 16;
    private static readonly TimeSpan RequeueDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(20);

    public async Task ConsumeAsync(Func<Guid, CancellationToken, Task> onJob, CancellationToken cancellationToken)
    {
        await using var channel = await connection.OpenChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: false,
                publisherConfirmationTrackingEnabled: false,
                consumerDispatchConcurrency: options.Concurrency),
            cancellationToken);

        await channel.BasicQosAsync(0, options.Concurrency, global: false, cancellationToken);

        var closed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, args) =>
        {
            closed.TrySetResult(args.ReplyText);
            return Task.CompletedTask;
        };

        using var slots = new SemaphoreSlim(options.Concurrency, options.Concurrency);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.UnregisteredAsync += (_, _) =>
        {
            // Raised when the server cancels the consumer, e.g. because the queue was deleted.
            closed.TrySetResult("The consumer was cancelled.");
            return Task.CompletedTask;
        };
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            // The body is only valid until the first await.
            Guid? jobId = delivery.Body.Length == GuidLength ? new Guid(delivery.Body.Span) : null;

            await slots.WaitAsync(CancellationToken.None);
            try
            {
                await HandleAsync(channel, delivery.DeliveryTag, jobId, onJob, cancellationToken);
            }
            finally
            {
                slots.Release();
            }
        };

        var consumerTag = await channel.BasicConsumeAsync(options.QueueName, autoAck: false, consumer, cancellationToken);
        logger.LogInformation("Listening on queue {Queue}", options.QueueName);

        try
        {
            var reason = await closed.Task.WaitAsync(cancellationToken);
            throw new InvalidOperationException($"Queue consumer stopped: {reason}");
        }
        finally
        {
            if (channel.IsOpen && !closed.Task.IsCompleted)
            {
                await channel.BasicCancelAsync(consumerTag, noWait: false, CancellationToken.None);
            }

            // Let running jobs store their outcome before the channel is closed.
            for (var i = 0; i < options.Concurrency; i++)
            {
                await slots.WaitAsync(cancellationToken.IsCancellationRequested ? ShutdownTimeout : Timeout.InfiniteTimeSpan, CancellationToken.None);
            }
        }
    }

    private async Task HandleAsync(
        IChannel channel, ulong deliveryTag, Guid? jobId,
        Func<Guid, CancellationToken, Task> onJob, CancellationToken cancellationToken)
    {
        try
        {
            if (jobId is null)
            {
                logger.LogError("Malformed message moved to {Queue}", options.DeadLetterQueueName);
                await channel.BasicRejectAsync(deliveryTag, requeue: false, CancellationToken.None);
                return;
            }

            try
            {
                await onJob(jobId.Value, cancellationToken);
            }
            catch (Exception exception)
            {
                // Job failures are handled by the processor, so this is infrastructure trouble
                // such as an unreachable database. Give the message back and try again shortly.
                if (!cancellationToken.IsCancellationRequested)
                {
                    logger.LogError(exception, "Could not process job {JobId}; message requeued", jobId);
                    await Task.Delay(RequeueDelay, CancellationToken.None);
                }

                await channel.BasicNackAsync(deliveryTag, multiple: false, requeue: true, CancellationToken.None);
                return;
            }

            await channel.BasicAckAsync(deliveryTag, multiple: false, CancellationToken.None);
        }
        catch (Exception exception)
        {
            // The channel is gone. The broker redelivers the message and the claim check drops it if needed.
            logger.LogWarning(exception, "Could not acknowledge job {JobId}", jobId);
        }
    }
}
