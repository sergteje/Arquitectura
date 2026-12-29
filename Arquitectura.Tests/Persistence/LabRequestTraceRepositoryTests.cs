using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using FluentAssertions;
using Modules.LabRequests.Infrastructure.Persistence;
using Modules.Documents.Infrastructure.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class LabRequestTraceRepositoryTests
{
    private const string Payload="""
      {"version":"0011223344556677","canLink":true,"canAttach":true,
       "links":[{"requestId":"4","subject":"Related","state":"draft","kind":"related","isEarlier":true,"linkedVersion":"0011223344556677","otherLinkedVersion":"0011223344556678","currentVersion":"0011223344556679","linkedAtUtc":"2026-12-26T01:00:00Z"}],
       "versions":[{"version":"0011223344556677","state":"draft","lineCount":1,"occurredAtUtc":"2026-12-26T01:00:00Z"}],
       "attachments":[{"id":"b4ea8106-3080-4696-9c24-b260d8fd0001","fileName":"fixture.csv","contentType":"text/csv","sizeBytes":7,"sourceVersion":"0011223344556677","expiresAt":"2026-12-27T01:00:00Z"}]}
      """;
    [Fact]
    public async Task ValidTracePreservesScopeAndRejectsMalformedProjections()
    {
        var token=TestContext.Current.CancellationToken;
        var store=new Mock<IPrivateDocumentFileStore>();
        var scope=new DocumentTraceScope(store.Object);
        var id=Guid.NewGuid();
        store.SetupGet(x=>x.ScopeId).Returns(Result<Guid>.Success(id));
        using(var fixture=new LabRequestSqlFixture(0,Payload))
        {
            var repository=new LabRequestTraceRepository(fixture.ConnectionFactory,[scope],new RecordingLogger<LabRequestTraceRepository>());
            var trace=(await repository.ExecuteAsync(42,2,3,"read",null,null,null,null,null,token)).ShouldSucceed();
            trace.Links.Single().RequestId.Should().Be("4");
            trace.Attachments.Single().FileName.Should().Be("fixture.csv");
            fixture.AssertCommand("dbo.sp_LabRequest_Trace",2,42);
            fixture.Value("StorageScope").Should().Be(id);
        }
        foreach(var payload in new string?[]{null,Payload.Replace("\"related\"","\"unexpected\""),Payload.Replace("fixture.csv","../fixture.csv"),Payload.Replace("\"isEarlier\":true","\"isEarlier\":false")})
        {
            using var fixture=new LabRequestSqlFixture(0,payload);
            var repository=new LabRequestTraceRepository(fixture.ConnectionFactory,[],new RecordingLogger<LabRequestTraceRepository>());
            (await repository.ExecuteAsync(42,2,3,"read",null,null,null,null,null,token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
        store.SetupGet(x=>x.ScopeId).Returns(Result<Guid>.Failure(DocumentFileErrors.StorageFailed()));
        using(var fixture=new LabRequestSqlFixture(0,Payload))
        {
            var repository=new LabRequestTraceRepository(fixture.ConnectionFactory,[scope],new RecordingLogger<LabRequestTraceRepository>());
            (await repository.ExecuteAsync(42,2,3,"attach",null,null,null,null,id,token)).ShouldFail().Code.Should().Be("DOCUMENT_STORAGE_FAILED");
        }
    }

    [Theory]
    [InlineData(1,"ORGANIZATION_NOT_FOUND")]
    [InlineData(2,"ORGANIZATION_FORBIDDEN")]
    [InlineData(3,"LAB_REQUEST_NOT_FOUND")]
    [InlineData(4,"LAB_REQUEST_INVALID")]
    [InlineData(6,"LAB_REQUEST_CONFLICT")]
    [InlineData(99,"DATABASE_ERROR")]
    public async Task SqlStatusIsMapped(int status,string code)
    {
        using var fixture=new LabRequestSqlFixture(status,null);
        var repository=new LabRequestTraceRepository(fixture.ConnectionFactory,[],new RecordingLogger<LabRequestTraceRepository>());
        (await repository.ExecuteAsync(42,2,3,"read",null,null,null,null,null,TestContext.Current.CancellationToken)).ShouldFail().Code.Should().Be(code);
    }
    [Fact]
    public async Task SqlExceptionIsClassified()
    {
        var repository=new LabRequestTraceRepository(new ThrowingConnectionFactory(),[],new RecordingLogger<LabRequestTraceRepository>());
        (await repository.ExecuteAsync(42,2,3,"read",null,null,null,null,null,TestContext.Current.CancellationToken)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
    }
}
