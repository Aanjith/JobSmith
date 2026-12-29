using System.Text.Json;
using JobSmith.Application;
using JobSmith.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace JobSmith.Api;

public sealed record SubmitJobRequest(string? Type, JsonElement Payload);

public sealed record JobResponse(
    Guid Id, string Type, JobStatus Status, int Attempts, int MaxAttempts, string? LastError,
    DateTimeOffset CreatedAt, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt)
{
    public static JobResponse From(Job job) => new(
        job.Id, job.Type, job.Status, job.Attempts, job.MaxAttempts, job.LastError,
        job.CreatedAt, job.StartedAt, job.FinishedAt);
}

public static class JobEndpoints
{
    public static void MapJobEndpoints(this IEndpointRouteBuilder app)
    {
        var jobs = app.MapGroup("/jobs");
        jobs.MapPost("/", SubmitAsync);
        jobs.MapGet("/{id:guid}", GetAsync).WithName("GetJob");
    }

    private static async Task<Results<AcceptedAtRoute<JobResponse>, ValidationProblem>> SubmitAsync(
        SubmitJobRequest request, JobService service, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Type))
        {
            return Invalid("type", "A job type is required.");
        }

        if (request.Payload.ValueKind != JsonValueKind.Object)
        {
            return Invalid("payload", "The payload must be a JSON object.");
        }

        try
        {
            var job = await service.SubmitAsync(request.Type, request.Payload.GetRawText(), cancellationToken);
            return TypedResults.AcceptedAtRoute(JobResponse.From(job), "GetJob", new { id = job.Id });
        }
        catch (UnknownJobTypeException exception)
        {
            return Invalid("type", exception.Message);
        }
    }

    private static async Task<Results<Ok<JobResponse>, NotFound>> GetAsync(
        Guid id, JobService service, CancellationToken cancellationToken) =>
        await service.FindAsync(id, cancellationToken) is { } job
            ? TypedResults.Ok(JobResponse.From(job))
            : TypedResults.NotFound();

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
