using System.Reflection;

namespace Scheduler.ArchitectureTests;

/// <summary>
/// Clean Architecture dependency rule, checked on compiled assemblies:
/// Domain -> nothing; Application -> Domain; Infrastructure -> Application, Domain; Api -> all.
/// A wrong reference fails CI, whoever (or whatever agent) added it.
/// </summary>
public sealed class LayerDependencyTests
{
    private static readonly Assembly Domain = typeof(Scheduler.Domain.AssemblyReference).Assembly;
    private static readonly Assembly Application = typeof(Scheduler.Application.AssemblyReference).Assembly;

    private static readonly string[] Frameworks =
    [
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Microsoft.AspNetCore",
        "Microsoft.Extensions.DependencyInjection",
        "OpenTelemetry",
    ];

    [Fact]
    public void Domain_depends_on_no_other_layer_or_framework()
    {
        AssertNoReference(Domain, ["Scheduler.Application", "Scheduler.Infrastructure", "Scheduler.Api", .. Frameworks]);
    }

    [Fact]
    public void Application_depends_only_on_domain()
    {
        AssertNoReference(Application, ["Scheduler.Infrastructure", "Scheduler.Api", .. Frameworks]);
    }

    private static void AssertNoReference(Assembly assembly, string[] forbiddenPrefixes)
    {
        var violations = ReferencedAssemblyNames(assembly)
            .Where(name => forbiddenPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            .ToList();

        Assert.True(violations.Count == 0,
            $"{assembly.GetName().Name} must not reference: {string.Join(", ", violations)}");
    }

    private static IEnumerable<string> ReferencedAssemblyNames(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty);
}
