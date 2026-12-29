using JobSmith.Domain;

namespace JobSmith.Application.Abstractions;

public interface IJobRepository
{
    void Add(Job job);

    Task<Job?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Locks and returns pending jobs that are due and were not dispatched since
    /// <paramref name="redispatchBefore"/>. Jobs locked by another dispatcher are skipped.
    /// Must be called inside a transaction.
    /// </summary>
    Task<IReadOnlyList<Job>> LockDispatchableAsync(
        DateTimeOffset now, DateTimeOffset redispatchBefore, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetStaleIdsAsync(
        DateTimeOffset startedBefore, int limit, CancellationToken cancellationToken);
}
