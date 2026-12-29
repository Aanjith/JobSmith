using JobSmith.Application.Abstractions;

namespace JobSmith.Application.Handlers;

public sealed record SendEmailPayload(string To, string Subject, string Body);

public interface IEmailSender
{
    /// <param name="idempotencyKey">Lets the provider drop repeated sends of the same email.</param>
    Task SendAsync(SendEmailPayload email, Guid idempotencyKey, CancellationToken cancellationToken);
}

public sealed class SendEmailHandler(IEmailSender sender) : JobHandler<SendEmailPayload>
{
    public override string JobType => "send-email";

    protected override Task HandleAsync(SendEmailPayload payload, JobContext context, CancellationToken cancellationToken) =>
        sender.SendAsync(payload, context.JobId, cancellationToken);
}
