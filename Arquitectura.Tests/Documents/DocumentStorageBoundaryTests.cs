using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Infrastructure.Documents;
using Mono.Cecil;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class DocumentStorageBoundaryTests
{
    [Fact]
    public void OtherModulesAndHostCannotBypassAuthorizedDocumentReader()
    {
        var forbidden = new[]
        {
            typeof(IPrivateDocumentFileStore).FullName,
            typeof(PrivateDocumentFileStore).FullName
        };
        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "Modules.Documents.dll", "Modules.Documents.Infrastructure.dll",
            "BuildingBlocks.Infrastructure.dll", "BuildingBlocks.Abstractions.dll"
        };
        var production = Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll")
            .Where(file => Path.GetFileName(file).StartsWith("Modules.", StringComparison.Ordinal) ||
                Path.GetFileName(file).StartsWith("BuildingBlocks.", StringComparison.Ordinal) ||
                Path.GetFileName(file) == "Arquitectura.Host.dll").ToArray();

        // Positive sensor: the real persistence assembly does consume the private primitive.
        using (var documentInfrastructure = ModuleDefinition.ReadModule(
            Assert.Single(production, file => Path.GetFileName(file) == "Modules.Documents.Infrastructure.dll")))
            Assert.Contains(documentInfrastructure.GetTypeReferences(), type => forbidden.Contains(type.FullName));

        foreach (var file in production.Where(file => !allowed.Contains(Path.GetFileName(file))))
        {
            using var module = ModuleDefinition.ReadModule(file);
            Assert.DoesNotContain(module.GetTypeReferences(), type => forbidden.Contains(type.FullName));
        }
    }
}
