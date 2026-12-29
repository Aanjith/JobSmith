namespace JobSmith.Domain;

/// <summary>A unit of background work. All status changes go through this class.</summary>
public sealed class Job
{
    public const int MaxTypeLength = 100;
    public const int MaxErrorLength = 2000;

    private Job(Guid id, string type, string payload, int maxAttempts, DateTimeOffset createdAt)
    {
        Id = id;
        Type = type;
        Payload = payload;
        MaxAttempts = maxAttempts;
        CreatedAt = createdAt;
        AvailableAt = createdAt;
    }

    public Guid Id { get; private set; }
    public string Type { get; private set; }
    public string Payload { get; private set; }
    public JobStatus Status { get; private set; } = JobStatus.Pending;
    public int Attempts { get; private set; }
    public int MaxAttempts { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The earliest time the dispatcher may publish the job. Moved forward by retry backoff.</summary>
    public DateTimeOffset AvailableAt { get; private set; }

    public DateTimeOffset? DispatchedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }

    /// <summary>When the job reached <see cref="JobStatus.Completed"/> or <see cref="JobStatus.Failed"/>.</summary>
    public DateTimeOffset? FinishedAt { get; private set; }

    public static Job Create(string type, string payload, int maxAttempts, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(type.Length, MaxTypeLength);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);

        return new Job(Guid.CreateVersion7(now), type, payload, maxAttempts, now);
    }

    public void MarkDispatched(DateTimeOffset now)
    {
        EnsureStatus(JobStatus.Pending);
        DispatchedAt = now;
    }

    /// <summary>Returns false when the job is already running or finished, e.g. for a duplicate message.</summary>
    public bool TryStart(DateTimeOffset now)
    {
        if (Status != JobStatus.Pending)
        {
            return false;
        }

        Status = JobStatus.Processing;
        StartedAt = now;
        Attempts++;
        return true;
    }

    public void Complete(DateTimeOffset now)
    {
        EnsureStatus(JobStatus.Processing);
        Status = JobStatus.Completed;
        LastError = null;
        FinishedAt = now;
    }

    /// <summary>Schedules another attempt, or fails the job when no attempts are left.</summary>
    public void RecordFailure(string error, TimeSpan retryDelay, DateTimeOffset now)
    {
        if (Attempts >= MaxAttempts)
        {
            FailPermanently(error, now);
            return;
        }

        EnsureStatus(JobStatus.Processing);
        LastError = Truncate(error);
        ReturnToPending(now + retryDelay);
    }

    public void FailPermanently(string error, DateTimeOffset now)
    {
        EnsureStatus(JobStatus.Processing);
        Status = JobStatus.Failed;
        LastError = Truncate(error);
        FinishedAt = now;
    }

    /// <summary>Gives back a job interrupted by a worker shutdown, without using up an attempt.</summary>
    public void Release(DateTimeOffset now)
    {
        EnsureStatus(JobStatus.Processing);
        Attempts--;
        ReturnToPending(now);
    }

    private void ReturnToPending(DateTimeOffset availableAt)
    {
        Status = JobStatus.Pending;
        AvailableAt = availableAt;
        DispatchedAt = null;
        StartedAt = null;
    }

    private void EnsureStatus(JobStatus expected)
    {
        if (Status != expected)
        {
            throw new InvalidOperationException($"Job {Id} is {Status}; expected {expected}.");
        }
    }

    private static string Truncate(string error) =>
        error.Length <= MaxErrorLength ? error : error[..MaxErrorLength];
}
