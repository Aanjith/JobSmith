using JobSmith.Application;
using JobSmith.Application.Handlers;
using JobSmith.Application.Abstractions;
using JobSmith.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobSmith.UnitTests;

public class DispatchTests
{
    private readonly FakeStore _store = new();
    private readonly FakeClock _clock = new();
    private readonly FakePublisher _publisher = new();
    private readonly JobOptions _options = new();

    private Job AddJob(int maxAttempts = 3)
    {
        var job = Job.Create("test", "{}", maxAttempts, _clock.Now);
        _store.Add(job);
        return job;
    }

    private Task<int> DispatchAsync() =>
        new JobDispatcher(_store, _store, _publisher, _options, _clock, NullLogger<JobDispatcher>.Instance)
            .DispatchAsync(CancellationToken.None);

    private Task RecoverAsync() =>
        new StaleJobRecovery(_store, _store, _options, _clock, NullLogger<StaleJobRecovery>.Instance)
            .RecoverAsync(CancellationToken.None);

    [Fact]
    public async Task Pending_job_is_published_once()
    {
        var job = AddJob();

        Assert.Equal(1, await DispatchAsync());
        Assert.Equal(0, await DispatchAsync());
        Assert.Equal([job.Id], _publisher.Published);
    }

    [Fact]
    public async Task Jobs_not_accepted_by_the_queue_stay_undispatched()
    {
        var first = AddJob();
        var second = AddJob();
        _publisher.FailAfter = 1;

        Assert.Equal(1, await DispatchAsync());
        Assert.NotNull(first.DispatchedAt);
        Assert.Null(second.DispatchedAt);

        _publisher.FailAfter = int.MaxValue;
        Assert.Equal(1, await DispatchAsync());
        Assert.NotNull(second.DispatchedAt);
    }

    [Fact]
    public async Task Job_whose_message_was_lost_is_published_again()
    {
        AddJob();
        await DispatchAsync();

        _clock.Now += _options.RedispatchAfter + TimeSpan.FromSeconds(1);

        Assert.Equal(1, await DispatchAsync());
    }

    [Theory]
    [InlineData(3, JobStatus.Pending)]
    [InlineData(1, JobStatus.Failed)]
    public async Task Abandoned_job_is_recovered_only_after_the_timeout(int maxAttempts, JobStatus expected)
    {
        var job = AddJob(maxAttempts);
        job.TryStart(_clock.Now);

        _clock.Now += _options.Timeout;
        await RecoverAsync();
        Assert.Equal(JobStatus.Processing, job.Status);

        _clock.Now += _options.StaleGracePeriod + TimeSpan.FromSeconds(1);
        await RecoverAsync();
        Assert.Equal(expected, job.Status);
    }

    [Fact]
    public async Task Unknown_job_type_is_rejected_on_submit()
    {
        var service = new JobService(_store, _store, new JobHandlerRegistry([]), _options, _clock);

        await Assert.ThrowsAsync<UnknownJobTypeException>(() =>
            service.SubmitAsync("nope", "{}", CancellationToken.None));
        Assert.Empty(_store.Jobs);
    }

    [Theory]
    [InlineData("""{ "title": "Missing lines" }""")]
    [InlineData("""{ "title": null, "lines": [] }""")]
    [InlineData("""{ "title": 5, "lines": [] }""")]
    public async Task Invalid_payload_is_a_permanent_failure(string payload)
    {
        var handler = new GenerateReportHandler(new UnusedReportStore());

        await Assert.ThrowsAsync<PermanentJobException>(() =>
            handler.HandleAsync(new JobContext(Guid.NewGuid(), payload, 1), CancellationToken.None));
    }

    private sealed class UnusedReportStore : IReportStore
    {
        public Task SaveAsync(Guid reportId, string content, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Should not be called.");
    }
}
