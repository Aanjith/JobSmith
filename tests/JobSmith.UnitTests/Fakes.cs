using JobSmith.Application;
using JobSmith.Application.Abstractions;
using JobSmith.Domain;

namespace JobSmith.UnitTests;

internal sealed class FakeClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class FakeStore : IJobRepository, IUnitOfWork
{
    public List<Job> Jobs { get; } = [];

    /// <summary>Runs before each save; return false to simulate a concurrent change.</summary>
    public Func<bool> OnSave { get; set; } = () => true;

    public void Add(Job job) => Jobs.Add(job);

    public Task<Job?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Jobs.SingleOrDefault(job => job.Id == id));

    public Task<IReadOnlyList<Job>> LockDispatchableAsync(
        DateTimeOffset now, DateTimeOffset redispatchBefore, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Job>>([.. Jobs.Where(job =>
            job.Status == JobStatus.Pending && job.AvailableAt <= now &&
            (job.DispatchedAt is null || job.DispatchedAt < redispatchBefore)).Take(limit)]);

    public Task<IReadOnlyList<Guid>> GetStaleIdsAsync(
        DateTimeOffset startedBefore, int limit, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([.. Jobs.Where(job =>
            job.Status == JobStatus.Processing && job.StartedAt < startedBefore).Take(limit).Select(job => job.Id)]);

    public Task<bool> TrySaveAsync(CancellationToken cancellationToken) => Task.FromResult(OnSave());

    public Task ExecuteInTransactionAsync(Func<Task> action, CancellationToken cancellationToken) => action();
}

internal sealed class FakePublisher : IJobPublisher
{
    public List<Guid> Published { get; } = [];
    public int FailAfter { get; set; } = int.MaxValue;

    public Task PublishAsync(Guid jobId, CancellationToken cancellationToken)
    {
        if (Published.Count >= FailAfter)
        {
            throw new IOException("queue is down");
        }

        Published.Add(jobId);
        return Task.CompletedTask;
    }
}

internal sealed class FakeHandler(Func<JobContext, CancellationToken, Task> run) : IJobHandler
{
    public int Calls { get; private set; }

    public string JobType => "test";

    public Task HandleAsync(JobContext context, CancellationToken cancellationToken)
    {
        Calls++;
        return run(context, cancellationToken);
    }
}
