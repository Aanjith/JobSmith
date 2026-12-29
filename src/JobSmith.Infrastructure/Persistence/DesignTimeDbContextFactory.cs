using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace JobSmith.Infrastructure.Persistence;

/// <summary>Used only by the <c>dotnet ef</c> command line tool.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<JobSmithDbContext>
{
    public JobSmithDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<JobSmithDbContext>()
            .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__Postgres") ?? "Host=localhost;Database=jobsmith")
            .Options);
}
