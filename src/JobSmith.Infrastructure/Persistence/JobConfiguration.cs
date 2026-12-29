using JobSmith.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace JobSmith.Infrastructure.Persistence;

public sealed class JobConfiguration : IEntityTypeConfiguration<Job>
{
    public void Configure(EntityTypeBuilder<Job> builder)
    {
        builder.ToTable("jobs");
        builder.HasKey(job => job.Id);

        builder.Property(job => job.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(job => job.Type).HasColumnName("type").HasMaxLength(Job.MaxTypeLength);
        builder.Property(job => job.Payload).HasColumnName("payload").HasColumnType("jsonb");
        builder.Property(job => job.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
        builder.Property(job => job.Attempts).HasColumnName("attempts");
        builder.Property(job => job.MaxAttempts).HasColumnName("max_attempts");
        builder.Property(job => job.LastError).HasColumnName("last_error").HasMaxLength(Job.MaxErrorLength);
        builder.Property(job => job.CreatedAt).HasColumnName("created_at");
        builder.Property(job => job.AvailableAt).HasColumnName("available_at");
        builder.Property(job => job.DispatchedAt).HasColumnName("dispatched_at");
        builder.Property(job => job.StartedAt).HasColumnName("started_at");
        builder.Property(job => job.FinishedAt).HasColumnName("finished_at");

        // PostgreSQL's built-in row version. Makes every save conditional on the row being unchanged.
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(job => job.AvailableAt)
            .HasDatabaseName("ix_jobs_pending").HasFilter("status = 'Pending'");
        builder.HasIndex(job => job.StartedAt)
            .HasDatabaseName("ix_jobs_processing").HasFilter("status = 'Processing'");
    }
}
