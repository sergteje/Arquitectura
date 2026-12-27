using BuildingBlocks.Abstractions.Identity;
using FluentAssertions;
using Modules.LabRequests.Features;
using Modules.Organizations.Contracts;
using Modules.Organizations.Features;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class DocumentSeriesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("x")]
    [InlineData("-X")]
    [InlineData("A B")]
    [InlineData("A_")]
    public void PrefixIsExplicit(string? prefix) => DocumentSeriesService.IsCanonicalPrefix(prefix).Should().BeFalse();
    [Theory]
    [InlineData(null,true)]
    [InlineData("A-000001",true)]
    [InlineData("XX-999999",true)]
    [InlineData("ABCDEFGHIJKL-000001",true)]
    [InlineData("ABCDEFGHIJKLM-000001",false)]
    [InlineData("ABC-DEF-000001",true)]
    [InlineData("AB_-000001",false)]
    [InlineData("LAB-000000",false)]
    [InlineData("lab-000010",false)]
    [InlineData("X-123",false)]
    [InlineData("X-00000x",false)]
    public void NumberFormat(string? number,bool valid) => LabRequestRules.IsDocumentNumber(number).Should().Be(valid);
    [Fact]
    public async Task InvalidActorScopeYearAndVersionNeverReachRepository()
    {
        var token=TestContext.Current.CancellationToken;
        var actor=new Mock<ICurrentUser>(); var authenticated=false;
        actor.SetupGet(x=>x.IsAuthenticated).Returns(()=>authenticated);
        actor.SetupGet(x=>x.UserId).Returns(42);
        var repository=new Mock<IDocumentSeriesRepository>(MockBehavior.Strict);
        var service=new DocumentSeriesService(actor.Object,repository.Object);
        (await service.ReadAsync(new(10,"11"),token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        authenticated=true;
        (await service.ReadAsync(new(0,"11"),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await service.ReadAsync(new(10,"01"),token)).ShouldFail().Code.Should().Be("DOCUMENT_SERIES_INVALID");
        (await service.WriteAsync(new(10,"11",new("bad","0000000000000000")),token)).ShouldFail().Code.Should().Be("DOCUMENT_SERIES_INVALID");
        (await service.WriteAsync(new(10,"11",new("LAB","bad")),token)).ShouldFail().Code.Should().Be("DOCUMENT_SERIES_INVALID");
        (await service.WriteAsync(new(10,"11",null!),token)).ShouldFail().Code.Should().Be("DOCUMENT_SERIES_INVALID");
        repository.VerifyNoOtherCalls();
    }
}
