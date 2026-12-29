using System.Collections.Concurrent;
using JobSmith.Application;
using JobSmith.Application.Abstractions;
using JobSmith.Infrastructure;
using JobSmith.Infrastructure.Messaging;
using JobSmith.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;

namespace JobSmith.IntegrationTests;

/// <summary>Counts runs per job so tests can detect duplicate execution.</summary>
public sealed class CountingHandler : IJobHandler
{
    public ConcurrentDictionary<Guid, int> Runs { get; } = new();

    public string JobType => "count";

    public async Task HandleAsync(JobContext context, CancellationToken cancellationToken)
    {
        Runs.AddOrUpdate(context.JobId, 1, (_, count) => count + 1);
        await Task.Delay(50, cancellationToken);
    }
}

/// <summary>Uses a real PostgreSQL and RabbitMQ, with a throwaway database and queue per run.</summary>
public sealed class JobSmithFixture : IAsyncLifetime
{
    private readonly string _suffix = Guid.NewGuid().ToString("N")[..8];

    public string ConnectionString { get; private set; } = null!;
    public ServiceProvider Services { get; private set; } = null!;
    public CountingHandler Handler { get; } = new();

    public async Task InitializeAsync()
    {
        var postgres = Environment.GetEnvironmentVariable("JOBSMITH_TEST_POSTGRES")
            ?? "Host=localhost;Port=5432;Username=jobsmith;Password=jobsmith";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = $"{postgres};Database=jobsmith_test_{_suffix}",
            ["RabbitMq:Uri"] = Environment.GetEnvironmentVariable("JOBSMITH_TEST_RABBITMQ")
                ?? "amqp://guest:guest@localhost:5672/",
            ["RabbitMq:QueueName"] = $"jobsmith.test.{_suffix}"
        }).Build();

        ConnectionString = configuration.GetConnectionString("Postgres")!;
        Services = new ServiceCollection()
            .AddLogging()
            .AddApplication(new JobOptions())
            .AddJobProcessing()
            .AddPersistence(configuration)
            .AddMessaging(configuration)
            .AddJobAdapters(configuration)
            .AddSingleton<IJobHandler>(Handler)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

        await Services.MigrateDatabaseAsync();
    }

    public async Task DisposeAsync()
    {
        var options = Services.GetRequiredService<RabbitMqOptions>();
        await using (var channel = await Services.GetRequiredService<RabbitMqConnection>()
            .OpenChannelAsync(new CreateChannelOptions(false, false), CancellationToken.None))
        {
            await channel.QueueDeleteAsync(options.QueueName);
            await channel.QueueDeleteAsync(options.DeadLetterQueueName);
        }

        await InScopeAsync<JobSmithDbContext, bool>(context => context.Database.EnsureDeletedAsync());
        await Services.DisposeAsync();
    }

    public async Task<TResult> InScopeAsync<TService, TResult>(Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public Task ProcessAsync(Guid id, CancellationToken cancellationToken) =>
        InScopeAsync<JobProcessor, bool>(async processor =>
        {
            await processor.ProcessAsync(id, cancellationToken);
            return true;
        });
}
