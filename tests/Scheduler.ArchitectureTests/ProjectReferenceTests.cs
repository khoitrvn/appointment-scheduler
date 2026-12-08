using System.Xml.Linq;

namespace Scheduler.ArchitectureTests;

/// <summary>
/// The compiler drops references to assemblies that are never used, so assembly checks alone
/// miss a forbidden reference that is declared but not used yet. These tests read the .csproj files.
/// </summary>
public sealed class ProjectReferenceTests
{
    [Theory]
    [InlineData("Scheduler.Domain", new string[0])]
    [InlineData("Scheduler.Application", new[] { "Scheduler.Domain" })]
    [InlineData("Scheduler.Infrastructure", new[] { "Scheduler.Application" })]
    public void Project_references_follow_the_dependency_rule(string project, string[] allowed)
    {
        var actual = ProjectReferences(project);

        Assert.Equal(allowed.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("Scheduler.Domain")]
    [InlineData("Scheduler.Application")]
    public void Inner_layers_have_no_infrastructure_packages(string project)
    {
        var packages = Csproj(project).Descendants("PackageReference")
            .Select(e => (string?)e.Attribute("Include") ?? string.Empty);

        Assert.DoesNotContain(packages, p =>
            p.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
            p.StartsWith("Npgsql", StringComparison.Ordinal) ||
            p.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    private static IEnumerable<string> ProjectReferences(string project) =>
        Csproj(project).Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(((string?)e.Attribute("Include") ?? string.Empty).Replace('\\', '/')));

    private static XDocument Csproj(string project) =>
        XDocument.Load(Path.Combine(RepoRoot(), "src", project, $"{project}.csproj"));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Scheduler.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (Scheduler.slnx) not found.");
    }
}
