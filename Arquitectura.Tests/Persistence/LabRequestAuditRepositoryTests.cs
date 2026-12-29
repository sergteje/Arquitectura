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
}
