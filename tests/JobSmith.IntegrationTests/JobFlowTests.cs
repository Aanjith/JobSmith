using JobSmith.Application;
using JobSmith.Application.Abstractions;
using JobSmith.Domain;
using JobSmith.Infrastructure.Messaging;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;

namespace JobSmith.IntegrationTests;

public class JobFlowTests(JobSmithFixture fixture) : IClassFixture<JobSmithFixture>
{
    private Task<Job> SubmitAsync() => fixture.InScopeAsync<JobService, Job>(service =>
        service.SubmitAsync("count", """{ "n": 1 }""", CancellationToken.None));

    private Task<int> DispatchAsync() => fixture.InScopeAsync<JobDispatcher, int>(dispatcher =>
        dispatcher.DispatchAsync(CancellationToken.None));

    private async Task<Job> GetAsync(Guid id) =>
        (await fixture.InScopeAsync<JobService, Job?>(service => service.FindAsync(id, CancellationToken.None)))!;

    /// <summary>Runs a consumer until every job is completed.</summary>
    private async Task ConsumeUntilCompletedAsync(params Guid[] ids)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var consuming = fixture.Services.GetRequiredService<IJobConsumer>().ConsumeAsync(fixture.ProcessAsync, stop.Token);

        foreach (var id in ids)
        {
            while ((await GetAsync(id)).Status != JobStatus.Completed)
            {
                Assert.False(consuming.IsCompleted, "The consumer stopped before all jobs were completed.");
                await Task.Delay(50);
            }
        }

        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => consuming);
    }

    [Fact]
    public async Task Submitted_jobs_travel_through_the_queue_and_complete()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 10; i++)
        {
            ids.Add((await SubmitAsync()).Id);
        }

        Assert.Equal(10, await DispatchAsync());
        await ConsumeUntilCompletedAsync([.. ids]);

        Assert.All(ids, id => Assert.Equal(1, fixture.Handler.Runs[id]));
    }

    [Fact]
    public async Task Message_delivered_twice_runs_the_job_once()
    {
        var job = await SubmitAsync();
        await DispatchAsync();
        await fixture.Services.GetRequiredService<IJobPublisher>().PublishAsync(job.Id, CancellationToken.None);

        await ConsumeUntilCompletedAsync(job.Id);

        Assert.Equal(1, fixture.Handler.Runs[job.Id]);
    }

    [Fact]
    public async Task Concurrent_workers_run_a_job_once()
    {
        var job = await SubmitAsync();

        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => fixture.ProcessAsync(job.Id, CancellationToken.None)));

        Assert.Equal(1, fixture.Handler.Runs[job.Id]);
        Assert.Equal(JobStatus.Completed, (await GetAsync(job.Id)).Status);
    }

    [Fact]
    public async Task Concurrent_dispatchers_do_not_publish_the_same_job_twice()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 20; i++)
        {
            ids.Add((await SubmitAsync()).Id);
        }

        var counts = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => DispatchAsync()));

        Assert.Equal(20, counts.Sum());
        await ConsumeUntilCompletedAsync([.. ids]);
    }

    [Fact]
    public async Task Malformed_message_goes_to_the_dead_letter_queue()
    {
        var options = fixture.Services.GetRequiredService<RabbitMqOptions>();
        await using var channel = await fixture.Services.GetRequiredService<RabbitMqConnection>()
            .OpenChannelAsync(new CreateChannelOptions(true, true), CancellationToken.None);
        await channel.BasicPublishAsync(string.Empty, options.QueueName, body: "not a job id"u8.ToArray());

        var job = await SubmitAsync();
        await DispatchAsync();
        await ConsumeUntilCompletedAsync(job.Id);

        Assert.Equal(1u, await channel.MessageCountAsync(options.DeadLetterQueueName));
    }
}
