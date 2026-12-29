using JobSmith.Application;
using JobSmith.Application.Abstractions;

namespace JobSmith.Worker;

/// <summary>Listens to the queue and runs each job in its own scope, reconnecting when needed.</summary>
public sealed class ConsumerService(
    IJobConsumer consumer, IServiceScopeFactory scopes, ILogger<ConsumerService> logger) : BackgroundService
{
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await consumer.ConsumeAsync(ProcessAsync, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Queue connection failed; reconnecting in {Delay}", ReconnectDelay);
                await Task.Delay(ReconnectDelay, stoppingToken);
            }
        }
    }

    private async Task ProcessAsync(Guid jobId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<JobProcessor>().ProcessAsync(jobId, cancellationToken);
    }
}
