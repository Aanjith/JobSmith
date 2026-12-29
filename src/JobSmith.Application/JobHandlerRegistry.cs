using JobSmith.Application.Abstractions;

namespace JobSmith.Application;

public sealed class JobHandlerRegistry(IEnumerable<IJobHandler> handlers)
{
    private readonly Dictionary<string, IJobHandler> _handlers =
        handlers.ToDictionary(handler => handler.JobType, StringComparer.Ordinal);

    public IReadOnlyCollection<string> JobTypes => _handlers.Keys;

    public IJobHandler? Find(string jobType) => _handlers.GetValueOrDefault(jobType);
}
