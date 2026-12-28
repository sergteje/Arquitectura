using System.Diagnostics;
using BuildingBlocks.Infrastructure.Jobs;
using System.Data;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BuildingBlocks.Abstractions.Jobs;
using Dapper;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.Auth.Contracts;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Infrastructure.Jobs;
using Modules.LabRequests.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Integration;

// The outbox is a global internal worker queue. Keep each real fixture's claims isolated
// from other lab request mutations and periodic workers in the same disposable database.
[CollectionDefinition("LabRequestOutboxIsolation", DisableParallelization = true)]
public sealed class LabRequestOutboxIsolationCollection { }

[Collection("LabRequestOutboxIsolation")]
public sealed class LabRequestOutboxLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task MutationsAtomicallyAuditAndEnqueueThenRecoverCrashDuplicateAndExhaustedDelivery()
    {
        var token=TestContext.Current.CancellationToken;
        using var traceProbe=new OutboxTraceProbe();
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("LabRequests:Outbox:Enabled","false");
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit","1000");
            builder.UseSetting("RateLimiting:write:PermitLimit","1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit","1000");
        });
        using var owner=factory.CreateClient();
        using var actor=factory.CreateClient();
        var ownerId=await Register(owner,token);
        var actorId=await Register(actor,token);
        var cs=Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(cs);
        await using var db=new SqlConnection(cs);
        await db.OpenAsync(token);
        long org=0;
        var trigger="TR_LabOutboxFixture_"+Guid.NewGuid().ToString("N");
        try
        {
            org=await Seed(db,ownerId,actorId,token);
            const string privateMarker="fixture-private-subject-note-and-line";
            owner.DefaultRequestHeaders.Add("X-Correlation-Id","fixture-untrusted-correlation-text");
            const string untrustedTrace="1234567890abcdef1234567890abcdef";
            owner.DefaultRequestHeaders.TryAddWithoutValidation("traceparent",$"00-{untrustedTrace}-1234567890abcdef-01");
            var first=await Create(owner,org,new(privateMarker,privateMarker,[privateMarker]),token);
            var requestId=long.Parse(first.RequestId,CultureInfo.InvariantCulture);
            var callerUpdate=OutboxTraceProbe.ResetClientOrigin(actor);
            using(var changed=await actor.PutAsJsonAsync(Route(org,requestId),new SaveLabRequestBody(privateMarker+" changed",
                privateMarker,[privateMarker,"Second"],first.Version),token))
                changed.StatusCode.Should().Be(HttpStatusCode.OK);
            var current=await Read(owner,org,requestId,token);
            var submissionKey="audit-"+Guid.NewGuid().ToString("N");
            var callerSubmit=OutboxTraceProbe.ResetClientOrigin(actor);
            using(var submitted=await Submit(actor,org,requestId,submissionKey,current.Version,token))
                submitted.StatusCode.Should().Be(HttpStatusCode.OK);
            var callerReplay=OutboxTraceProbe.ResetClientOrigin(actor);
            using(var replay=await Submit(actor,org,requestId,submissionKey,current.Version,token))
                replay.StatusCode.Should().Be(HttpStatusCode.OK);

            var audit=(await db.QueryAsync<AuditRow>(new CommandDefinition("""
                SELECT EventId,ActorUserId,EntityType,ChangeType,PreviousState,CurrentState,
                    PreviousVersion,CurrentVersion,PreviousLineCount,CurrentLineCount,CorrelationId
                FROM dbo.LabRequestAudit WHERE OrganizationId=@org AND RequestId=@requestId ORDER BY AuditId;
                """,new{org,requestId},cancellationToken:token))).ToList();
            audit.Select(x=>x.ChangeType).Should().Equal("created","updated","submitted");
            audit.Select(x=>x.ActorUserId).Should().Equal(ownerId,actorId,actorId);
            audit.Select(x=>x.EntityType).Should().OnlyContain(x=>x=="lab-request");
            audit.Select(x=>x.EventId).Should().OnlyHaveUniqueItems();
            audit.Select(x=>x.PreviousLineCount).Should().Equal(0,1,2);
            audit.Select(x=>x.CurrentLineCount).Should().Equal(1,2,2);
            audit[0].PreviousState.Should().BeNull();
            audit[2].CurrentState.Should().Be("submitted");
            Convert.ToHexString(audit[0].CurrentVersion).Should().Be(first.Version);
            Convert.ToHexString(audit[1].CurrentVersion).Should().Be(current.Version);
            Convert.ToHexString(audit[2].PreviousVersion!).Should().Be(current.Version);
            foreach(var row in audit) row.CorrelationId.Should().MatchRegex("^[a-fA-F0-9]{32}$");
            var safeAudit=await db.QuerySingleAsync<string>(new CommandDefinition("""
                SELECT (SELECT * FROM dbo.LabRequestAudit WHERE OrganizationId=@org FOR JSON PATH);
                """,new{org},cancellationToken:token));
            safeAudit.Should().NotContain(privateMarker).And.NotContain("fixture-untrusted-correlation-text").And.NotContain(untrustedTrace);
            audit.Select(x=>x.CorrelationId).Should().OnlyHaveUniqueItems();
            var origins=(await db.QueryAsync<string?>(new CommandDefinition("""
                SELECT o.TraceParent FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
                WHERE a.OrganizationId=@org AND a.RequestId=@requestId ORDER BY a.AuditId
                """,new{org,requestId},cancellationToken:token))).ToArray();
            origins.Should().HaveCount(3).And.OnlyContain(origin=>traceProbe.IsObservedServer(origin));
            origins[0].Should().StartWith("00-"+untrustedTrace+"-").And.NotBe($"00-{untrustedTrace}-1234567890abcdef-01");
            origins[1].Should().StartWith(callerUpdate[..36]).And.NotBe(callerUpdate);
            origins[2].Should().StartWith(callerSubmit[..36]).And.NotBe(callerSubmit).And.NotStartWith(callerReplay[..36]);
            // SQL's private telemetry output is the original persisted event correlation,
            // never the candidate generated for the latest replay.
            await using(var replayTx=(SqlTransaction)await db.BeginTransactionAsync(token))
            {
                var candidate=Guid.NewGuid().ToString("N");
                var replayParameters=new DynamicParameters(new{OrganizationId=org,ActorUserId=actorId,
                    RequestId=requestId,IdempotencyKey=submissionKey,ExpectedVersion=Convert.FromHexString(current.Version),CorrelationId=candidate,TraceParent=callerReplay});
                replayParameters.Add("EffectiveCorrelationId",dbType:DbType.AnsiString,direction:ParameterDirection.Output,size:32);
                var sqlReplay=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Submit",
                    replayParameters,replayTx,commandType:CommandType.StoredProcedure,cancellationToken:token));
                sqlReplay.Status.Should().Be(0);
                replayParameters.Get<string>("EffectiveCorrelationId").Should().Be(audit[2].CorrelationId).And.NotBe(candidate);
                await replayTx.CommitAsync(token);
            }
            var pending=await db.QuerySingleAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
                WHERE a.OrganizationId=@org AND o.State='pending' AND o.RecipientUserId=@ownerId;
                """,new{org,ownerId},cancellationToken:token));
            pending.Should().Be(3,"a replay does not add another event, and each recipient derives from the persisted owner");
            (await db.QuerySingleAsync<string>(new CommandDefinition("SELECT TraceParent FROM dbo.LabRequestOutbox WHERE EventId=@id",
                new{id=audit[2].EventId},cancellationToken:token))).Should().Be(origins[2]);

            // Failure in outbox insertion occurs after the functional header/lines and audit write.
            // Rollback must leave no orphan audit/outbox rows and no new request identity.
            await db.ExecuteAsync(new CommandDefinition($"""
                CREATE TRIGGER dbo.[{trigger}] ON dbo.LabRequestOutbox AFTER INSERT AS
                BEGIN
                    IF EXISTS(SELECT 1 FROM inserted i JOIN dbo.LabRequestAudit a ON a.EventId=i.EventId
                        WHERE a.OrganizationId={org.ToString(CultureInfo.InvariantCulture)})
                    BEGIN
                        THROW 51044, 'Lab outbox rollback fixture', 1;
                    END;
                END;
                """,cancellationToken:token));
            try
            {
                using var failed=await owner.PostAsJsonAsync(Route(org),new SaveLabRequestBody("Rollback",null,["Line"]),token);
                failed.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
                (await failed.Content.ReadAsStringAsync(token)).Should().Contain("DATABASE_ERROR");
            }
            finally
            {
                await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER IF EXISTS dbo.[{trigger}]",cancellationToken:token));
            }
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequests WHERE OrganizationId=@org",new{org},cancellationToken:token)))
                .Should().Be(1);
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequestAudit WHERE OrganizationId=@org",new{org},cancellationToken:token)))
                .Should().Be(3);

            // Simulate process failure after commit and before publish: new scopes see durable pending rows.
            await using var scope=factory.Services.CreateAsyncScope();
            var outbox=scope.ServiceProvider.GetRequiredService<ILabRequestOutboxRepository>();
            var receipt=scope.ServiceProvider.GetServices<ILabRequestOutboxConsumer>().Single(x=>x.Name==LabRequestLocalReceiptConsumer.ConsumerName);
            var firstClaim=(await outbox.ClaimAsync(1,120,token)).ShouldSucceed().Single();
            firstClaim.OrganizationId.Should().Be(org);
            firstClaim.RecipientUserId.Should().Be(ownerId);
            firstClaim.AttemptCount.Should().Be(1);
            firstClaim.TraceParent.Should().Be(origins[0]);
            // Completion before the idempotent receiver effect is forbidden.
            (await outbox.CompleteAsync(firstClaim.EventId,firstClaim.LeaseId,token)).ShouldSucceed().Should().BeFalse();
            (await receipt.ConsumeAsync(firstClaim,token)).IsSuccess.Should().BeTrue();
            (await receipt.ConsumeAsync(firstClaim,token)).IsSuccess.Should().BeTrue();

            // Crash after receiver commit, before ack. Expire this lease via trusted fixture SQL,
            // then a replacement worker must reclaim the same event with a distinct lease token.
            // The old worker's ACK waits behind a row lock. While it waits, the lease expires.
            // A pre-lock timestamp would incorrectly allow the ACK; wait on SQL's observed blocker,
            // not an assumed sleep or process scheduling order.
            await using(var waiter=new SqlConnection(cs))
            {
                await waiter.OpenAsync(token);
                var waiterId=await waiter.QuerySingleAsync<int>(new CommandDefinition("SELECT @@SPID",cancellationToken:token));
                await using var held=(SqlTransaction)await db.BeginTransactionAsync(token);
                var blockerId=await db.QuerySingleAsync<int>(new CommandDefinition("SELECT @@SPID",transaction:held,cancellationToken:token));
                await db.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.LabRequestOutbox SET LeaseUntilUtc=LeaseUntilUtc WHERE EventId=@id
                    """,new{id=firstClaim.EventId},held,cancellationToken:token));
                var blockedAck=waiter.QuerySingleAsync<bool>(new CommandDefinition("dbo.sp_LabRequestOutbox_Complete",
                    new{firstClaim.EventId,firstClaim.LeaseId},commandType:CommandType.StoredProcedure,cancellationToken:token));
                var deadline=System.Diagnostics.Stopwatch.StartNew();
                while(true)
                {
                    var waiting=await db.QuerySingleAsync<int>(new CommandDefinition("""
                        SELECT COUNT(*) FROM sys.dm_exec_requests
                        WHERE session_id=@waiterId AND blocking_session_id=@blockerId
                        """,new{waiterId,blockerId},held,cancellationToken:token));
                    if(waiting==1)break;
                    deadline.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10),"the ACK must be blocked by the fixture's live row lock");
                    await Task.Delay(TimeSpan.FromMilliseconds(25),token);
                }
                await db.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.LabRequestOutbox SET LeaseUntilUtc=DATEADD(MICROSECOND,-100,SYSUTCDATETIME()) WHERE EventId=@id
                    """,new{id=firstClaim.EventId},held,cancellationToken:token));
                await held.CommitAsync(token);
                (await blockedAck).Should().BeFalse();
            }
            await using var restarted=factory.Services.CreateAsyncScope();
            var recoveredRepo=restarted.ServiceProvider.GetRequiredService<ILabRequestOutboxRepository>();
            var recoveredReceipt=restarted.ServiceProvider.GetServices<ILabRequestOutboxConsumer>().Single(x=>x.Name==LabRequestLocalReceiptConsumer.ConsumerName);
            var recovered=(await recoveredRepo.ClaimAsync(1,120,token)).ShouldSucceed().Single();
            recovered.EventId.Should().Be(firstClaim.EventId);
            recovered.LeaseId.Should().NotBe(firstClaim.LeaseId);
            recovered.AttemptCount.Should().Be(2);
            recovered.TraceParent.Should().Be(firstClaim.TraceParent);
            (await recoveredRepo.RecordReceiptAsync(firstClaim.EventId,firstClaim.LeaseId,token)).ShouldSucceed().Should().BeFalse();
            (await recoveredRepo.CompleteAsync(firstClaim.EventId,firstClaim.LeaseId,token)).ShouldSucceed().Should().BeFalse();
            (await recoveredRepo.FailAsync(firstClaim.EventId,firstClaim.LeaseId,token)).ShouldSucceed().Should().BeFalse();
            (await recoveredReceipt.ConsumeAsync(recovered,token)).IsSuccess.Should().BeTrue();
            (await recoveredRepo.CompleteAsync(recovered.EventId,recovered.LeaseId,token)).ShouldSucceed().Should().BeTrue();
            (await db.QuerySingleAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM dbo.LabRequestOutboxReceipts WHERE EventId=@id",new{id=recovered.EventId},cancellationToken:token)))
                .Should().Be(1);

            // Reserve remaining two, finish one and fail one; retries honor bounded backoff.
            var remaining=(await recoveredRepo.ClaimAsync(20,120,token)).ShouldSucceed();
            remaining.Should().HaveCount(2);
            var exhausted=remaining[0];
            var completed=remaining[1];
            (await recoveredReceipt.ConsumeAsync(completed,token)).IsSuccess.Should().BeTrue();
            (await recoveredRepo.CompleteAsync(completed.EventId,completed.LeaseId,token)).ShouldSucceed().Should().BeTrue();
            for(var attempt=1;attempt<=5;attempt++)
            {
                exhausted.AttemptCount.Should().Be(attempt);
                (await recoveredRepo.FailAsync(exhausted.EventId,exhausted.LeaseId,token)).ShouldSucceed().Should().BeTrue();
                var status=await db.QuerySingleAsync<OutboxStatus>(new CommandDefinition("""
                    SELECT State,LastErrorCode,AttemptCount,NextAttemptUtc FROM dbo.LabRequestOutbox WHERE EventId=@id
                    """,new{id=exhausted.EventId},cancellationToken:token));
                status.AttemptCount.Should().Be(attempt);
                status.LastErrorCode.Should().Be("OUTBOX_CONSUMER_FAILED");
                if(attempt==5)
                {
                    status.State.Should().Be("dead");
                    break;
                }
                status.State.Should().Be("pending");
                status.NextAttemptUtc.Should().BeAfter(DateTime.UtcNow);
                (await recoveredRepo.ClaimAsync(20,120,token)).ShouldSucceed().Should().BeEmpty();
                await db.ExecuteAsync(new CommandDefinition(
                    "UPDATE dbo.LabRequestOutbox SET NextAttemptUtc=DATEADD(SECOND,-1,SYSUTCDATETIME()) WHERE EventId=@id",
                    new{id=exhausted.EventId},cancellationToken:token));
                var retry=(await recoveredRepo.ClaimAsync(1,120,token)).ShouldSucceed().Single();
                retry.EventId.Should().Be(exhausted.EventId);
                retry.LeaseId.Should().NotBe(exhausted.LeaseId);
                retry.TraceParent.Should().Be(exhausted.TraceParent);
                exhausted=retry;
            }
            (await recoveredRepo.ClaimAsync(20,120,token)).ShouldSucceed().Should().BeEmpty();

            // A crash on the last attempt also leads to dead-letter, not an eternal expired lease.
            var crashRequest=await Create(owner,org,new("Crash fixture",null,["Line"]),token);
            var crashId=long.Parse(crashRequest.RequestId,CultureInfo.InvariantCulture);
            Guid stable=Guid.Empty;
            for(var attempt=1;attempt<=5;attempt++)
            {
                var claim=(await recoveredRepo.ClaimAsync(1,120,token)).ShouldSucceed().Single();
                claim.RequestId.Should().Be(crashId);
                claim.AttemptCount.Should().Be(attempt);
                if(attempt==1)stable=claim.EventId;
                else claim.EventId.Should().Be(stable);
                await db.ExecuteAsync(new CommandDefinition(
                    "UPDATE dbo.LabRequestOutbox SET LeaseUntilUtc=DATEADD(SECOND,-1,SYSUTCDATETIME()) WHERE EventId=@id",
                    new{id=stable},cancellationToken:token));
            }
            (await recoveredRepo.ClaimAsync(1,120,token)).ShouldSucceed().Should().BeEmpty();
            var crashState=await db.QuerySingleAsync<OutboxStatus>(new CommandDefinition("""
                SELECT State,LastErrorCode,AttemptCount,NextAttemptUtc FROM dbo.LabRequestOutbox WHERE EventId=@id
                """,new{id=stable},cancellationToken:token));
            crashState.State.Should().Be("dead");
            crashState.AttemptCount.Should().Be(5);
            crashState.LastErrorCode.Should().Be("OUTBOX_ATTEMPTS_EXHAUSTED");

            // Exercise the configured actual worker pass. An independent committed event is claimed,
            // local receipt recorded and acked only after its registered receiver succeeds.
            var workerCaller=OutboxTraceProbe.ResetClientOrigin(owner);
            var another=await Create(owner,org,new("Worker fixture",null,["Line"]),token);
            var anotherId=long.Parse(another.RequestId,CultureInfo.InvariantCulture);
            using var worker=new LabRequestOutboxWorker(factory.Services.GetRequiredService<IServiceScopeFactory>(),
                TimeProvider.System,NullLogger<LabRequestOutboxWorker>.Instance);
            var workerOrigin=await db.QuerySingleAsync<string>(new CommandDefinition("""
                SELECT o.TraceParent FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
                WHERE a.OrganizationId=@org AND a.RequestId=@anotherId
                """,new{org,anotherId},cancellationToken:token));
            workerOrigin.Should().StartWith(workerCaller[..36]).And.NotBe(workerCaller);
            traceProbe.IsObservedServer(workerOrigin).Should().BeTrue();
            var workerSpans=new List<Activity>();
            using var workerListener=new ActivityListener
            {
                ShouldListenTo=source=>source.Name==DurableJobTrace.SourceName,
                Sample=(ref ActivityCreationOptions<ActivityContext> _)=>ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped=workerSpans.Add
            };
            ActivitySource.AddActivityListener(workerListener);
            (await worker.DispatchAsync(token)).IsSuccess.Should().BeTrue();
            var workerSpan=workerSpans.Should().ContainSingle().Subject;
            workerSpan.ParentId.Should().BeNull();
            var workerLink=workerSpan.Links.Should().ContainSingle().Subject;
            workerLink.Context.TraceId.ToHexString().Should().Be(workerOrigin.Substring(3,32));
            workerLink.Context.SpanId.ToHexString().Should().Be(workerOrigin.Substring(36,16));
            var workerState=await db.QuerySingleAsync<string>(new CommandDefinition("""
                SELECT o.State FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
                WHERE a.OrganizationId=@org AND a.RequestId=@anotherId
                """,new{org,anotherId},cancellationToken:token));
            workerState.Should().Be("completed");

            // Internal no-trace/legacy or malformed metadata is optional, never a business failure.
            foreach(var badOrigin in new string?[]{null,workerOrigin+"extra",workerOrigin[..54]+" ",
                "00-00000000000000000000000000000000-1234567890abcdef-01",
                "00-1234567890abcdef1234567890abcdef-0000000000000000-01",
                "00-1234567890ABCDEF1234567890abcdef-1234567890abcdef-01"})
            {
                var response=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Save",
                    new{OrganizationId=org,ActorUserId=ownerId,Subject="Trace normalization fixture",
                        Notes=(string?)null,LinesJson="""["Line"]""",TraceParent=badOrigin},
                    commandType:CommandType.StoredProcedure,cancellationToken:token));
                response.Status.Should().Be(0);
            }
            var invalidClaims=(await recoveredRepo.ClaimAsync(20,120,token)).ShouldSucceed();
            invalidClaims.Should().HaveCount(6).And.OnlyContain(item=>item.TraceParent==null);
            foreach(var invalid in invalidClaims)
            {
                (await recoveredReceipt.ConsumeAsync(invalid,token)).ShouldSucceed();
                (await recoveredRepo.CompleteAsync(invalid.EventId,invalid.LeaseId,token)).ShouldSucceed().Should().BeTrue();
            }
        }
        finally
        {
            await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER IF EXISTS dbo.[{trigger}]",cancellationToken:token));
            if(org>0)
                await db.ExecuteAsync(new CommandDefinition("""
                    DELETE dbo.OrganizationNotifications WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId=@org;
                    DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId=@org;
                    DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId=@org;
                    DELETE dbo.LabRequestAudit WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestLines WHERE OrganizationId=@org;
                    DELETE dbo.LabRequests WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRbacAudit WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMemberships WHERE OrganizationId=@org;
                    DELETE dbo.Organizations WHERE Id=@org;
                    """,new{org},cancellationToken:token));
        }
    }

    private sealed record AuditRow(Guid EventId,int ActorUserId,string EntityType,string ChangeType,string? PreviousState,
        string CurrentState,byte[]? PreviousVersion,byte[] CurrentVersion,int PreviousLineCount,int CurrentLineCount,string CorrelationId);
    private sealed record SqlStatus(int Status,string? Payload);
    private sealed record OutboxStatus(string State,string? LastErrorCode,int AttemptCount,DateTime NextAttemptUtc);

    private static string Route(long org,long? id=null)=>$"/api/organizations/{org}/lab-requests"+(id is null?"":$"/{id}");

    private static async Task<HttpResponseMessage> Submit(HttpClient client,long org,long id,string key,string version,CancellationToken token)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,Route(org,id)+"/submit")
            {Content=JsonContent.Create(new SubmitLabRequestBody(version))};
        request.Headers.Add("Idempotency-Key",key);
        return await client.SendAsync(request,token);
    }

    private static async Task<LabRequestDto> Create(HttpClient client,long org,SaveLabRequestBody body,CancellationToken token)
    {
        using var response=await client.PostAsJsonAsync(Route(org),body,token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return(await response.Content.ReadFromJsonAsync<LabRequestDto>(token))!;
    }

    private static async Task<LabRequestDto> Read(HttpClient client,long org,long id,CancellationToken token)
    {
        using var response=await client.GetAsync(Route(org,id),token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return(await response.Content.ReadFromJsonAsync<LabRequestDto>(token))!;
    }

    private static async Task<int> Register(HttpClient client,CancellationToken token)
    {
        using var response=await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"outbox-fixture-{Guid.NewGuid():N}@example.invalid",Guid.NewGuid().ToString("N")+"Aa1!","Outbox","Fixture"),token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth=(await response.Content.ReadFromJsonAsync<AuthResponse>(token))!;
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",auth.AccessToken);
        return auth.User.Id;
    }

    private static async Task<long> Seed(SqlConnection db,int owner,int actor,CancellationToken token)
    {
        var org=await db.QuerySingleAsync<long>(new CommandDefinition(
            "INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)",new{name=$"Outbox fixture {Guid.NewGuid():N}"},cancellationToken:token));
        var role=await db.QuerySingleAsync<long>(new CommandDefinition(
            "INSERT dbo.OrganizationRoles(OrganizationId,Name) OUTPUT INSERTED.RoleId VALUES(@org,'Fixture role')",new{org},cancellationToken:token));
        await db.ExecuteAsync(new CommandDefinition("""
            INSERT dbo.OrganizationMemberships VALUES(@org,@owner,1),(@org,@actor,1);
            INSERT dbo.OrganizationMembershipRoles VALUES(@org,@owner,@role),(@org,@actor,@role);
            INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
            VALUES(@org,@role,'requests.read'),(@org,@role,'requests.write'),(@org,@role,'requests.notes.read');
            """,new{org,owner,actor,role},cancellationToken:token));
        return org;
    }
}
