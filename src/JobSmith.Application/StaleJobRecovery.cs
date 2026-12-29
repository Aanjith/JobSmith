using JobSmith.Application.Abstractions;
using JobSmith.Domain;
using Microsoft.Extensions.Logging;

namespace JobSmith.Application;

/// <summary>Recovers jobs left in <see cref="JobStatus.Processing"/> by a worker that crashed.</summary>
public sealed class StaleJobRecovery(
    IJobRepository jobs,
    IUnitOfWork unitOfWork,
    JobOptions options,
    TimeProvider clock,
    ILogger<StaleJobRecovery> logger)
{
    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        var startedBefore = clock.GetUtcNow() - options.Timeout - options.StaleGracePeriod;

        foreach (var id in await jobs.GetStaleIdsAsync(startedBefore, options.DispatchBatchSize, cancellationToken))
        {
            var job = await jobs.FindAsync(id, cancellationToken);
            if (job is not { Status: JobStatus.Processing } || job.StartedAt >= startedBefore)
            {
                continue;
            }

            job.RecordFailure("The worker stopped before the job finished.", TimeSpan.Zero, clock.GetUtcNow());
            if (await unitOfWork.TrySaveAsync(cancellationToken))
            {
                logger.LogWarning("Recovered abandoned job {JobId}; it is now {Status}", id, job.Status);
            }
        }
    }
}
