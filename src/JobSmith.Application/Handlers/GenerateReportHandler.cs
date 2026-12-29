using System.Text;
using JobSmith.Application.Abstractions;

namespace JobSmith.Application.Handlers;

public sealed record GenerateReportPayload(string Title, IReadOnlyList<string> Lines);

public interface IReportStore
{
    /// <summary>Saves a report, replacing any earlier version with the same id.</summary>
    Task SaveAsync(Guid reportId, string content, CancellationToken cancellationToken);
}

public sealed class GenerateReportHandler(IReportStore store) : JobHandler<GenerateReportPayload>
{
    public override string JobType => "generate-report";

    protected override Task HandleAsync(
        GenerateReportPayload payload, JobContext context, CancellationToken cancellationToken)
    {
        var report = new StringBuilder().AppendLine($"# {payload.Title}").AppendLine();
        foreach (var line in payload.Lines)
        {
            report.AppendLine($"- {line}");
        }

        return store.SaveAsync(context.JobId, report.ToString(), cancellationToken);
    }
}
