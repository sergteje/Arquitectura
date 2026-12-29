using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Jobs;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class DocumentScopeCapabilityTests
{
    [Fact]
    public void ScopePortsExposeOnlyTheOpaqueReadOnlyResult()
    {
        foreach (var type in new[] { typeof(IDocumentTraceScope), typeof(IPdfReportJobScope) })
        {
            var property = Assert.Single(type.GetProperties());
            Assert.Equal("ScopeId", property.Name);
            Assert.Equal(typeof(Result<Guid>), property.PropertyType);
            Assert.True(property.CanRead);
            Assert.False(property.CanWrite);
            Assert.Empty(property.GetIndexParameters());

            var getter = Assert.Single(type.GetMethods());
            Assert.Equal(property.GetMethod, getter);
            Assert.Empty(getter.GetParameters());
        }
    }
}
