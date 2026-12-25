using System.Xml.Linq;
using Xunit;

namespace Arquitectura.Tests.Architecture;

public sealed class ProjectReferenceBoundaryTests
{
    [Fact]
    public void ModuleAndBuildingBlockProjectsRespectDependencyBoundaries()
    {
        DirectoryInfo? root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Arquitectura.slnx")))
            root = root.Parent;
        Assert.NotNull(root);

        foreach (var folder in new[] { "Modules", "BuildingBlocks" })
        foreach (var project in Directory.EnumerateFiles(Path.Combine(root!.FullName, folder), "*.csproj", SearchOption.AllDirectories))
        {
            var name = Path.GetFileNameWithoutExtension(project);
            Assert.True(IsKnownProject(name), $"Unknown architectural layer: {name}");
            var projectXml = XDocument.Load(project);
            foreach (var reference in projectXml.Descendants("ProjectReference"))
            {
                var include = ((string?)reference.Attribute("Include") ?? "").Replace('\\', '/');
                var target = Path.GetFileNameWithoutExtension(include);
                Assert.True(IsAllowedReference(name, target), $"{name} must not reference {target}");
            }
        }
    }

    private static bool IsKnownProject(string name)
    {
        if (name is "BuildingBlocks.Abstractions" or "BuildingBlocks.Infrastructure" or "BuildingBlocks.AspNetCore")
            return true;
        var parts = name.Split('.');
        return parts[0] == "Modules" && (parts.Length == 2
            || (parts.Length == 3 && parts[2] is "Infrastructure" or "Api"));
    }

    private static bool IsAllowedReference(string source, string target)
    {
        if (source == "BuildingBlocks.Abstractions")
            return false;
        if (source is "BuildingBlocks.Infrastructure" or "BuildingBlocks.AspNetCore")
            return target == "BuildingBlocks.Abstractions";

        if (!source.StartsWith("Modules.", StringComparison.Ordinal))
            return false;

        var parts = source.Split('.');
        if (parts.Length < 2)
            return false;
        var module = string.Join(".", parts.Take(2));
        if (source == module)
            return target == "BuildingBlocks.Abstractions";
        if (source == module + ".Infrastructure")
            return target == module || target is "BuildingBlocks.Abstractions" or "BuildingBlocks.Infrastructure";
        if (source == module + ".Api")
            return target == module || target is "BuildingBlocks.Abstractions" or "BuildingBlocks.AspNetCore";
        return false;
    }

    [Theory]
    [InlineData("Modules.Future", "BuildingBlocks.Abstractions", true)]
    [InlineData("Modules.Future", "Modules.Future.Infrastructure", false)]
    [InlineData("Modules.Future.Infrastructure", "Modules.Auth", false)]
    [InlineData("Modules.Future.Infrastructure", "Modules.Future", true)]
    [InlineData("Modules.Future.Api", "Modules.Future.Infrastructure", false)]
    [InlineData("Modules.Future.Api", "BuildingBlocks.Infrastructure", false)]
    [InlineData("Modules.Future.Api", "BuildingBlocks.AspNetCore", true)]
    [InlineData("Modules.Future.Api", "Arquitectura.Host", false)]
    [InlineData("BuildingBlocks.Infrastructure", "Modules.Future", false)]
    [InlineData("BuildingBlocks.Abstractions", "BuildingBlocks.AspNetCore", false)]
    [InlineData("Modules.Future.Unknown", "BuildingBlocks.Abstractions", false)]
    public void ReferencePolicyRejectsForbiddenDependencies(string source, string target, bool allowed)
    {
        Assert.Equal(allowed, IsAllowedReference(source, target));
    }
}
