namespace JobSmith.Application.Abstractions;

public interface IJobPublisher
{
    /// <summary>Returns only once the queue has accepted the message; throws otherwise.</summary>
    Task PublishAsync(Guid jobId, CancellationToken cancellationToken);
}
