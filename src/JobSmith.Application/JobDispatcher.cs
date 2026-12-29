using JobSmith.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace JobSmith.Application;

/// <summary>Publishes pending jobs to the queue (the jobs table doubles as a transactional outbox).</summary>
public sealed class JobDispatcher(
    IJobRepository jobs,
    IUnitOfWork unitOfWork,
    IJobPublisher publisher,
    JobOptions options,
    TimeProvider clock,
    ILogger<JobDispatcher> logger)
{
    /// <summary>Dispatches one batch and returns how many jobs were published.</summary>
    public async Task<int> DispatchAsync(CancellationToken cancellationToken)
    {
        var dispatched = 0;

        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            var now = clock.GetUtcNow();
            var batch = await jobs.LockDispatchableAsync(
                now, now - options.RedispatchAfter, options.DispatchBatchSize, cancellationToken);

            foreach (var job in batch)
            {
                try
                {
                    await publisher.PublishAsync(job.Id, cancellationToken);
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    // Keep what was already published; the rest is picked up by a later run.
                    logger.LogWarning(exception, "Publishing failed after {Count} of {Total} jobs", dispatched, batch.Count);
                    break;
                }

                job.MarkDispatched(clock.GetUtcNow());
                dispatched++;
            }

            await unitOfWork.TrySaveAsync(cancellationToken);
        }, cancellationToken);

        return dispatched;
    }
}
