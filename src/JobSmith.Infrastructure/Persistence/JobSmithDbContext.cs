using JobSmith.Application.Abstractions;
using JobSmith.Domain;
using Microsoft.EntityFrameworkCore;

namespace JobSmith.Infrastructure.Persistence;

public sealed class JobSmithDbContext(DbContextOptions<JobSmithDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<Job> Jobs => Set<Job>();

    public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            ChangeTracker.Clear();
            return false;
        }
    }

    public async Task ExecuteInTransactionAsync(Func<Task> action, CancellationToken cancellationToken)
    {
        await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
        await action();
        await transaction.CommitAsync(cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(JobSmithDbContext).Assembly);
}
