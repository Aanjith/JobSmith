using JobSmith.Application;

namespace JobSmith.Worker;

/// <summary>Periodically publishes pending jobs and recovers abandoned ones.</summary>
public sealed class DispatcherService(
    IServiceScopeFactory scopes, JobOptions options, ILogger<DispatcherService> logger) : BackgroundService
{
    private static readonly TimeSpan ErrorDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = options.DispatchInterval;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<StaleJobRecovery>().RecoverAsync(stoppingToken);
                var dispatched = await scope.ServiceProvider.GetRequiredService<JobDispatcher>().DispatchAsync(stoppingToken);

                if (dispatched == options.DispatchBatchSize)
                {
                    delay = TimeSpan.Zero; // A full batch means more jobs are probably waiting.
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Dispatching failed; retrying in {Delay}", ErrorDelay);
                delay = ErrorDelay;
            }

            await Task.Delay(delay, stoppingToken);
        }
    }
}
