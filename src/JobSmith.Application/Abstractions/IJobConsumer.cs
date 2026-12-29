namespace JobSmith.Application.Abstractions;

public interface IJobConsumer
{
    /// <summary>Consumes until cancelled. Throws if the connection to the queue is lost.</summary>
    Task ConsumeAsync(Func<Guid, CancellationToken, Task> onJob, CancellationToken cancellationToken);
}
