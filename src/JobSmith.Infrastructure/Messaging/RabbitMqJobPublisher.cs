using JobSmith.Application.Abstractions;
using RabbitMQ.Client;

namespace JobSmith.Infrastructure.Messaging;

public sealed class RabbitMqJobPublisher(RabbitMqConnection connection, RabbitMqOptions options)
    : IJobPublisher, IAsyncDisposable
{
    // With confirm tracking on, BasicPublishAsync completes only after the broker accepted the message.
    private static readonly CreateChannelOptions ChannelOptions = new(
        publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private IChannel? _channel;

    public async Task PublishAsync(Guid jobId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_channel is not { IsOpen: true })
            {
                if (_channel is not null)
                {
                    await _channel.DisposeAsync();
                    _channel = null;
                }

                _channel = await connection.OpenChannelAsync(ChannelOptions, cancellationToken);
            }

            var properties = new BasicProperties { Persistent = true, MessageId = jobId.ToString() };
            await _channel.BasicPublishAsync(
                exchange: string.Empty, routingKey: options.QueueName, mandatory: true,
                basicProperties: properties, body: jobId.ToByteArray(), cancellationToken: cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        _lock.Dispose();
    }
}
