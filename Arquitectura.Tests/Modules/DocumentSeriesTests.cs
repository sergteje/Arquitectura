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
    [InlineData("ABCDEFGHIJKLM")]
    public void PrefixIsExplicit(string? prefix) => DocumentSeriesService.IsCanonicalPrefix(prefix).Should().BeFalse();

    [Theory]
    [InlineData("A")]
    [InlineData("9")]
    [InlineData("ABCDEFGHIJKL")]
    [InlineData("A-9")]
    public void CanonicalPrefixAcceptsAsciiAndInclusiveBounds(string prefix) =>
        DocumentSeriesService.IsCanonicalPrefix(prefix).Should().BeTrue();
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
        var actor=new Mock<ICurrentUser>(); var authenticated=false; int? userId=42;
        actor.SetupGet(x=>x.IsAuthenticated).Returns(()=>authenticated);
        actor.SetupGet(x=>x.UserId).Returns(()=>userId);
        var repository=new Mock<IDocumentSeriesRepository>(MockBehavior.Strict);
        var service=new DocumentSeriesService(actor.Object,repository.Object);
        (await service.ReadAsync(new(10,"11"),token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        authenticated=true;
        userId=0;
        (await service.ReadAsync(new(10,"11"),token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        userId=42;
        (await service.ReadAsync(new(0,"11"),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await service.ReadAsync(new(10,"01"),token)).ShouldFail().Code.Should().Be("DOCUMENT_SERIES_INVALID");
        (await service.ReadAsync(new(10,"0"),token)).ShouldFail().Code.Should().Be("DOCUMENT_SERIES_INVALID");
        (await service.WriteAsync(new(10,"11",new("bad","0000000000000000")),token)).ShouldFail().Code.Should().Be("DOCUMENT_SERIES_INVALID");
        (await service.WriteAsync(new(10,"11",new("LAB","bad")),token)).ShouldFail().Code.Should().Be("DOCUMENT_SERIES_INVALID");
        (await service.WriteAsync(new(10,"11",new("LAB","0123456789ABCDEG")),token)).ShouldFail().Code.Should().Be("DOCUMENT_SERIES_INVALID");
        (await service.WriteAsync(new(10,"11",null!),token)).ShouldFail().Code.Should().Be("DOCUMENT_SERIES_INVALID");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ValidReadAndWritePreserveScopePrefixAndVersion()
    {
        const long organizationId = 9007199254740993L;
        const string fiscalYearId = "9223372036854775807";
        const string prefix = "A-9";
        const string version = "0123456789ABCDEF";
        byte[] expectedVersion = [1, 35, 69, 103, 137, 171, 205, 239];
        var token = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        actor.SetupGet(x => x.UserId).Returns(42);
        var repository = new Mock<IDocumentSeriesRepository>(MockBehavior.Strict);
        var dto = new DocumentSeriesDto(fiscalYearId, prefix, 17, version);
        repository.Setup(x => x.ReadAsync(organizationId, 42, long.MaxValue, token))
            .ReturnsAsync(Result<DocumentSeriesDto>.Success(dto));
        repository.Setup(x => x.WriteAsync(organizationId, 42, long.MaxValue, prefix,
                It.Is<byte[]>(bytes => bytes.SequenceEqual(expectedVersion)), token))
            .ReturnsAsync(Result<DocumentSeriesDto>.Success(dto));
        var service = new DocumentSeriesService(actor.Object, repository.Object);

        (await new GetDocumentSeriesHandler(service).Handle(new(organizationId, fiscalYearId), token))
            .ShouldSucceed().Should().Be(dto);
        (await new SetDocumentSeriesHandler(service).Handle(
                new(organizationId, fiscalYearId, new(prefix, version)), token))
            .ShouldSucceed().Should().Be(dto);
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
    }
}
