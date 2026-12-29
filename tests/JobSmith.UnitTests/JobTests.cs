using JobSmith.Domain;

namespace JobSmith.UnitTests;

public class JobTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static Job NewJob(int maxAttempts = 3) => Job.Create("test", "{}", maxAttempts, Now);

    [Fact]
    public void New_job_is_pending_and_available_immediately()
    {
        var job = NewJob();

        Assert.Equal(JobStatus.Pending, job.Status);
        Assert.Equal(Now, job.AvailableAt);
        Assert.Equal(0, job.Attempts);
    }

    [Fact]
    public void Job_can_only_be_started_once()
    {
        var job = NewJob();

        Assert.True(job.TryStart(Now));
        Assert.False(job.TryStart(Now));
        Assert.Equal(1, job.Attempts);
    }

    [Fact]
    public void Finished_job_cannot_be_started_again()
    {
        var job = NewJob();
        job.TryStart(Now);
        job.Complete(Now);

        Assert.False(job.TryStart(Now));
        Assert.Equal(JobStatus.Completed, job.Status);
    }

    [Fact]
    public void Failure_schedules_a_retry_that_must_be_dispatched_again()
    {
        var job = NewJob();
        job.MarkDispatched(Now);
        job.TryStart(Now);

        job.RecordFailure("boom", TimeSpan.FromSeconds(5), Now);

        Assert.Equal(JobStatus.Pending, job.Status);
        Assert.Equal(Now.AddSeconds(5), job.AvailableAt);
        Assert.Null(job.DispatchedAt);
        Assert.Equal("boom", job.LastError);
    }

    [Fact]
    public void Failure_on_the_last_attempt_is_final()
    {
        var job = NewJob(maxAttempts: 1);
        job.TryStart(Now);

        job.RecordFailure(new string('x', Job.MaxErrorLength + 1), TimeSpan.Zero, Now);

        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(Now, job.FinishedAt);
        Assert.Equal(Job.MaxErrorLength, job.LastError!.Length);
    }

    [Fact]
    public void Release_does_not_use_up_an_attempt()
    {
        var job = NewJob();
        job.TryStart(Now);

        job.Release(Now);

        Assert.Equal(JobStatus.Pending, job.Status);
        Assert.Equal(0, job.Attempts);
    }

    [Fact]
    public void Pending_job_cannot_be_completed() =>
        Assert.Throws<InvalidOperationException>(() => NewJob().Complete(Now));
}
