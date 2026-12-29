using JobSmith.Application.Handlers;

namespace JobSmith.Infrastructure.Jobs;

public sealed class FileReportStore(string directory) : IReportStore
{
    public async Task SaveAsync(Guid reportId, string content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, $"{reportId}.md"), content, cancellationToken);
    }
}
