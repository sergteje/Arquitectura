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
            var projectXml = XDocument.Load(project);
            foreach (var reference in projectXml.Descendants("ProjectReference"))
            {
                var include = ((string?)reference.Attribute("Include") ?? "").Replace('\\', '/');
                var target = Path.GetFileNameWithoutExtension(include);
                var ownModule = name.StartsWith("Modules.", StringComparison.Ordinal)
                    ? string.Join(".", name.Split('.').Take(2))
                    : "";
                var allowed = target.StartsWith("BuildingBlocks.", StringComparison.Ordinal)
                    || (ownModule.Length > 0 && (target == ownModule
                        || target.StartsWith(ownModule + ".", StringComparison.Ordinal)));
                Assert.True(allowed, $"{name} must not reference {target}");
                if (name == "BuildingBlocks.Abstractions")
                    Assert.False(target.StartsWith("BuildingBlocks.Infrastructure", StringComparison.Ordinal));
                if (name == ownModule)
                    Assert.False(target.EndsWith(".Infrastructure", StringComparison.Ordinal)
                        || target.EndsWith(".Api", StringComparison.Ordinal));
            }
        }
    }
}
