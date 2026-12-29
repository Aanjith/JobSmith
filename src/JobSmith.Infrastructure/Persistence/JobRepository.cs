using JobSmith.Application.Abstractions;
using JobSmith.Domain;
using Microsoft.EntityFrameworkCore;

namespace JobSmith.Infrastructure.Persistence;

public sealed class JobRepository(JobSmithDbContext context) : IJobRepository
{
    public void Add(Job job) => context.Jobs.Add(job);

    public Task<Job?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.Jobs.SingleOrDefaultAsync(job => job.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Job>> LockDispatchableAsync(
        DateTimeOffset now, DateTimeOffset redispatchBefore, int limit, CancellationToken cancellationToken) =>
        await context.Jobs.FromSql($"""
            SELECT *, xmin FROM jobs
            WHERE status = 'Pending'
              AND available_at <= {now}
              AND (dispatched_at IS NULL OR dispatched_at < {redispatchBefore})
            ORDER BY available_at
            LIMIT {limit}
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetStaleIdsAsync(
        DateTimeOffset startedBefore, int limit, CancellationToken cancellationToken) =>
        await context.Jobs
            .Where(job => job.Status == JobStatus.Processing && job.StartedAt < startedBefore)
            .OrderBy(job => job.StartedAt)
            .Select(job => job.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
}
