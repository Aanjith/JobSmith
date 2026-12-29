using JobSmith.Application.Abstractions;
using JobSmith.Domain;
using Microsoft.Extensions.Logging;

namespace JobSmith.Application;

/// <summary>Runs a job received from the queue, guarding against duplicate deliveries.</summary>
public sealed class JobProcessor(
    IJobRepository jobs,
    IUnitOfWork unitOfWork,
    JobHandlerRegistry handlers,
    JobOptions options,
    TimeProvider clock,
    ILogger<JobProcessor> logger)
{
    public async Task ProcessAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await ClaimAsync(jobId, cancellationToken);
        if (job is null)
        {
            return;
        }

        await RunAsync(job, cancellationToken);

        // The outcome must be stored even during shutdown. The save is rejected if the job was
        // recovered and claimed by another worker in the meantime.
        if (await unitOfWork.TrySaveAsync(CancellationToken.None))
        {
            logger.LogInformation("Job {JobId} is now {Status} (attempts: {Attempts})", job.Id, job.Status, job.Attempts);
        }
        else
        {
            logger.LogWarning("Job {JobId} was taken over by another worker; result discarded", job.Id);
        }
    }

    private async Task<Job?> ClaimAsync(Guid jobId, CancellationToken cancellationToken)
    {
        while (true)
        {
            var job = await jobs.FindAsync(jobId, cancellationToken);
            if (job is null)
            {
                logger.LogWarning("Job {JobId} does not exist; message ignored", jobId);
                return null;
            }

            if (!job.TryStart(clock.GetUtcNow()))
            {
                logger.LogInformation("Job {JobId} is already {Status}; duplicate message ignored", jobId, job.Status);
                return null;
            }

            if (await unitOfWork.TrySaveAsync(cancellationToken))
            {
                return job;
            }

            // The row changed under us: either another worker claimed it, or the dispatcher just
            // recorded the dispatch. Only a fresh read can tell which.
        }
    }

    private async Task RunAsync(Job job, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(options.Timeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        try
        {
            var handler = handlers.Find(job.Type)
                ?? throw new PermanentJobException($"No handler is registered for job type '{job.Type}'.");

            await handler.HandleAsync(new JobContext(job.Id, job.Payload, job.Attempts), linked.Token);
            job.Complete(clock.GetUtcNow());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            job.Release(clock.GetUtcNow());
        }
        catch (PermanentJobException exception)
        {
            logger.LogError(exception, "Job {JobId} failed permanently", job.Id);
            job.FailPermanently(exception.Message, clock.GetUtcNow());
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Job {JobId} failed on attempt {Attempt}", job.Id, job.Attempts);
            var error = timeout.IsCancellationRequested ? $"Timed out after {options.Timeout}." : exception.Message;
            job.RecordFailure(error, options.GetRetryDelay(job.Attempts), clock.GetUtcNow());
        }
    }
}
