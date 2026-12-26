using System.Data;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Modules.Auth.Contracts;
using Modules.LabRequests.Contracts;
using Xunit;

namespace Arquitectura.Tests.Integration;

[Collection("LabRequestOutboxIsolation")]
public sealed class LabRequestSubmissionLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task SameScopedKeyReplaysExactCommittedResponseAndRollbackPermitsExplicitRetry()
    {
        var token=TestContext.Current.CancellationToken;
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("LabRequests:Outbox:Enabled", "false");
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit","1000");
            builder.UseSetting("RateLimiting:write:PermitLimit","1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit","1000");
        });
        using var a=factory.CreateClient();
        using var b=factory.CreateClient();
        var userA=await Register(a,token);
        var userB=await Register(b,token);
        var cs=Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(cs);
        await using var db=new SqlConnection(cs);
        await db.OpenAsync(token);
        long orgA=0,orgB=0;
        var trigger="TR_LabReceiptFixture_"+Guid.NewGuid().ToString("N");
        try
        {
            (orgA,var roleA)=await Seed(db,userA,token);
            (orgB,_)=await Seed(db,userB,token);
            var first=await Create(a,orgA,token);
            var other=await Create(a,orgA,token);
            var foreign=await Create(b,orgB,token);
            var id=long.Parse(first.RequestId,CultureInfo.InvariantCulture);
            var otherId=long.Parse(other.RequestId,CultureInfo.InvariantCulture);
            var foreignId=long.Parse(foreign.RequestId,CultureInfo.InvariantCulture);
            const string key="Exact._:-Key-1";

            // The procedure must fail closed if called without the required outer transaction.
            var noTx=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Submit",
                new{OrganizationId=orgA,ActorUserId=userA,RequestId=id,IdempotencyKey=key,ExpectedVersion=Convert.FromHexString(first.Version)},
                commandType:CommandType.StoredProcedure,cancellationToken:token));
            noTx.Status.Should().Be(9);
            (await Read(a,orgA,id,token)).State.Should().Be("draft");
            // A trusted SQL fixture cannot exploit SQL's padded string comparison to alias
            // an existing idempotency key. Unexpected format is a normal failure Result.
            await using(var invalidTx=(SqlTransaction)await db.BeginTransactionAsync(token))
            {
                var invalid=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Submit",
                    new{OrganizationId=orgA,ActorUserId=userA,RequestId=id,IdempotencyKey=key+" ",
                        ExpectedVersion=Convert.FromHexString(first.Version)},invalidTx,commandType:CommandType.StoredProcedure,cancellationToken:token));
                invalid.Status.Should().Be(4);
                foreach(var malformedKey in new[]{"bad/key","badé","",new string('x',129)})
                {
                    var malformed=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Submit",
                        new{OrganizationId=orgA,ActorUserId=userA,RequestId=id,IdempotencyKey=malformedKey,
                            ExpectedVersion=Convert.FromHexString(first.Version)},invalidTx,commandType:CommandType.StoredProcedure,cancellationToken:token));
                    malformed.Status.Should().Be(4);
                }
                await invalidTx.RollbackAsync(token);
            }
            await Status(Submit(a,orgA,long.MaxValue,"Unknown",first.Version,token),HttpStatusCode.NotFound,token,"LAB_REQUEST_NOT_FOUND");
            (await CountReceipts(db,orgA,userA,"Unknown",token)).Should().Be(0);

            // The compact submission receipt does not read or overwrite Notes. Revoking only
            // that independent column grant must not block an already-authorized transition.
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@orgA AND RoleId=@roleA AND PermissionCode='requests.notes.read'",
                new{orgA,roleA},cancellationToken:token));
            (await Read(a,orgA,id,token)).Notes.Should().BeNull();

            // Same scoped key and same canonical payload: both concurrent callers get exactly one
            // committed transition's response, not a reconstruction from the current row.
            var attempts=await Task.WhenAll(Submit(a,orgA,id,key,first.Version,token),
                Submit(a,orgA,id,key,first.Version.ToLowerInvariant(),token));
            string exact;
            LabRequestSubmissionDto receipt;
            try
            {
                attempts.Select(x=>x.StatusCode).Should().Equal(HttpStatusCode.OK,HttpStatusCode.OK);
                exact=await attempts[0].Content.ReadAsStringAsync(token);
                (await attempts[1].Content.ReadAsStringAsync(token)).Should().Be(exact);
                receipt=JsonSerializer.Deserialize<LabRequestSubmissionDto>(exact,new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            }
            finally
            {
                foreach(var response in attempts) response.Dispose();
            }
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions VALUES(@orgA,@roleA,'requests.notes.read')",
                new{orgA,roleA},cancellationToken:token));
            receipt.RequestId.Should().Be(first.RequestId);
            receipt.State.Should().Be("submitted");
            receipt.Version.Should().NotBe(first.Version);
            (await CountReceipts(db,orgA,userA,key,token)).Should().Be(1);
            var invalidReceipt=()=>db.ExecuteAsync(new CommandDefinition("""
                INSERT dbo.LabRequestCommandReceipts(OrganizationId,ActorUserId,Operation,IdempotencyKey,RequestId,PayloadHash,ResponseJson,CreatedAtUtc)
                VALUES(@orgA,@userA,'submit','bad/key',@id,@hash,@receipt,SYSUTCDATETIME());
                """,new{orgA,userA,id,hash=new byte[32],receipt=exact},cancellationToken:token));
            (await invalidReceipt.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(547);

            var read=await Read(a,orgA,id,token);
            read.State.Should().Be("submitted");
            read.Version.Should().Be(receipt.Version);
            read.Lines.Should().BeEquivalentTo(first.Lines);
            using(var replay=await Submit(a,orgA,id,key,first.Version,token))
            {
                replay.StatusCode.Should().Be(HttpStatusCode.OK);
                (await replay.Content.ReadAsStringAsync(token)).Should().Be(exact);
            }
            await Status(Submit(a,orgA,id,key,receipt.Version,token),HttpStatusCode.Conflict,token,"LAB_REQUEST_IDEMPOTENCY_CONFLICT");
            await Status(Submit(a,orgA,otherId,key,other.Version,token),HttpStatusCode.Conflict,token,"LAB_REQUEST_IDEMPOTENCY_CONFLICT");
            await Status(Submit(a,orgA,id,"New.Key",receipt.Version,token),HttpStatusCode.Conflict,token,"LAB_REQUEST_CONFLICT");
            (await CountReceipts(db,orgA,userA,"New.Key",token)).Should().Be(0);
            await Status(a.PutAsJsonAsync(Route(orgA,id),new SaveLabRequestBody("No post-submit edits",null,["No"],receipt.Version),token),
                HttpStatusCode.Conflict,token,"LAB_REQUEST_CONFLICT");
            await Status(Submit(a,orgB,foreignId,key,foreign.Version,token),HttpStatusCode.NotFound,token,"ORGANIZATION_NOT_FOUND");
            await Status(Submit(b,orgA,id,key,first.Version,token),HttpStatusCode.NotFound,token,"ORGANIZATION_NOT_FOUND");
            using(var foreignReceipt=await Submit(b,orgB,foreignId,key,foreign.Version,token))
                foreignReceipt.StatusCode.Should().Be(HttpStatusCode.OK);
            (await CountReceipts(db,orgB,userB,key,token)).Should().Be(1);

            // Actor scope: B now has the same organization permissions but cannot replay A's receipt.
            await db.ExecuteAsync(new CommandDefinition("""
                INSERT dbo.OrganizationMemberships VALUES(@orgA,@userB,1);
                INSERT dbo.OrganizationMembershipRoles VALUES(@orgA,@userB,@roleA);
                """,new{orgA,userB,roleA},cancellationToken:token));
            await Status(Submit(b,orgA,id,key,first.Version,token),HttpStatusCode.Conflict,token,"LAB_REQUEST_CONFLICT");
            (await CountReceipts(db,orgA,userB,key,token)).Should().Be(0);

            // Revocation and permission removal happen before lookup of a saved receipt.
            await db.ExecuteAsync(new CommandDefinition("""
                DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@orgA AND RoleId=@roleA AND PermissionCode='requests.read';
                """,new{orgA,roleA},cancellationToken:token));
            await Status(Submit(a,orgA,id,key,first.Version,token),HttpStatusCode.Forbidden,token,"ORGANIZATION_FORBIDDEN");
            await db.ExecuteAsync(new CommandDefinition("""
                INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) VALUES(@orgA,@roleA,'requests.read');
                UPDATE dbo.OrganizationMemberships SET IsActive=0 WHERE OrganizationId=@orgA AND UserId=@userA;
                """,new{orgA,roleA,userA},cancellationToken:token));
            await Status(Submit(a,orgA,id,key,first.Version,token),HttpStatusCode.NotFound,token,"ORGANIZATION_NOT_FOUND");
            await db.ExecuteAsync(new CommandDefinition(
                "UPDATE dbo.OrganizationMemberships SET IsActive=1 WHERE OrganizationId=@orgA AND UserId=@userA",
                new{orgA,userA},cancellationToken:token));

            // Force a real unexpected error after the state CAS, on insertion of the receipt.
            // Fixture-only trigger affects only this invented organization and unique key.
            var retryKey="Retry-"+Guid.NewGuid().ToString("N");
            await db.ExecuteAsync(new CommandDefinition($"""
                CREATE TRIGGER dbo.[{trigger}] ON dbo.LabRequestCommandReceipts AFTER INSERT AS
                BEGIN
                    IF EXISTS(SELECT 1 FROM inserted WHERE OrganizationId={orgA.ToString(CultureInfo.InvariantCulture)}
                        AND IdempotencyKey='{retryKey}')
                    BEGIN
                        THROW 51043, 'Lab receipt rollback fixture', 1;
                    END;
                END;
                """,cancellationToken:token));
            try
            {
                await Status(Submit(a,orgA,otherId,retryKey,other.Version,token),HttpStatusCode.InternalServerError,token,"DATABASE_ERROR");
            }
            finally
            {
                await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER IF EXISTS dbo.[{trigger}]",cancellationToken:token));
            }
            (await Read(a,orgA,otherId,token)).Should().BeEquivalentTo(other);
            (await CountReceipts(db,orgA,userA,retryKey,token)).Should().Be(0);

            using(var retry=await Submit(a,orgA,otherId,retryKey,other.Version,token))
            {
                retry.StatusCode.Should().Be(HttpStatusCode.OK);
                var retried=(await retry.Content.ReadFromJsonAsync<LabRequestSubmissionDto>(token))!;
                retried.State.Should().Be("submitted");
                retried.Version.Should().NotBe(other.Version);
            }
            (await CountReceipts(db,orgA,userA,retryKey,token)).Should().Be(1);
            using(var caseDistinct=await Submit(a,orgA,otherId,retryKey.ToUpperInvariant(),other.Version,token))
            {
                caseDistinct.StatusCode.Should().Be(HttpStatusCode.Conflict);
                (await caseDistinct.Content.ReadAsStringAsync(token)).Should().Contain("LAB_REQUEST_CONFLICT");
            }
        }
        finally
        {
            await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER IF EXISTS dbo.[{trigger}]",cancellationToken:token));
            foreach(var org in new[]{orgA,orgB}.Where(x=>x>0))
                await db.ExecuteAsync(new CommandDefinition("""
                    DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationNotifications WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId=@org;
                    DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId=@org;
                    DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId=@org;
                    DELETE dbo.LabRequestAudit WHERE OrganizationId=@org;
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

    private sealed record SqlStatus(int Status,string? Payload);

    private static string Route(long org,long? id=null)=>$"/api/organizations/{org}/lab-requests"+(id is null?"":$"/{id}");

    private static async Task<HttpResponseMessage> Submit(HttpClient client,long org,long id,string key,string version,CancellationToken token)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,Route(org,id)+"/submit")
            {Content=JsonContent.Create(new SubmitLabRequestBody(version))};
        request.Headers.Add("Idempotency-Key",key);
        return await client.SendAsync(request,token);
    }

    private static async Task<LabRequestDto> Create(HttpClient client,long org,CancellationToken token)
    {
        using var response=await client.PostAsJsonAsync(Route(org),new SaveLabRequestBody("Neutral fixture",null,["Line"]),token);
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
            new RegisterRequest($"submission-fixture-{Guid.NewGuid():N}@example.invalid",Guid.NewGuid().ToString("N")+"Aa1!","Submission","Fixture"),token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth=(await response.Content.ReadFromJsonAsync<AuthResponse>(token))!;
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",auth.AccessToken);
        return auth.User.Id;
    }

    private static async Task<(long Organization,long Role)> Seed(SqlConnection db,int user,CancellationToken token)
    {
        var org=await db.QuerySingleAsync<long>(new CommandDefinition(
            "INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)",new{name=$"Submission fixture {Guid.NewGuid():N}"},cancellationToken:token));
        var role=await db.QuerySingleAsync<long>(new CommandDefinition(
            "INSERT dbo.OrganizationRoles(OrganizationId,Name) OUTPUT INSERTED.RoleId VALUES(@org,'Fixture role')",new{org},cancellationToken:token));
        await db.ExecuteAsync(new CommandDefinition("""
            INSERT dbo.OrganizationMemberships VALUES(@org,@user,1);
            INSERT dbo.OrganizationMembershipRoles VALUES(@org,@user,@role);
            INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
            VALUES(@org,@role,'requests.read'),(@org,@role,'requests.write'),(@org,@role,'requests.notes.read');
            """,new{org,user,role},cancellationToken:token));
        return(org,role);
    }

    private static Task<int> CountReceipts(SqlConnection db,long org,int user,string key,CancellationToken token)=>
        db.QuerySingleAsync<int>(new CommandDefinition("""
            SELECT COUNT(*) FROM dbo.LabRequestCommandReceipts WHERE OrganizationId=@org AND ActorUserId=@user
            AND Operation='submit' AND IdempotencyKey=@key;
            """,new{org,user,key},cancellationToken:token));

    private static async Task Status(Task<HttpResponseMessage> task,HttpStatusCode status,CancellationToken token,string code)
    {
        using var response=await task;
        var body=await response.Content.ReadAsStringAsync(token);
        response.StatusCode.Should().Be(status,body);
        body.Should().Contain(code);
    }
}
