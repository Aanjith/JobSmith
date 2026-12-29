using JobSmith.Application.Abstractions;
using JobSmith.Application.Handlers;
using JobSmith.Infrastructure.Jobs;
using JobSmith.Infrastructure.Messaging;
using JobSmith.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace JobSmith.Infrastructure;

public static class InfrastructureServices
{
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'Postgres' is missing.");

        services.AddDbContext<JobSmithDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<JobSmithDbContext>());
        services.AddScoped<IJobRepository, JobRepository>();
        return services;
    }

    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(RabbitMqOptions.SectionName).Get<RabbitMqOptions>() ?? new RabbitMqOptions();
        if (options.Concurrency < 1)
        {
            throw new InvalidOperationException("RabbitMq:Concurrency must be at least 1.");
        }

        services.AddSingleton(options);
        services.AddSingleton<RabbitMqConnection>();
        services.AddSingleton<IJobPublisher, RabbitMqJobPublisher>();
        services.AddSingleton<IJobConsumer, RabbitMqJobConsumer>();
        return services;
    }

    /// <summary>Adapters used by the sample job handlers.</summary>
    public static IServiceCollection AddJobAdapters(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IEmailSender, LoggingEmailSender>();
        services.AddSingleton<IReportStore>(new FileReportStore(configuration["Reports:Directory"] ?? "reports"));
        return services;
    }

    public static async Task MigrateDatabaseAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<JobSmithDbContext>().Database.MigrateAsync();
    }
}
