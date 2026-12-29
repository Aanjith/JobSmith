using JobSmith.Application;
using JobSmith.Infrastructure;
using JobSmith.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services
    .AddApplication(builder.Configuration.GetSection(JobOptions.SectionName).Get<JobOptions>() ?? new JobOptions())
    .AddJobProcessing()
    .AddPersistence(builder.Configuration)
    .AddMessaging(builder.Configuration)
    .AddJobAdapters(builder.Configuration);

builder.Services.AddHostedService<DispatcherService>();
builder.Services.AddHostedService<ConsumerService>();

await builder.Build().RunAsync();
