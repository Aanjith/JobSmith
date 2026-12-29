using System.Reflection;
using JobSmith.Application;
using JobSmith.Domain;
using JobSmith.Infrastructure;

namespace JobSmith.UnitTests;

public class ArchitectureTests
{
    [Fact]
    public void Domain_depends_only_on_the_framework() =>
        Assert.All(References(typeof(Job).Assembly), name => Assert.StartsWith("System.", name));

    [Fact]
    public void Application_knows_nothing_about_infrastructure_or_hosts()
    {
        var references = References(typeof(JobService).Assembly);

        Assert.Equal(["JobSmith.Domain"], references.Where(name => name.StartsWith("JobSmith.")));
        Assert.DoesNotContain(references, name =>
            name.StartsWith("Microsoft.EntityFrameworkCore") || name.StartsWith("Npgsql") ||
            name.StartsWith("RabbitMQ") || name.StartsWith("Microsoft.AspNetCore"));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_hosts() =>
        Assert.DoesNotContain(References(typeof(InfrastructureServices).Assembly),
            name => name is "JobSmith.Api" or "JobSmith.Worker");

    private static string[] References(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(reference => reference.Name!)];
}
