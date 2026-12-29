using FluentAssertions;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Infrastructure.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class LabRequestAuditRepositoryTests
{
    private const string Payload="""
        {"items":[{"auditId":"9007199254740993","requestId":"3","actorUserId":42,"action":"updated","previousState":"draft",
        "state":"draft","previousLineCount":2,"lineCount":1,"occurredAtUtc":"2026-12-26T01:00:00Z"}],"totalCount":1,"page":1,"pageSize":20}
        """;

    [Fact]
    public async Task ScopedAuditProjectionIncludesOnlySafeValuesAndRejectsMismatchedRows()
    {
        var token=TestContext.Current.CancellationToken;
        var query=new ListLabRequestAuditQuery(2,3,42,"updated",1,20);
        using(var fixture=new LabRequestSqlFixture(0,Payload))
        {
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            var row=(await repository.ListAuditAsync(42,query,token)).ShouldSucceed().Items.Single();
            row.AuditId.Should().Be("9007199254740993");
            row.PreviousLineCount.Should().Be(2);
            row.LineCount.Should().Be(1);
            fixture.AssertCommand("dbo.sp_LabRequest_ListAudit",2,42);
            fixture.Value("FilterActorUserId").Should().Be(42);
        }
        foreach(var payload in new[] {Payload.Replace("actorUserId\":42","actorUserId\":43"),Payload.Replace("updated","unknown"),Payload.Replace("requestId\":\"3","requestId\":\"4")})
        {
            using var fixture=new LabRequestSqlFixture(0,payload);
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            (await repository.ListAuditAsync(42,query,token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
    }

    [Fact]
    public async Task AuditPageAcceptsInclusiveLimitAndRejectsMismatchedMetadata()
    {
        var token = TestContext.Current.CancellationToken;
        var query = new ListLabRequestAuditQuery(2, 3, 42, "updated", 2, 2);
        var item = new LabRequestAuditItem("9", "3", 42, "updated", "draft", "draft", 2, 1, DateTimeOffset.UnixEpoch);
        var page = new LabRequestAuditPage([item, item with { AuditId = "10" }], 2, 2, 2);
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        using (var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(page, options)))
        {
            var repository = new LabRequestRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestRepository>());
            (await repository.ListAuditAsync(42, query, token)).ShouldSucceed().Items.Should().HaveCount(2);
            fixture.Value("Page").Should().Be(2);
            fixture.Value("PageSize").Should().Be(2);
        }
        using (var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(page with { Items = [], TotalCount = 0 }, options)))
        {
            var repository = new LabRequestRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestRepository>());
            (await repository.ListAuditAsync(42, query, token)).ShouldSucceed().Items.Should().BeEmpty();
        }
        foreach (var malformed in new[] { page with { Page = 1 }, page with { PageSize = 3 },
            page with { TotalCount = 1 }, page with { Items = null! },
            page with { Items = [item, item with { AuditId = "10" }, item with { AuditId = "11" }], TotalCount = 3 },
            page with { Items = [null!] }, page with { Items = [item, item with { AuditId = "10", ActorUserId = 43 }] } })
        {
            using var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(malformed, options));
            var repository = new LabRequestRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestRepository>());
            (await repository.ListAuditAsync(42, query, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
    }

    [Fact]
    public async Task AuditWithoutOptionalFiltersAcceptsCreationAndRejectsWrongSelectedAction()
    {
        var token = TestContext.Current.CancellationToken;
        var item = new LabRequestAuditItem("9", "3", 42, "created", null, "draft", null, 1, DateTimeOffset.UnixEpoch);
        var query = new ListLabRequestAuditQuery(2, null, null, null, 1, 20);
        var payload = System.Text.Json.JsonSerializer.Serialize(new LabRequestAuditPage([item], 1, 1, 20),
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        using (var fixture = new LabRequestSqlFixture(0, payload))
        {
            var repository = new LabRequestRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestRepository>());
            var row = (await repository.ListAuditAsync(42, query, token)).ShouldSucceed().Items.Single();
            row.PreviousState.Should().BeNull();
            row.PreviousLineCount.Should().BeNull();
            row.Action.Should().Be("created");
        }
        using (var fixture = new LabRequestSqlFixture(0, payload))
        {
            var repository = new LabRequestRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestRepository>());
            (await repository.ListAuditAsync(42, query with { Action = "updated" }, token))
                .ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
    }

    [Fact]
    public async Task AuditRejectsInvalidIdentitiesAndAcceptsInclusiveLineCountBounds()
    {
        var token = TestContext.Current.CancellationToken;
        var query = new ListLabRequestAuditQuery(2, null, null, null, 1, 20);
        var item = new LabRequestAuditItem("9", "3", 42, "updated", "draft", "draft", 0, 50, DateTimeOffset.UnixEpoch);
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        foreach (var valid in new[] { item, item with { PreviousLineCount = 50, LineCount = 1 } })
        {
            using var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(new LabRequestAuditPage([valid], 1, 1, 20), options));
            var repository = new LabRequestRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestRepository>());
            (await repository.ListAuditAsync(42, query, token)).ShouldSucceed().Items.Single().Should().Be(valid);
        }
        foreach (var invalid in new[] { item with { ActorUserId = 0 }, item with { AuditId = "0" },
            item with { RequestId = "0" }, item with { RequestId = "03" }, item with { PreviousState = "invalid" },
            item with { LineCount = 0 }, item with { LineCount = 51 }, item with { PreviousLineCount = -1 },
            item with { PreviousLineCount = 51 } })
        {
            using var fixture = new LabRequestSqlFixture(0, System.Text.Json.JsonSerializer.Serialize(new LabRequestAuditPage([invalid], 1, 1, 20), options));
            var repository = new LabRequestRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestRepository>());
            (await repository.ListAuditAsync(42, query, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
    }

}
