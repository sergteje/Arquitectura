using FluentAssertions;
using Xunit;

namespace Arquitectura.Tests.Architecture;

/// <summary>
/// Enforces the FluentValidation removal checklist: no package reference, source usage or output
/// assembly may reintroduce FluentValidation after the ResulTus.Contracts migration.
/// </summary>
public sealed class ValidationPackageBoundaryTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
               && !(File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props"))
                   && File.Exists(Path.Combine(directory.FullName, "Arquitectura.slnx"))))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            Assert.Skip("Repository root markers were not found above the test output directory; the boundary guard runs only from a source checkout.");
        }

        return directory!.FullName;
    }

    private static IEnumerable<string> SourceFiles(string root, params string[] folders) =>
        folders
            .SelectMany(folder => Directory.EnumerateFiles(
                Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !string.Equals(Path.GetFileNameWithoutExtension(path), nameof(ValidationPackageBoundaryTests), StringComparison.Ordinal));

    [Fact]
    public void NoProjectOrCentralPackageReferencesFluentValidation()
    {
        var root = RepoRoot();
        var files = Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Append(Path.Combine(root, "Directory.Packages.props"))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

        foreach (var file in files)
        {
            File.ReadAllText(file).Should().NotContain("FluentValidation", $"because {Path.GetRelativePath(root, file)} must not reference FluentValidation");
        }
    }

    [Fact]
    public void NoSourceFileUsesFluentValidationApis()
    {
        var root = RepoRoot();
        var forbidden = new[] { "using FluentValidation", "AbstractValidator", "AddValidatorsFromAssembly" };
        foreach (var file in SourceFiles(root, "Arquitectura.Host", "BuildingBlocks", "Modules", "Arquitectura.Tests"))
        {
            var content = File.ReadAllText(file);
            foreach (var token in forbidden)
            {
                content.Should().NotContain(token, $"because {Path.GetRelativePath(root, file)} must not use FluentValidation");
            }
        }
    }

    [Fact]
    public void OutputDoesNotContainFluentValidationAssemblies()
    {
        Directory.EnumerateFiles(AppContext.BaseDirectory, "FluentValidation*.dll", SearchOption.AllDirectories)
            .Should().BeEmpty();
    }
}
