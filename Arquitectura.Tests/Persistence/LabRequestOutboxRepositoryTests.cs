using BuildingBlocks.Abstractions.Jobs;
using FluentAssertions;
using Modules.LabRequests.Infrastructure.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class LabRequestOutboxRepositoryTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("00-1234567890abcdef1234567890abcdef-1234567890abcdef-01")]
    public async Task ClaimsTypedMetadataAndSettlesWithExactEventAndLease(string? traceParent)
    {
        var token=TestContext.Current.CancellationToken;
        var id=Guid.NewGuid();
        var lease=Guid.NewGuid();
        var now=DateTimeOffset.UtcNow;
        using(var fixture=new LabRequestSqlFixture([
            ("EventId",typeof(Guid),id),("OrganizationId",typeof(long),9007199254740993L),
            ("ActorUserId",typeof(int),42),("RecipientUserId",typeof(int),43),("RequestId",typeof(long),9007199254741001L),
            ("EventType",typeof(string),"lab-request.submitted"),("State",typeof(string),"submitted"),
            ("OccurredAtUtc",typeof(DateTimeOffset),now),("CorrelationId",typeof(string),Guid.NewGuid().ToString("N")),
            ("LeaseId",typeof(Guid),lease),("LeaseUntilUtc",typeof(DateTimeOffset),now.AddMinutes(2)),("AttemptCount",typeof(int),2),("TraceParent",typeof(string),(object?)traceParent ?? DBNull.Value)]))
        {
            var repository=new LabRequestOutboxRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestOutboxRepository>());
            var item=(await repository.ClaimAsync(20,120,token)).ShouldSucceed().Single();
            item.EventId.Should().Be(id);
            item.LeaseId.Should().Be(lease);
            item.OrganizationId.Should().Be(9007199254740993L);
            item.RecipientUserId.Should().Be(43);
            item.TraceParent.Should().Be(traceParent);
            item.RequestId.Should().Be(9007199254741001L);
            fixture.Value("BatchSize").Should().Be(20);
            fixture.Value("LeaseSeconds").Should().Be(120);
            fixture.AssertProcedure("dbo.sp_LabRequestOutbox_Claim");
            fixture.OpenTokens.Should().Equal(token);
        }
        foreach(var success in new[]{true,false})
        {
            foreach(var operation in new[]{"receipt","complete","fail"})
            {
                using var fixture=new LabRequestSqlFixture([("Owned",typeof(bool),success)]);
                var repo=new LabRequestOutboxRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestOutboxRepository>());
                var result=operation switch
                {
                    "receipt"=>await repo.RecordReceiptAsync(id,lease,token),
                    "complete"=>await repo.CompleteAsync(id,lease,token),
                    _=>await repo.FailAsync(id,lease,token)
                };
                result.ShouldSucceed().Should().Be(success);
                fixture.Value("EventId").Should().Be(id);
                fixture.Value("LeaseId").Should().Be(lease);
                fixture.AssertProcedure(operation switch
                {
                    "receipt" => "dbo.sp_LabRequestOutbox_RecordReceipt",
                    "complete" => "dbo.sp_LabRequestOutbox_Complete",
                    _ => "dbo.sp_LabRequestOutbox_Fail"
                });
                fixture.OpenTokens.Should().Equal(token);
            }
        }
    }

    [Fact]
    public async Task ClaimBoundsAreInclusiveAndPreserveExactSqlParameters()
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var (batch, seconds) in new[] { (1, 10), (50, 120) })
        {
            var now = new DateTimeOffset(2040, 2, 29, 0, 0, 0, TimeSpan.Zero);
            using var fixture = new LabRequestSqlFixture([
                ("EventId", typeof(Guid), Guid.NewGuid()), ("OrganizationId", typeof(long), 101L),
                ("ActorUserId", typeof(int), 42), ("RecipientUserId", typeof(int), 43), ("RequestId", typeof(long), 7L),
                ("EventType", typeof(string), "lab-request.submitted"), ("State", typeof(string), "submitted"),
                ("OccurredAtUtc", typeof(DateTimeOffset), now), ("CorrelationId", typeof(string), Guid.NewGuid().ToString("N")),
                ("LeaseId", typeof(Guid), Guid.NewGuid()), ("LeaseUntilUtc", typeof(DateTimeOffset), now.AddSeconds(seconds)),
                ("AttemptCount", typeof(int), 1), ("TraceParent", typeof(string), DBNull.Value)]);
            var repository = new LabRequestOutboxRepository(fixture.ConnectionFactory, new RecordingLogger<LabRequestOutboxRepository>());
            (await repository.ClaimAsync(batch, seconds, token)).ShouldSucceed().Should().ContainSingle();
            fixture.AssertProcedure("dbo.sp_LabRequestOutbox_Claim");
            fixture.Value("BatchSize").Should().Be(batch);
            fixture.Value("LeaseSeconds").Should().Be(seconds);
            fixture.OpenTokens.Should().Equal(token);
        }
        var logger = new RecordingLogger<LabRequestOutboxRepository>();
        var rejected = new LabRequestOutboxRepository(new ThrowingConnectionFactory(), logger);
        foreach (var (batch, seconds) in new[] { (0, 10), (51, 120), (1, 9), (50, 121) })
            (await rejected.ClaimAsync(batch, seconds, token)).ShouldFail().Code.Should().Be("LAB_OUTBOX_INVALID");
        logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task BoundsAndInfrastructureFailuresCannotBecomeClaimsOrReceipts()
    {
        var token=TestContext.Current.CancellationToken;
        var logger=new RecordingLogger<LabRequestOutboxRepository>();
        var repository=new LabRequestOutboxRepository(new ThrowingConnectionFactory(),logger);
        (await repository.ClaimAsync(0,120,token)).ShouldFail().Code.Should().Be("LAB_OUTBOX_INVALID");
        (await repository.ClaimAsync(20,121,token)).ShouldFail().Code.Should().Be("LAB_OUTBOX_INVALID");
        logger.Entries.Should().BeEmpty();
        (await repository.ClaimAsync(20,120,token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        (await repository.RecordReceiptAsync(Guid.NewGuid(),Guid.NewGuid(),token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        (await repository.CompleteAsync(Guid.NewGuid(),Guid.NewGuid(),token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        (await repository.FailAsync(Guid.NewGuid(),Guid.NewGuid(),token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        logger.Entries.Should().HaveCount(4);

        var cancelledLogger=new RecordingLogger<LabRequestOutboxRepository>();
        var cancelled=new LabRequestOutboxRepository(new CancellingConnectionFactory(),cancelledLogger);
        var operation=()=>cancelled.ClaimAsync(20,120,token);
        await operation.Should().ThrowAsync<OperationCanceledException>();
        cancelledLogger.Entries.Should().BeEmpty();
    }
}
