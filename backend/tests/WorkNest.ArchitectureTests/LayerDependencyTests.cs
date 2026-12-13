using System.Reflection;
using WorkNest.Application.Abstractions;

namespace WorkNest.ArchitectureTests;

/// <summary>Enforces the dependency rule: Domain ← Application ← Infrastructure ← Api.</summary>
public class LayerDependencyTests
{
    private static readonly Assembly Domain = typeof(WorkNest.Domain.AssemblyMarker).Assembly;
    private static readonly Assembly Application = typeof(IApplicationMarker).Assembly;
    private static readonly Assembly Infrastructure = typeof(WorkNest.Infrastructure.DependencyInjection).Assembly;

    private static IEnumerable<string> References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty);

    [Fact]
    public void Domain_depends_on_no_other_layer() =>
        Assert.DoesNotContain(References(Domain), n => n.StartsWith("WorkNest.", StringComparison.Ordinal));

    [Fact]
    public void Domain_has_no_framework_dependencies() =>
        Assert.DoesNotContain(References(Domain), n =>
            n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
            n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) ||
            n.StartsWith("Npgsql", StringComparison.Ordinal));

    [Fact]
    public void Application_depends_only_on_Domain()
    {
        var workNestRefs = References(Application).Where(n => n.StartsWith("WorkNest.", StringComparison.Ordinal));
        Assert.All(workNestRefs, n => Assert.Equal("WorkNest.Domain", n));
    }

    [Fact]
    public void Application_has_no_web_or_provider_dependencies() =>
        Assert.DoesNotContain(References(Application), n =>
            n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) ||
            n.StartsWith("Npgsql", StringComparison.Ordinal) ||
            n.StartsWith("Microsoft.EntityFrameworkCore.Relational", StringComparison.Ordinal));

    [Fact]
    public void Infrastructure_does_not_depend_on_Api() =>
        Assert.DoesNotContain(References(Infrastructure), n => n == "WorkNest.Api");
}
