namespace JobSmith.Application;

public sealed class JobOptions
{
    public const string SectionName = "Jobs";

    public int MaxAttempts { get; set; } = 3;

    /// <summary>Delay before the first retry. Doubles on every further attempt.</summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How long a handler may run before it is cancelled.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Extra time after <see cref="Timeout"/> before a running job is considered abandoned.</summary>
    public TimeSpan StaleGracePeriod { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan DispatchInterval { get; set; } = TimeSpan.FromSeconds(1);

    public int DispatchBatchSize { get; set; } = 50;

    /// <summary>Publish a job again if it was dispatched this long ago but never started.</summary>
    public TimeSpan RedispatchAfter { get; set; } = TimeSpan.FromMinutes(10);

    public TimeSpan GetRetryDelay(int attempt) => RetryBaseDelay * Math.Pow(2, Math.Clamp(attempt - 1, 0, 10));

    public void Validate()
    {
        if (MaxAttempts < 1 || DispatchBatchSize < 1 || RetryBaseDelay < TimeSpan.Zero ||
            Timeout <= TimeSpan.Zero || StaleGracePeriod < TimeSpan.Zero ||
            DispatchInterval <= TimeSpan.Zero || RedispatchAfter <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"The '{SectionName}' configuration section contains invalid values.");
        }
    }
}
