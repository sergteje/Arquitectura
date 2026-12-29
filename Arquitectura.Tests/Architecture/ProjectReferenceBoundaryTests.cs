using System.Xml.Linq;
using Xunit;

namespace Arquitectura.Tests.Architecture;

public sealed class ProjectReferenceBoundaryTests
{
    [Fact]
    public void ProductionProjectsRespectDependencyBoundaries()
    {
        foreach (var project in GetProjectFiles())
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

    private static string RepositoryRoot()
    {
        DirectoryInfo? root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Arquitectura.slnx")))
            root = root.Parent;
        Assert.NotNull(root);
        return root!.FullName;
    }

    internal static string[] GetProjectFiles()
    {
        var root = RepositoryRoot();
        return new[] { "Modules", "BuildingBlocks" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.csproj", SearchOption.AllDirectories))
            .Append(Path.Combine(root, "Arquitectura.Host", "Arquitectura.Host.csproj"))
            .Append(Path.Combine(root, "Arquitectura.ServiceDefaults", "Arquitectura.ServiceDefaults.csproj"))
            .Append(Path.Combine(root, "Arquitectura.AppHost", "Arquitectura.AppHost.csproj"))
            .ToArray();
    }

    private static readonly string[] AbstractionsPackages =
    [
        // Extensions 1.8.0 is pure core composition; its published net11 graph references only ResulTus.
        "ResulTus", "ResulTus.Extensions", "ResulTus.Mediator", "ResulTus.Validation",
        "ResulTus.SourceGenerators", "ResulTus.Analyzers"
    ];

    [Fact]
    public void AbstractionsUsesOnlyCoreResulTusDependencies()
    {
        var root = RepositoryRoot();
        var project = Assert.Single(GetProjectFiles(), file =>
            Path.GetFileNameWithoutExtension(file) == "BuildingBlocks.Abstractions");
        var files = new List<string> { project };

        // Include shared declarations in the project's ancestors, not just its csproj.
        for (DirectoryInfo? directory = new(Path.GetDirectoryName(project)!);
             directory is not null; directory = directory.Parent)
        {
            foreach (var name in new[] { "Directory.Build.props", "Directory.Build.targets" })
            {
                var file = Path.Combine(directory.FullName, name);
                if (File.Exists(file))
                    files.Add(file);
            }

            if (directory.FullName == root)
                break;
        }

        foreach (var file in files)
        {
            var forbidden = ForbiddenAbstractionsDependencies(XDocument.Load(file)).ToArray();
            Assert.True(forbidden.Length == 0,
                $"BuildingBlocks.Abstractions must not depend on {string.Join(", ", forbidden)} in {Path.GetRelativePath(root, file)}");
        }
    }

    private static IEnumerable<string> ForbiddenAbstractionsDependencies(XDocument project)
    {
        foreach (var item in project.Descendants().Where(element =>
            element.Name.LocalName is "PackageReference" or "FrameworkReference"))
        {
            if ((string?)item.Attribute("Include") is not { } include)
            {
                // A later Update could otherwise override the approved analyzer-only assets.
                if (item.Name.LocalName == "PackageReference"
                    && string.Equals((string?)item.Attribute("Update"), "Meziantou.Analyzer", StringComparison.OrdinalIgnoreCase))
                    yield return "PackageReference Update 'Meziantou.Analyzer'";
                continue;
            }

            if (item.Name.LocalName == "FrameworkReference"
                || (!AbstractionsPackages.Contains(include, StringComparer.OrdinalIgnoreCase)
                    && !IsPrivateAnalyzerOnlyReference(item, include)))
                yield return $"{item.Name.LocalName} '{include}'";
        }
    }

    private static bool IsPrivateAnalyzerOnlyReference(XElement item, string include)
    {
        if (item.Name.LocalName != "PackageReference"
            || !string.Equals(include, "Meziantou.Analyzer", StringComparison.OrdinalIgnoreCase)
            || !string.Equals((string?)item.Attribute("PrivateAssets"), "all", StringComparison.OrdinalIgnoreCase)
            || item.Elements().Any(element => element.Name.LocalName is "PrivateAssets" or "IncludeAssets"))
            return false;

        // Only the explicit, non-transitive analyzer/build assets are permitted.
        // An omitted, broader or duplicated asset list is rejected.
        var assets = ((string?)item.Attribute("IncludeAssets"))?.Split(';', StringSplitOptions.TrimEntries);
        return assets is { Length: 2 }
            && assets.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(["analyzers", "build"]);
    }

    [Theory]
    [InlineData("Meziantou.Analyzer", "all", "analyzers;build", true)]
    [InlineData("meziantou.analyzer", "ALL", "build;analyzers", true)]
    [InlineData("Meziantou.Analyzer", null, "analyzers;build", false)]
    [InlineData("Meziantou.Analyzer", "none", "analyzers;build", false)]
    [InlineData("Meziantou.Analyzer", "all", null, false)]
    [InlineData("Meziantou.Analyzer", "all", "analyzers", false)]
    [InlineData("Meziantou.Analyzer", "all", "analyzers;build;runtime", false)]
    [InlineData("Meziantou.Analyzer", "all", "analyzers;build;compile", false)]
    [InlineData("Meziantou.Analyzer", "all", "analyzers;build;native", false)]
    [InlineData("Meziantou.Analyzer", "all", "analyzers;build;buildTransitive", false)]
    [InlineData("Unknown.Analyzer", "all", "analyzers;build", false)]
    public void AbstractionsOnlyAllowsTheExplicitPrivateAnalyzerAssets(
        string name, string? privateAssets, string? includeAssets, bool allowed)
    {
        var item = new XElement("PackageReference", new XAttribute("Include", name));
        if (privateAssets is not null)
            item.SetAttributeValue("PrivateAssets", privateAssets);
        if (includeAssets is not null)
            item.SetAttributeValue("IncludeAssets", includeAssets);
        var fixture = new XDocument(new XElement("Project", new XElement("ItemGroup", item)));

        Assert.Equal(allowed, !ForbiddenAbstractionsDependencies(fixture).Any());
    }

    [Fact]
    public void AbstractionsRejectsAnalyzerMetadataOverrides()
    {
        var approved = new XElement("PackageReference",
            new XAttribute("Include", "Meziantou.Analyzer"),
            new XAttribute("PrivateAssets", "all"),
            new XAttribute("IncludeAssets", "analyzers;build"));
        var update = new XElement("PackageReference",
            new XAttribute("Update", "Meziantou.Analyzer"),
            new XAttribute("IncludeAssets", "runtime;analyzers;build"));
        var fixture = new XDocument(new XElement("Project", new XElement("ItemGroup", approved, update)));
        Assert.Single(ForbiddenAbstractionsDependencies(fixture));

        update.Remove();
        approved.Add(new XElement("IncludeAssets", "runtime;analyzers;build"));
        Assert.Single(ForbiddenAbstractionsDependencies(fixture));
    }

    [Theory]
    [InlineData("PackageReference", "ResulTus", true)]
    [InlineData("PackageReference", "ResulTus.Extensions", true)]
    [InlineData("PackageReference", "ResulTus.Mediator", true)]
    [InlineData("PackageReference", "ResulTus.Validation", true)]
    [InlineData("PackageReference", "ResulTus.SourceGenerators", true)]
    [InlineData("PackageReference", "resultus.analyzers", true)]
    [InlineData("PackageReference", "Dapper", false)]
    [InlineData("PackageReference", "StackExchange.Redis", false)]
    [InlineData("PackageReference", "ResulTus.AspNetCore", false)]
    [InlineData("PackageReference", "ResulTus.Resilience", false)]
    [InlineData("FrameworkReference", "Microsoft.AspNetCore.App", false)]
    public void AbstractionsDependencyRuleDetectsForbiddenReferences(string elementName, string name, bool allowed)
    {
        var fixture = new XDocument(new XElement("Project",
            new XElement("ItemGroup", new XElement(elementName, new XAttribute("Include", name)))));
        Assert.Equal(allowed, !ForbiddenAbstractionsDependencies(fixture).Any());
    }

    private static bool IsKnownProject(string name)
    {
        if (name is "Arquitectura.Host" or "Arquitectura.ServiceDefaults" or "Arquitectura.AppHost"
            or "BuildingBlocks.Abstractions" or "BuildingBlocks.Infrastructure" or "BuildingBlocks.AspNetCore")
            return true;
        var parts = name.Split('.');
        return parts[0] == "Modules" && (parts.Length == 2
            || (parts.Length == 3 && parts[2] is "Infrastructure" or "Api"));
    }

    internal static bool IsAllowedReference(string source, string target)
    {
        if (source == "Arquitectura.AppHost")
            return target == "Arquitectura.Host";
        if (source == "Arquitectura.Host")
            return target != source && target != "Arquitectura.AppHost" && IsKnownProject(target);
        if (source is "BuildingBlocks.Abstractions" or "Arquitectura.ServiceDefaults")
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
    [InlineData("Arquitectura.Host", "Modules.Future.Api", true)]
    [InlineData("Arquitectura.Host", "Modules.Future.Infrastructure", true)]
    [InlineData("Arquitectura.Host", "Arquitectura.ServiceDefaults", true)]
    [InlineData("Arquitectura.Host", "Arquitectura.Legacy", false)]
    [InlineData("Arquitectura.Host", "Arquitectura.AppHost", false)]
    [InlineData("Arquitectura.AppHost", "Arquitectura.Host", true)]
    [InlineData("Arquitectura.AppHost", "Modules.Auth", false)]
    [InlineData("Arquitectura.AppHost", "BuildingBlocks.Abstractions", false)]
    [InlineData("Arquitectura.ServiceDefaults", "Modules.Auth", false)]
    [InlineData("Arquitectura.ServiceDefaults", "BuildingBlocks.Infrastructure", false)]
    [InlineData("Arquitectura.ServiceDefaults", "Arquitectura.Host", false)]
    public void ReferencePolicyRejectsForbiddenDependencies(string source, string target, bool allowed)
    {
        Assert.Equal(allowed, IsAllowedReference(source, target));
    }
}
