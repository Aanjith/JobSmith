using JobSmith.Application.Abstractions;
using JobSmith.Domain;

namespace JobSmith.Application;

public sealed class UnknownJobTypeException(string jobType, IEnumerable<string> supported)
    : Exception($"Unknown job type '{jobType}'. Supported types: {string.Join(", ", supported)}.");

/// <summary>Accepts jobs and reports on them. Publishing is left to <see cref="JobDispatcher"/>.</summary>
public sealed class JobService(
    IJobRepository jobs,
    IUnitOfWork unitOfWork,
    JobHandlerRegistry handlers,
    JobOptions options,
    TimeProvider clock)
{
    public async Task<Job> SubmitAsync(string type, string payload, CancellationToken cancellationToken)
    {
        if (handlers.Find(type) is null)
        {
            throw new UnknownJobTypeException(type, handlers.JobTypes);
        }

        var job = Job.Create(type, payload, options.MaxAttempts, clock.GetUtcNow());
        jobs.Add(job);
        await unitOfWork.TrySaveAsync(cancellationToken);
        return job;
    }

    public Task<Job?> FindAsync(Guid id, CancellationToken cancellationToken) => jobs.FindAsync(id, cancellationToken);
}
