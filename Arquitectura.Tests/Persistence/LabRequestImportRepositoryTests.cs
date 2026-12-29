using System.Text.Json;
using System.Diagnostics;
using BuildingBlocks.Abstractions.Persistence;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Modules.LabRequests.Importing;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Infrastructure.Importing;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class LabRequestImportRepositoryTests
{
    private static CancellationToken Token=>TestContext.Current.CancellationToken;
    private static readonly Guid Id=Guid.Parse("6df66d9c-9a0a-4a2d-baa5-554f868d8412");
    private const long Org=9007199254740993L;
    private const int Actor=42;
    private static readonly string Sha=new('A',64);
    private static readonly JsonSerializerOptions JsonOptions=new(JsonSerializerDefaults.Web);
    private static readonly LabRequestImportRow Row=new(2,null,"Neutral",null,"Line",[]);
    private static LabRequestImportSnapshot Snapshot()=>new(Sha,[Row]);
    private static LabRequestImportPreview Preview()=>new(Id,Sha,DateTimeOffset.UtcNow.AddHours(1),[Row],true,null,null);

    [Theory]
    [InlineData(1,"ORGANIZATION_NOT_FOUND")]
    [InlineData(2,"ORGANIZATION_FORBIDDEN")]
    [InlineData(3,"LAB_IMPORT_NOT_AVAILABLE")]
    [InlineData(4,"LAB_IMPORT_SNAPSHOT_INVALID")]
    [InlineData(5,"LAB_IMPORT_NOT_COMMITTABLE")]
    [InlineData(20,"LAB_IMPORT_CUSTOM_FIELDS_REQUIRED")]
    [InlineData(21,"LAB_IMPORT_DISABLED")]
    [InlineData(9,"DATABASE_ERROR")]
    [InlineData(999,"LAB_IMPORT_SNAPSHOT_INVALID")]
    public async Task ExpectedSqlFailuresMapToStableResult(int status,string code)
    {
        using var fixture=new LabRequestSqlFixture(status,null);
        var repository=new LabRequestImportRepository(fixture.ConnectionFactory,NullLogger<LabRequestImportRepository>.Instance);
        (await repository.CommitAsync(Actor,Org,Id,Token)).ShouldFail().Code.Should().Be(code);
        fixture.AssertCommand("dbo.sp_LabRequestImport_Commit",Org,Actor);
        fixture.Value("PreviewId").Should().Be(Id);
    }

    [Fact]
    public async Task PreflightHasScopedAuthorizationAndRejectsFalsePayload()
    {
        using(var allowed=new LabRequestSqlFixture(0,"true"))
        {
            var repository=new LabRequestImportRepository(allowed.ConnectionFactory,NullLogger<LabRequestImportRepository>.Instance);
            (await repository.CheckEnabledAsync(Actor,Org,Token)).ShouldSucceed().Should().BeTrue();
            allowed.AssertCommand("dbo.sp_LabRequestImport_CheckEnabled",Org,Actor);
        }
        using(var rejected=new LabRequestSqlFixture(21,null))
        {
            var repository=new LabRequestImportRepository(rejected.ConnectionFactory,NullLogger<LabRequestImportRepository>.Instance);
            (await repository.CheckEnabledAsync(Actor,Org,Token)).ShouldFail().Code.Should().Be("LAB_IMPORT_DISABLED");
        }
        using var malformed=new LabRequestSqlFixture(0,"false");
        var bad=new LabRequestImportRepository(malformed.ConnectionFactory,NullLogger<LabRequestImportRepository>.Instance);
        (await bad.CheckEnabledAsync(Actor,Org,Token)).ShouldFail().Code.Should().Be("LAB_IMPORT_SNAPSHOT_INVALID");
    }

    [Fact]
    public async Task PreviewAndCommitMapStrictScopedReceipts()
    {
        var preview=Preview();
        using(var fixture=new LabRequestSqlFixture(0,JsonSerializer.Serialize(preview,JsonOptions)))
        {
            var repository=new LabRequestImportRepository(fixture.ConnectionFactory,NullLogger<LabRequestImportRepository>.Instance);
            (await repository.StorePreviewAsync(Actor,Org,Id,Snapshot(),Token)).ShouldSucceed().Should().BeEquivalentTo(preview);
            fixture.AssertCommand("dbo.sp_LabRequestImport_StorePreview",Org,Actor);
            fixture.Value("PreviewId").Should().Be(Id);
            ((byte[])fixture.Value("SourceSha256")).Should().Equal(Convert.FromHexString(Sha));
            fixture.Value("RowCount").Should().Be(1);
            fixture.Value("HasErrors").Should().Be(false);
        }
        var rejectedRow=Row with {Subject=null,Issues=[new("IMPORT_TEXT_REQUIRED","subject","error")]};
        var rejectedPreview=preview with {Rows=[rejectedRow],CanCommit=false};
        using(var fixture=new LabRequestSqlFixture(0,JsonSerializer.Serialize(rejectedPreview,JsonOptions)))
        {
            var repository=new LabRequestImportRepository(fixture.ConnectionFactory,NullLogger<LabRequestImportRepository>.Instance);
            (await repository.StorePreviewAsync(Actor,Org,Id,new(Sha,[rejectedRow]),Token)).ShouldSucceed().CanCommit.Should().BeFalse();
            fixture.Value("HasErrors").Should().Be(true);
        }
        var receipt=new LabRequestImportReceipt(Id,1,DateTimeOffset.UtcNow);
        using(var fixture=new LabRequestSqlFixture(0,JsonSerializer.Serialize(receipt,JsonOptions)))
        {
            var repository=new LabRequestImportRepository(fixture.ConnectionFactory,NullLogger<LabRequestImportRepository>.Instance);
            (await repository.CommitAsync(Actor,Org,Id,Token)).ShouldSucceed().Should().Be(receipt);
        }
        using(var fixture=new LabRequestSqlFixture(0,JsonSerializer.Serialize(preview with {CanCommit=false,CommittedAt=DateTimeOffset.UtcNow,CommittedCount=1},JsonOptions)))
        {
            var repository=new LabRequestImportRepository(fixture.ConnectionFactory,NullLogger<LabRequestImportRepository>.Instance);
            (await repository.StorePreviewAsync(Actor,Org,Id,Snapshot(),Token)).ShouldSucceed().CommittedCount.Should().Be(1);
        }
    }

    [Fact]
    public async Task InvalidSnapshotNeverOpensSql()
    {
        var factory=new ThrowingConnectionFactory();
        var repository=new LabRequestImportRepository(factory,NullLogger<LabRequestImportRepository>.Instance);
        foreach(var snapshot in new[]
        {
            new LabRequestImportSnapshot("invalid",[Row]),new LabRequestImportSnapshot(new string('G',64),[Row]),
            new LabRequestImportSnapshot(Sha,[]),new LabRequestImportSnapshot(Sha,Enumerable.Repeat(Row,501).ToArray()),
            new LabRequestImportSnapshot(Sha,[null!]),new LabRequestImportSnapshot(Sha,[Row with {Subject=null}])
        })
          (await repository.StorePreviewAsync(Actor,Org,Id,snapshot,Token)).ShouldFail().Code.Should().Be("LAB_IMPORT_SNAPSHOT_INVALID");
    }

    [Fact]
    public async Task InvalidOrWrongScopeSqlPayloadsFailClosed()
    {
        var invalid=new object?[]
        {
            null, "null", Preview() with {PreviewId=Guid.NewGuid()}, Preview() with {Sha256Hex=new string('B',64)},
            Preview() with {Rows=[]}, Preview() with {Rows=[Row,Row]}, Preview() with {Rows=[Row with {RowNumber=1}]},
            Preview() with {Rows=[Row with {RowNumber=3},Row]}, Preview() with {Rows=[Row with {Worksheet="First"},Row with {RowNumber=3,Worksheet="Second"}]},
            Preview() with {Rows=[Row with {Worksheet=new string('x',32)}]}, Preview() with {Rows=[Row with {Subject=new string('x',201)}]},
            Preview() with {CanCommit=false}, Preview() with {CommittedCount=1}, Preview() with {CommittedAt=DateTimeOffset.UtcNow,CommittedCount=2},
            Preview() with {Rows=[Row with {Issues=[new("bad","subject","unexpected")]}]},
        };
        foreach(var value in invalid)
        {
            var json=value is string text?text:value is null?null:JsonSerializer.Serialize(value,JsonOptions);
            using var fixture=new LabRequestSqlFixture(0,json);
            var repository=new LabRequestImportRepository(fixture.ConnectionFactory,NullLogger<LabRequestImportRepository>.Instance);
            (await repository.StorePreviewAsync(Actor,Org,Id,Snapshot(),Token)).ShouldFail();
        }
        foreach(var receipt in new[]
        {
            new LabRequestImportReceipt(Guid.NewGuid(),1,DateTimeOffset.UtcNow),new LabRequestImportReceipt(Id,0,DateTimeOffset.UtcNow),
            new LabRequestImportReceipt(Id,501,DateTimeOffset.UtcNow),new LabRequestImportReceipt(Id,1,default)
        })
        {
            using var fixture=new LabRequestSqlFixture(0,JsonSerializer.Serialize(receipt,JsonOptions));
            var repository=new LabRequestImportRepository(fixture.ConnectionFactory,NullLogger<LabRequestImportRepository>.Instance);
            (await repository.CommitAsync(Actor,Org,Id,Token)).ShouldFail();
        }
    }

    [Fact]
    public async Task OnlySuccessfulNewCommitTagsServerAuditCorrelation()
    {
        var correlation=Guid.NewGuid().ToString("N");
        var receipt=new LabRequestImportReceipt(Id,1,DateTimeOffset.UtcNow);
        using(var activity=new Activity("fresh-import").Start())
        using(var fixture=new LabRequestSqlFixture([("Status",typeof(int),0),("Payload",typeof(string),JsonSerializer.Serialize(receipt,JsonOptions)),
            ("AuditCorrelation",typeof(string),correlation)]))
        {
            var repository=new LabRequestImportRepository(fixture.ConnectionFactory,NullLogger<LabRequestImportRepository>.Instance);
            (await repository.CommitAsync(Actor,Org,Id,Token)).ShouldSucceed();
            activity.GetTagItem("lab.audit.correlation").Should().Be(correlation);
        }
        using(var activity=new Activity("replay-import").Start())
        using(var fixture=new LabRequestSqlFixture([("Status",typeof(int),0),("Payload",typeof(string),JsonSerializer.Serialize(receipt,JsonOptions)),
            ("AuditCorrelation",typeof(string),DBNull.Value)]))
        {
            var repository=new LabRequestImportRepository(fixture.ConnectionFactory,NullLogger<LabRequestImportRepository>.Instance);
            (await repository.CommitAsync(Actor,Org,Id,Token)).ShouldSucceed();
            activity.GetTagItem("lab.audit.correlation").Should().BeNull();
        }
    }

    [Fact]
    public async Task FlatCapturePreservesWholeDomainErrorAndNeverClassifiesCancellation()
    {
        var logger = new RecordingLogger<LabRequestImportRepository>();
        using (var fixture = new LabRequestSqlFixture(2, null))
        {
            var repository = new LabRequestImportRepository(fixture.ConnectionFactory, logger);
            (await repository.CommitAsync(Actor, Org, Id, Token))
                .ShouldFail().Should().Be(LabRequestErrors.Forbidden());
        }

        var cancelled = new LabRequestImportRepository(new CancellingConnectionFactory(), logger);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled.CommitAsync(Actor, Org, Id, Token));
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        caller.Cancel();
        var untouched = new Mock<IDbConnectionFactory>(MockBehavior.Strict);
        var preCancelled = new LabRequestImportRepository(untouched.Object, logger);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => preCancelled.CommitAsync(Actor, Org, Id, caller.Token));
        untouched.VerifyNoOtherCalls();
        logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task UnknownFailuresAndCorruptedJsonAreClassifiedWithoutLoggingRowContent()
    {
        var logger=new RecordingLogger<LabRequestImportRepository>();
        var repository=new LabRequestImportRepository(new ThrowingConnectionFactory(),logger);
        (await repository.CommitAsync(Actor,Org,Id,Token)).ShouldFail().Message.Should().NotContain("Salary");
        logger.Entries.Should().Contain(entry=>entry.Exception==null);
        using var fixture=new LabRequestSqlFixture(0,"{malformed-secret");
        var bad=new LabRequestImportRepository(fixture.ConnectionFactory,logger);
        (await bad.CommitAsync(Actor,Org,Id,Token)).ShouldFail().Message.Should().NotContain("malformed-secret");
        logger.Entries.Should().OnlyContain(entry=>entry.Exception==null);
    }

    [Fact]
    public async Task MaximumSnapshotAndCommitPreserveEveryRowAndRequireEntireHexHash()
    {
        var rows = Enumerable.Range(2, 500).Select(i => Row with { RowNumber = i }).ToArray();
        await AssertAcceptedSnapshot(rows);
        var receipt = new LabRequestImportReceipt(Id, 500, DateTimeOffset.UnixEpoch.AddDays(1));
        using (var fixture = new LabRequestSqlFixture(0, JsonSerializer.Serialize(receipt, JsonOptions)))
        {
            var repository = new LabRequestImportRepository(fixture.ConnectionFactory, NullLogger<LabRequestImportRepository>.Instance);
            (await repository.CommitAsync(Actor, Org, Id, Token)).ShouldSucceed().Should().Be(receipt);
        }

        await AssertRejectedSnapshot(new LabRequestImportSnapshot(new string('A', 63) + "G", [Row]));
        await AssertRejectedSnapshot(new LabRequestImportSnapshot(Sha, [..rows, Row with { RowNumber = 502 }]));
        await AssertRejectedSnapshot(new LabRequestImportSnapshot(Sha, [Row, Row with { RowNumber = 502 }]));
        await AssertRejectedSnapshot(new LabRequestImportSnapshot(Sha, [Row, Row with { RowNumber = 3, Subject = null }]));
    }

    [Fact]
    public async Task WorksheetAndTextFieldsEnforceInclusiveTemplateBoundaries()
    {
        foreach (var sheet in new[] { "A", new string('S', 31) })
            await AssertAcceptedSnapshot([Row with { Worksheet = sheet, Subject = new string('S', 200),
                Notes = new string('N', 1000), Line = new string('L', 200) }]);

        foreach (var invalid in new[] { Row with { Worksheet = "" }, Row with { Worksheet = new string('S', 32) },
            Row with { Subject = new string('S', 201) }, Row with { Notes = new string('N', 1001) }, Row with { Line = new string('L', 201) } })
            await AssertRejectedSnapshot(new LabRequestImportSnapshot(Sha, [invalid]));
    }

    [Fact]
    public async Task FeedbackIdentifiersEnforceInclusiveLengthsAndRejectMalformedMixedIssues()
    {
        foreach (var issue in new[] { new LabRequestImportIssue("X", "x", "warning"),
            new LabRequestImportIssue(new string('X', 64), new string('x', 16), "warning") })
            await AssertAcceptedSnapshot([Row with { Issues = [issue] }]);

        var valid = new LabRequestImportIssue("IMPORT_TEXT_REQUIRED", "subject", "error");
        foreach (var issue in new[] { valid with { Code = "" }, valid with { Code = new string('X', 65) },
            valid with { Field = "" }, valid with { Field = new string('x', 17) } })
            await AssertRejectedSnapshot(new LabRequestImportSnapshot(Sha, [Row with { Issues = [valid, issue] }]));
    }

    [Fact]
    public async Task CommittedPreviewCannotContainErrorsEvenWhenReceiptCountMatches()
    {
        var row = Row with { Subject = null, Issues = [new("IMPORT_TEXT_REQUIRED", "subject", "error")] };
        var malformed = Preview() with { Rows = [row], CanCommit = false, CommittedAt = DateTimeOffset.UnixEpoch.AddDays(1), CommittedCount = 1 };
        using var fixture = new LabRequestSqlFixture(0, JsonSerializer.Serialize(malformed, JsonOptions));
        var repository = new LabRequestImportRepository(fixture.ConnectionFactory, NullLogger<LabRequestImportRepository>.Instance);
        (await repository.StorePreviewAsync(Actor, Org, Id, new(Sha, [row]), Token))
            .ShouldFail().Code.Should().Be("LAB_IMPORT_SNAPSHOT_INVALID");
    }

    private static async Task AssertAcceptedSnapshot(IReadOnlyList<LabRequestImportRow> rows)
    {
        var preview = Preview() with { Rows = rows };
        using var fixture = new LabRequestSqlFixture(0, JsonSerializer.Serialize(preview, JsonOptions));
        var repository = new LabRequestImportRepository(fixture.ConnectionFactory, NullLogger<LabRequestImportRepository>.Instance);
        var result = (await repository.StorePreviewAsync(Actor, Org, Id, new(Sha, rows), Token)).ShouldSucceed();
        result.Rows.Should().BeEquivalentTo(rows);
        fixture.Value("RowCount").Should().Be(rows.Count);
    }

    private static async Task AssertRejectedSnapshot(LabRequestImportSnapshot snapshot)
    {
        var factory = new Mock<IDbConnectionFactory>(MockBehavior.Strict);
        var repository = new LabRequestImportRepository(factory.Object, NullLogger<LabRequestImportRepository>.Instance);
        (await repository.StorePreviewAsync(Actor, Org, Id, snapshot, Token)).ShouldFail().Code.Should().Be("LAB_IMPORT_SNAPSHOT_INVALID");
        factory.VerifyNoOtherCalls();
    }
}
