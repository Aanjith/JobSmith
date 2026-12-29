using JobSmith.Application;
using JobSmith.Application.Abstractions;
using JobSmith.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobSmith.UnitTests;

public class JobProcessorTests
{
    private readonly FakeStore _store = new();
    private readonly FakeClock _clock = new();
    private readonly JobOptions _options = new() { RetryBaseDelay = TimeSpan.FromSeconds(5) };

    private Job AddJob(string type = "test")
    {
        var job = Job.Create(type, "{}", 3, _clock.Now);
        _store.Add(job);
        return job;
    }

    private Task ProcessAsync(Job job, FakeHandler handler, CancellationToken cancellationToken = default) =>
        new JobProcessor(_store, _store, new JobHandlerRegistry([handler]), _options, _clock,
            NullLogger<JobProcessor>.Instance).ProcessAsync(job.Id, cancellationToken);

    [Fact]
    public async Task Successful_job_is_completed()
    {
        var job = AddJob();

        await ProcessAsync(job, new FakeHandler((_, _) => Task.CompletedTask));

        Assert.Equal(JobStatus.Completed, job.Status);
    }

    [Fact]
    public async Task Duplicate_message_does_not_run_the_job_again()
    {
        var job = AddJob();
        var handler = new FakeHandler((_, _) => Task.CompletedTask);

        await ProcessAsync(job, handler);
        await ProcessAsync(job, handler);

        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Job_is_not_run_when_another_worker_wins_the_claim()
    {
        var job = AddJob();
        var handler = new FakeHandler((_, _) => Task.CompletedTask);
        _store.OnSave = () => false; // The job stays Processing, as if the other worker had claimed it.

        await ProcessAsync(job, handler);

        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task Claim_is_retried_when_only_the_dispatch_time_changed()
    {
        var job = AddJob();
        var handler = new FakeHandler((_, _) => Task.CompletedTask);
        var saves = 0;
        _store.OnSave = () =>
        {
            if (++saves > 1)
            {
                return true;
            }

            job.Release(_clock.Now); // Undo the rejected claim, as re-reading the row would.
            return false;
        };

        await ProcessAsync(job, handler);

        Assert.Equal(1, handler.Calls);
        Assert.Equal(JobStatus.Completed, job.Status);
    }

    [Fact]
    public async Task Failed_job_is_retried_with_growing_delay_and_then_fails()
    {
        var job = AddJob();
        var handler = new FakeHandler((_, _) => throw new IOException("boom"));

        await ProcessAsync(job, handler);
        Assert.Equal(_clock.Now.AddSeconds(5), job.AvailableAt);

        await ProcessAsync(job, handler);
        Assert.Equal(_clock.Now.AddSeconds(10), job.AvailableAt);

        await ProcessAsync(job, handler);
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal("boom", job.LastError);
    }

    [Fact]
    public async Task Permanent_failure_is_not_retried()
    {
        var job = AddJob();

        await ProcessAsync(job, new FakeHandler((_, _) => throw new PermanentJobException("bad payload")));

        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(1, job.Attempts);
    }

    [Fact]
    public async Task Job_without_a_handler_fails_permanently()
    {
        var job = AddJob("unknown");

        await ProcessAsync(job, new FakeHandler((_, _) => Task.CompletedTask));

        Assert.Equal(JobStatus.Failed, job.Status);
    }

    [Fact]
    public async Task Job_that_runs_too_long_is_cancelled_and_retried()
    {
        var job = AddJob();
        _options.Timeout = TimeSpan.FromMilliseconds(50);

        await ProcessAsync(job, new FakeHandler((_, token) => Task.Delay(Timeout.Infinite, token)));

        Assert.Equal(JobStatus.Pending, job.Status);
        Assert.StartsWith("Timed out", job.LastError);
    }

    [Fact]
    public async Task Shutdown_releases_the_job_without_using_an_attempt()
    {
        var job = AddJob();
        using var shutdown = new CancellationTokenSource();

        await ProcessAsync(job, new FakeHandler((_, token) =>
        {
            shutdown.Cancel();
            return Task.Delay(Timeout.Infinite, token);
        }), shutdown.Token);

        Assert.Equal(JobStatus.Pending, job.Status);
        Assert.Equal(0, job.Attempts);
    }
}
