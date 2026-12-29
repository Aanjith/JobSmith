using JobSmith.Application.Abstractions;
using JobSmith.Application.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace JobSmith.Application;

public static class ApplicationServices
{
    /// <summary>Services for submitting and reading jobs. Needs persistence and the job adapters.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services, JobOptions options)
    {
        options.Validate();

        services.AddSingleton(options);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<JobHandlerRegistry>();
        services.AddScoped<JobService>();

        // Register new job types here.
        services.AddScoped<IJobHandler, SendEmailHandler>();
        services.AddScoped<IJobHandler, GenerateReportHandler>();

        return services;
    }

    /// <summary>Services for dispatching and running jobs. Also needs messaging.</summary>
    public static IServiceCollection AddJobProcessing(this IServiceCollection services)
    {
        services.AddScoped<JobDispatcher>();
        services.AddScoped<JobProcessor>();
        services.AddScoped<StaleJobRecovery>();
        return services;
    }
}
