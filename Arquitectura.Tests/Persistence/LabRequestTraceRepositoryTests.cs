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
        var logger = new RecordingLogger<LabRequestTraceRepository>();
        var repository=new LabRequestTraceRepository(new ThrowingConnectionFactory(),[],logger);
        (await repository.ExecuteAsync(42,2,3,"read",null,null,null,null,null,TestContext.Current.CancellationToken)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        logger.Entries.Should().ContainSingle();
        logger.Entries[0].Level.Should().Be(Microsoft.Extensions.Logging.LogLevel.Error);
        logger.Entries[0].Exception.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public async Task ReadRemainsAvailableWhenPrivateStorageScopeCannotBeResolved()
    {
        var token = TestContext.Current.CancellationToken;
        var store = new Mock<IPrivateDocumentFileStore>(MockBehavior.Strict);
        store.SetupGet(x => x.ScopeId).Returns(Result<Guid>.Failure(DocumentFileErrors.StorageFailed()));
        using var fixture = new LabRequestSqlFixture(0, Payload);
        var repository = new LabRequestTraceRepository(fixture.ConnectionFactory, [new DocumentTraceScope(store.Object)],
            new RecordingLogger<LabRequestTraceRepository>());
        (await repository.ExecuteAsync(42, 2, 3, "read", null, null, null, null, null, token))
            .ShouldSucceed().Links.Should().ContainSingle();
        fixture.Value("StorageScope").Should().Be(DBNull.Value);
    }

    [Fact]
    public async Task TraceAcceptsFiftyItemsPerCollectionAndRejectsOversizeOrNullCollections()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var trace = System.Text.Json.JsonSerializer.Deserialize<global::Modules.LabRequests.Contracts.LabRequestTraceDto>(Payload, options)!;
        var links = Enumerable.Range(4, 50).Select(i => trace.Links[0] with { RequestId = i.ToString() }).ToList();
        var versions = Enumerable.Range(1, 50).Select(i => trace.Versions[0] with { Version = i.ToString("X16", System.Globalization.CultureInfo.InvariantCulture) }).ToList();
        var attachments = Enumerable.Repeat(trace.Attachments[0], 50).Select(x => x with { Id = Guid.NewGuid() }).ToList();
        var full = trace with { Links = links, Versions = versions, Attachments = attachments };
        using (var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(full, options)))
        {
            var repository = new LabRequestTraceRepository(fixture.ConnectionFactory, [], new RecordingLogger<LabRequestTraceRepository>());
            var result = (await repository.ExecuteAsync(42, 2, 3, "read", null, null, null, null, null, token)).ShouldSucceed();
            result.Links.Should().HaveCount(50);
            result.Versions.Should().HaveCount(50);
            result.Attachments.Should().HaveCount(50);
        }
        foreach (var invalid in new[] { trace with { Version = "invalid" }, trace with { Links = null! },
            trace with { Versions = null! }, trace with { Attachments = null! }, full with { Links = [..links, links[0] with { RequestId = "54" }] },
            full with { Versions = [..versions, versions[0] with { Version = "0000000000000033" }] }, full with { Attachments = [..attachments, attachments[0] with { Id = Guid.NewGuid() }] } })
        {
            using var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(invalid, options));
            var repository = new LabRequestTraceRepository(fixture.ConnectionFactory, [], new RecordingLogger<LabRequestTraceRepository>());
            (await repository.ExecuteAsync(42, 2, 3, "read", null, null, null, null, null, token))
                .ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
    }

    [Fact]
    public async Task TraceLinksRequireCanonicalDistinctIdentifiersAndSupportEveryReviewedKind()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var trace = System.Text.Json.JsonSerializer.Deserialize<global::Modules.LabRequests.Contracts.LabRequestTraceDto>(Payload, options)!;
        var link = trace.Links[0];
        foreach (var kind in new[] { "related", "predecessor", "replacement" })
        {
            using var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(trace with
                { Links = [link with { Kind = kind }] }, options));
            var repository = new LabRequestTraceRepository(fixture.ConnectionFactory, [], new RecordingLogger<LabRequestTraceRepository>());
            (await repository.ExecuteAsync(42, 2, 3, "read", null, null, null, null, null, token))
                .ShouldSucceed().Links.Single().Kind.Should().Be(kind);
        }
        foreach (var invalid in new[] { link with { RequestId = "0" }, link with { RequestId = "03" },
            link with { RequestId = "3" }, link with { RequestId = "invalid" }, link with { CurrentVersion = "bad" } })
        {
            using var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(trace with { Links = [invalid] }, options));
            var repository = new LabRequestTraceRepository(fixture.ConnectionFactory, [], new RecordingLogger<LabRequestTraceRepository>());
            (await repository.ExecuteAsync(42, 2, 3, "read", null, null, null, null, null, token))
                .ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
    }

    [Fact]
    public async Task TraceVersionAndAttachmentProjectionsValidateInclusiveLimitsAndRejectEveryMalformedItem()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var trace = System.Text.Json.JsonSerializer.Deserialize<global::Modules.LabRequests.Contracts.LabRequestTraceDto>(Payload, options)!;
        var version = trace.Versions[0];
        var document = trace.Attachments[0];
        var valid = trace with { Versions = [version with { LineCount = 50 }], Attachments = [document with { SizeBytes = DocumentFilePolicy.MaxBytes }] };
        using (var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(valid, options)))
        {
            var repository = new LabRequestTraceRepository(fixture.ConnectionFactory, [], new RecordingLogger<LabRequestTraceRepository>());
            var result = (await repository.ExecuteAsync(42, 2, 3, "read", null, null, null, null, null, token)).ShouldSucceed();
            result.Versions.Single().LineCount.Should().Be(50);
            result.Attachments.Single().SizeBytes.Should().Be(DocumentFilePolicy.MaxBytes);
        }
        foreach (var invalid in new[] { trace with { Versions = [version, null!] },
            trace with { Versions = [version, version with { Version = "invalid" }] },
            trace with { Versions = [version, version with { State = "invalid" }] },
            trace with { Versions = [version, version with { LineCount = 0 }] },
            trace with { Versions = [version, version with { LineCount = 51 }] },
            trace with { Attachments = [document, null!] }, trace with { Attachments = [document, document with { Id = Guid.Empty }] },
            trace with { Attachments = [document, document with { SizeBytes = 0 }] },
            trace with { Attachments = [document, document with { SizeBytes = DocumentFilePolicy.MaxBytes + 1 }] },
            trace with { Attachments = [document, document with { SourceVersion = "invalid" }] } })
        {
            using var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(invalid, options));
            var repository = new LabRequestTraceRepository(fixture.ConnectionFactory, [], new RecordingLogger<LabRequestTraceRepository>());
            (await repository.ExecuteAsync(42, 2, 3, "read", null, null, null, null, null, token))
                .ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
    }

}
