using JobSmith.Application.Handlers;
using Microsoft.Extensions.Logging;

namespace JobSmith.Infrastructure.Jobs;

/// <summary>Demo implementation: logs the email instead of sending it.</summary>
public sealed class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(SendEmailPayload email, Guid idempotencyKey, CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        logger.LogInformation("Pretended to send an email (key {IdempotencyKey})", idempotencyKey);
    }
}
