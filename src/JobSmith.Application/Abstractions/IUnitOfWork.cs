namespace JobSmith.Application.Abstractions;

public interface IUnitOfWork
{
    /// <summary>
    /// Saves changes, or returns false when another process changed the same row first.
    /// After false, loaded entities are stale and must be fetched again.
    /// </summary>
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);

    Task ExecuteInTransactionAsync(Func<Task> action, CancellationToken cancellationToken);
}
