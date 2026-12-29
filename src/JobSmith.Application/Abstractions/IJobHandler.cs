using System.Text.Json;

namespace JobSmith.Application.Abstractions;

public sealed record JobContext(Guid JobId, string Payload, int Attempt);

/// <summary>
/// Executes one type of job. Delivery is at-least-once, so handlers should be idempotent;
/// <see cref="JobContext.JobId"/> is stable across attempts and works as an idempotency key.
/// </summary>
public interface IJobHandler
{
    string JobType { get; }

    Task HandleAsync(JobContext context, CancellationToken cancellationToken);
}

/// <summary>Thrown by handlers when retrying cannot help.</summary>
public sealed class PermanentJobException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Base class for handlers with a typed JSON payload.</summary>
public abstract class JobHandler<TPayload> : IJobHandler where TPayload : class
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public abstract string JobType { get; }

    public Task HandleAsync(JobContext context, CancellationToken cancellationToken)
    {
        TPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<TPayload>(context.Payload, SerializerOptions);
        }
        catch (JsonException exception)
        {
            throw new PermanentJobException($"Invalid payload for '{JobType}': {exception.Message}", exception);
        }

        return payload is null
            ? throw new PermanentJobException($"Payload for '{JobType}' is null.")
            : HandleAsync(payload, context, cancellationToken);
    }

    protected abstract Task HandleAsync(TPayload payload, JobContext context, CancellationToken cancellationToken);
}
