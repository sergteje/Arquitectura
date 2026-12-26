using System.Data;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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
public sealed class LabRequestLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task RealSqlAndHttpEnforceOrganizationPermissionsCompareAndSwapAndRollback()
    {
        var token = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("LabRequests:Outbox:Enabled", "false");
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:write:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var a = factory.CreateClient();
        using var b = factory.CreateClient();
        using var anonymous = factory.CreateClient();
        var userA = await Register(a, token);
        var userB = await Register(b, token);

        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(cs);
        await using var db = new SqlConnection(cs);
        await db.OpenAsync(token);
        long orgA=0,orgB=0;
        var trigger = "TR_LabRequestFixture_" + Guid.NewGuid().ToString("N");
        try
        {
            (orgA, var roleA) = await SeedOrganization(db,userA,token);
            (orgB, _) = await SeedOrganization(db,userB,token);
            await Status(anonymous.GetAsync(Route(orgA),token),HttpStatusCode.Unauthorized,token);
            await Status(a.GetAsync(Route(orgB),token),HttpStatusCode.NotFound,token,"ORGANIZATION_NOT_FOUND");
            await Status(a.GetAsync(Route(0),token),HttpStatusCode.BadRequest,token);
            (await List(a,orgA,token)).Items.Should().BeEmpty();

            var first=await Save(a,orgA,new("Request A",null,["First","Second"]),token);
            var second=await Save(b,orgB,new("Request B","Note",["Other"]),token);
            var idA=long.Parse(first.RequestId,CultureInfo.InvariantCulture);
            var idB=long.Parse(second.RequestId,CultureInfo.InvariantCulture);
            first.OrganizationId.Should().Be(orgA.ToString(CultureInfo.InvariantCulture));
            first.State.Should().Be("draft");
            first.Version.Should().MatchRegex("^[A-F0-9]{16}$");
            var storedVersion=await db.QuerySingleAsync<byte[]>(new CommandDefinition(
                "SELECT CONVERT(BINARY(8),Version) FROM dbo.LabRequests WHERE OrganizationId=@orgA AND RequestId=@idA",
                new{orgA,idA},cancellationToken:token));
            first.Version.Should().Be(Convert.ToHexString(storedVersion));
            first.Lines.Select(x=>x.Text).Should().Equal("First","Second");
            (await List(a,orgA,token)).Items.Select(x=>x.RequestId).Should().Equal(first.RequestId);
            (await List(b,orgB,token)).Items.Select(x=>x.RequestId).Should().Equal(second.RequestId);
            var beyond = await List(a,orgA,token,page:2,pageSize:1);
            beyond.Items.Should().BeEmpty();
            beyond.TotalCount.Should().Be(1);
            beyond.Page.Should().Be(2);
            beyond.PageSize.Should().Be(1);
            (await Read(a,orgA,idA,token)).Should().BeEquivalentTo(first);
            await Status(a.GetAsync(Route(orgA,idB),token),HttpStatusCode.NotFound,token,"LAB_REQUEST_NOT_FOUND");
            await Status(a.GetAsync(Route(orgB,idB),token),HttpStatusCode.NotFound,token,"ORGANIZATION_NOT_FOUND");
            await Status(a.PutAsJsonAsync(Route(orgA,idB),new SaveLabRequestBody("Spoof",null,["X"],second.Version),token),
                HttpStatusCode.NotFound,token,"LAB_REQUEST_NOT_FOUND");
            await Status(a.PutAsJsonAsync(Route(orgB,idB),new SaveLabRequestBody("Spoof",null,["X"],second.Version),token),
                HttpStatusCode.NotFound,token,"ORGANIZATION_NOT_FOUND");
            var crossFk=()=>db.ExecuteAsync(new CommandDefinition(
                "INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text]) VALUES(@orgB,@idA,3,'cross')",
                new{orgB,idA},cancellationToken:token));
            (await crossFk.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(547);

            // HTTP's request body cannot override path scope or signed actor.
            using (var spoof=await a.PutAsJsonAsync(Route(orgA,idA),new
            {
                subject="Scoped change",lines=new[]{"Scoped"},version=first.Version,
                organizationId=orgB.ToString(),requestId=idB.ToString(),actorUserId=userB
            },token))
                spoof.StatusCode.Should().Be(HttpStatusCode.OK);
            var current=await Read(a,orgA,idA,token);
            current.Subject.Should().Be("Scoped change");
            current.Version.Should().NotBe(first.Version);
            (await Read(b,orgB,idB,token)).Should().BeEquivalentTo(second);

            var auditRoute=Route(orgA)+"/audit";
            await Status(a.GetAsync(auditRoute,token),HttpStatusCode.Forbidden,token);
            await db.ExecuteAsync(new CommandDefinition(
                "INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) VALUES(@orgA,@roleA,'requests.audit.read')",
                new{orgA,roleA},cancellationToken:token));
            var audit=await a.GetFromJsonAsync<LabRequestAuditPage>(auditRoute+"?pageSize=1",token);
            audit!.TotalCount.Should().Be(2);
            audit.Items.Single().Action.Should().Be("updated");
            audit.Items.Single().PreviousLineCount.Should().Be(2);
            audit.Items.Single().LineCount.Should().Be(1);
            audit.Items.Single().ActorUserId.Should().Be(userA);
            (await a.GetFromJsonAsync<LabRequestAuditPage>(auditRoute+"?action=created",token))!.Items.Single().PreviousState.Should().BeNull();
            (await a.GetFromJsonAsync<LabRequestAuditPage>(auditRoute+$"?requestId={idB}",token))!.Items.Should().BeEmpty();
            await Status(a.GetAsync(Route(orgB)+"/audit",token),HttpStatusCode.NotFound,token);
            await Status(a.GetAsync(auditRoute+"?action=unknown",token),HttpStatusCode.BadRequest,token);

            // Exact optional pricing, old text-only clients and imports stay compatible.
            var priced=await Save(a,orgA,new SaveLabRequestBody("Priced request",null,["First","Second"],
                Pricing:new SaveLabRequestPricing("EUR",[new("1250","799"),new("500","1")])),token);
            var pricedId=long.Parse(priced.RequestId,CultureInfo.InvariantCulture);
            priced.Pricing.Should().NotBeNull();
            priced.Pricing!.TotalMinor.Should().Be("1000");
            priced.Pricing.Lines.Select(x=>x.LineTotalMinor).Should().Equal("999","1");
            (await Read(a,orgA,pricedId,token)).Should().BeEquivalentTo(priced);
            var sqlTotals=await db.QueryAsync<long>(new CommandDefinition(
                "SELECT LineTotalMinor FROM dbo.LabRequestLines WHERE OrganizationId=@orgA AND RequestId=@pricedId ORDER BY LineNumber",
                new{orgA,pricedId},cancellationToken:token));
            sqlTotals.Should().Equal(999L,1L);
            await Status(a.PutAsJsonAsync(Route(orgA,pricedId),new SaveLabRequestBody("Old client",null,["Legacy"],priced.Version),token),
                HttpStatusCode.Conflict,token,"LAB_REQUEST_CONFLICT");
            await Status(a.PutAsJsonAsync(Route(orgA,pricedId),new SaveLabRequestBody("Overflow",null,["Big"],priced.Version,
                Pricing:new SaveLabRequestPricing("EUR",[new("9223372036854775807","9223372036854775807")])),token),
                HttpStatusCode.BadRequest,token,"SCALED_NUMBER_OVERFLOW");
            var invalidPrice=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Save",
                new{OrganizationId=orgA,ActorUserId=userA,RequestId=pricedId,ExpectedVersion=Convert.FromHexString(priced.Version),
                    Subject="Invalid price",Notes=(string?)null,LinesJson="""["Wrong"]""",
                    PricingJson="""{"currency":"EUR","totalMinor":"1","lines":[{"quantityMilli":"1000","unitPriceMinor":"100","lineTotalMinor":"1"}]}"""},
                commandType:CommandType.StoredProcedure,cancellationToken:token));
            invalidPrice.Status.Should().Be(4);
            var malformedPrice=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Save",
                new{OrganizationId=orgA,ActorUserId=userA,RequestId=pricedId,ExpectedVersion=Convert.FromHexString(priced.Version),
                    Subject="Malformed pricing",Notes=(string?)null,LinesJson="""["Wrong"]""",PricingJson="{bad"},
                commandType:CommandType.StoredProcedure,cancellationToken:token));
            malformedPrice.Status.Should().Be(4);
            var extremePrice=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Save",
                new{OrganizationId=orgA,ActorUserId=userA,RequestId=pricedId,ExpectedVersion=Convert.FromHexString(priced.Version),
                    Subject="Invalid extreme price",Notes=(string?)null,LinesJson="""["Wrong"]""",
                    PricingJson="""{"currency":"EUR","totalMinor":"9223372036854775807","lines":[{"quantityMilli":"9223372036854775807","unitPriceMinor":"9223372036854775807","lineTotalMinor":"9223372036854775807"}]}"""},
                commandType:CommandType.StoredProcedure,cancellationToken:token));
            extremePrice.Status.Should().Be(4);
            var overflowingTotal=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Save",
                new{OrganizationId=orgA,ActorUserId=userA,RequestId=pricedId,ExpectedVersion=Convert.FromHexString(priced.Version),
                    Subject="Invalid total",Notes=(string?)null,LinesJson="""["Wrong","Wrong"]""",
                    PricingJson="""{"currency":"EUR","totalMinor":"18446744073709551614","lines":[{"quantityMilli":"1000","unitPriceMinor":"9223372036854775807","lineTotalMinor":"9223372036854775807"},{"quantityMilli":"1000","unitPriceMinor":"9223372036854775807","lineTotalMinor":"9223372036854775807"}]}"""},
                commandType:CommandType.StoredProcedure,cancellationToken:token));
            overflowingTotal.Status.Should().Be(4);
            (await Read(a,orgA,pricedId,token)).Should().BeEquivalentTo(priced);
            // Simulate inconsistent legacy fixture data without bypassing a CHECK constraint.
            // New workflow mutations must refuse it; restore before the remaining checks.
            await db.ExecuteAsync(new CommandDefinition(
                "UPDATE dbo.LabRequestLines SET QuantityMilli=NULL,UnitPriceMinor=NULL,LineTotalMinor=NULL WHERE OrganizationId=@orgA AND RequestId=@pricedId AND LineNumber=1",
                new{orgA,pricedId},cancellationToken:token));
            using(var submit=new HttpRequestMessage(HttpMethod.Post,Route(orgA,pricedId)+"/submit")
                {Content=JsonContent.Create(new SubmitLabRequestBody(priced.Version))})
            {
                submit.Headers.Add("Idempotency-Key","price-fixture-"+Guid.NewGuid().ToString("N"));
                await Status(a.SendAsync(submit,token),HttpStatusCode.Conflict,token,"LAB_REQUEST_CONFLICT");
            }
            await db.ExecuteAsync(new CommandDefinition(
                "UPDATE dbo.LabRequestLines SET QuantityMilli=1250,UnitPriceMinor=799,LineTotalMinor=999 WHERE OrganizationId=@orgA AND RequestId=@pricedId AND LineNumber=1",
                new{orgA,pricedId},cancellationToken:token));
            (await Read(a,orgA,pricedId,token)).Should().BeEquivalentTo(priced);
            await db.ExecuteAsync(new CommandDefinition(
                "DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@orgA AND RoleId=@roleA AND PermissionCode='requests.notes.read'",
                new{orgA,roleA},cancellationToken:token));
            (await Read(a,orgA,pricedId,token)).Pricing.Should().BeNull();
            await db.ExecuteAsync(new CommandDefinition(
                "INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) VALUES(@orgA,@roleA,'requests.notes.read')",
                new{orgA,roleA},cancellationToken:token));

            // Two concurrent HTTP writers use exactly the same prior version.
            var changes=await Task.WhenAll(
                a.PutAsJsonAsync(Route(orgA,idA),new SaveLabRequestBody("Race one",null,["One"],current.Version),token),
                a.PutAsJsonAsync(Route(orgA,idA),new SaveLabRequestBody("Race two",null,["Two"],current.Version),token));
            LabRequestDto winner;
            try
            {
                changes.Select(x=>x.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK,HttpStatusCode.Conflict]);
                winner=(await changes.Single(x=>x.StatusCode==HttpStatusCode.OK).Content.ReadFromJsonAsync<LabRequestDto>(token))!;
                (await changes.Single(x=>x.StatusCode==HttpStatusCode.Conflict).Content.ReadAsStringAsync(token)).Should().Contain("LAB_REQUEST_CONFLICT");
            }
            finally
            {
                foreach(var response in changes) response.Dispose();
            }
            (await Read(a,orgA,idA,token)).Should().BeEquivalentTo(winner);

            // Bypass HTTP validation from authorized fixture SQL: malformed line content must leave
            // the entire aggregate unchanged, including the rowversion.
            var bad=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Save",
                new{OrganizationId=orgA,ActorUserId=userA,RequestId=idA,ExpectedVersion=Convert.FromHexString(winner.Version),
                    Subject="Invalid save",Notes=(string?)null,LinesJson="[\"\"]"},commandType:CommandType.StoredProcedure,cancellationToken:token));
            bad.Status.Should().Be(4);
            bad.Payload.Should().BeNull();
            (await Read(a,orgA,idA,token)).Should().BeEquivalentTo(winner);

            // Fixture-only trigger scoped to this invented organization forces an actual SQL failure
            // AFTER the header CAS and line delete, proving transaction rollback rather than only
            // pre-validation. Identifier and bigint derive solely from generated fixture values.
            await db.ExecuteAsync(new CommandDefinition($"""
                CREATE TRIGGER dbo.[{trigger}] ON dbo.LabRequestLines AFTER INSERT AS
                BEGIN
                    IF EXISTS(SELECT 1 FROM inserted WHERE OrganizationId={orgA.ToString(CultureInfo.InvariantCulture)})
                    BEGIN
                        THROW 51042, 'Lab rollback fixture', 1;
                    END;
                END;
                """,cancellationToken:token));
            try
            {
                await Status(a.PutAsJsonAsync(Route(orgA,idA),new SaveLabRequestBody("Must rollback",null,["New line"],winner.Version),token),
                    HttpStatusCode.InternalServerError,token,"DATABASE_ERROR");
            }
            finally
            {
                await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER IF EXISTS dbo.[{trigger}]",cancellationToken:token));
            }
            (await Read(a,orgA,idA,token)).Should().BeEquivalentTo(winner);

            // Link mutation uses two persisted version fences and never crosses a company.
            var target=await Save(a,orgA,new("Trace target","Private target note",["Target line"]),token);
            var targetId=long.Parse(target.RequestId,CultureInfo.InvariantCulture);
            var traceRoute=Route(orgA,idA)+"/trace";
            var linkRoute=Route(orgA,idA)+"/links/"+targetId;
            await Status(a.PostAsJsonAsync(linkRoute,new LinkLabRequestBody("related",first.Version,target.Version),token),HttpStatusCode.Conflict,token);
            await Status(a.PostAsJsonAsync(Route(orgA,idA)+"/links/"+idB,new LinkLabRequestBody("related",winner.Version,second.Version),token),HttpStatusCode.NotFound,token);
            for(var i=0;i<2;i++)
                await Status(a.PostAsJsonAsync(linkRoute,new LinkLabRequestBody("predecessor",winner.Version,target.Version),token),HttpStatusCode.OK,token);
            var trace=(await a.GetFromJsonAsync<LabRequestTraceDto>(traceRoute,token))!;
            trace.Links.Should().ContainSingle().Which.RequestId.Should().Be(target.RequestId);
            trace.Links.Single().OtherLinkedVersion.Should().Be(target.Version);
            var inverse=(await a.GetFromJsonAsync<LabRequestTraceDto>(Route(orgA,targetId)+"/trace",token))!;
            inverse.Links.Should().ContainSingle().Which.RequestId.Should().Be(first.RequestId);
            inverse.Links.Single().IsEarlier.Should().BeFalse();
            await Status(b.GetAsync(traceRoute,token),HttpStatusCode.NotFound,token);
            (await a.GetStringAsync(traceRoute,token)).Should().NotContain("Private target note");

            // Hold the RBAC serialization lock, enqueue a write, revoke permission, then release.
            // A stale preflight authorization cannot admit the write after the lock is released.
            await using(var tx=(SqlTransaction)await db.BeginTransactionAsync(token))
            {
                await db.QuerySingleAsync<long>(new CommandDefinition(
                    "SELECT Id FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@orgA",new{orgA},tx,cancellationToken:token));
                var pending=a.PutAsJsonAsync(Route(orgA,idA),new SaveLabRequestBody("Denied",null,["Denied"],winner.Version),token);
                await using var observer = new SqlConnection(cs);
                await observer.OpenAsync(token);
                var blocked=false;
                for(int attempt=0;attempt<100&&!pending.IsCompleted;attempt++)
                {
                    blocked=await observer.QuerySingleAsync<int>(new CommandDefinition("""
                        SELECT COUNT(*) FROM sys.dm_exec_requests WHERE blocking_session_id=@session AND wait_type LIKE 'LCK%'
                        """,new{session=db.ServerProcessId},cancellationToken:token))>0;
                    if(blocked) break;
                    await Task.Delay(50,token);
                }
                blocked.Should().BeTrue("the request must wait on the same organization authorization transaction");
                await db.ExecuteAsync(new CommandDefinition(
                    "DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@orgA AND RoleId=@roleA AND PermissionCode='requests.write'",
                    new{orgA,roleA},tx,cancellationToken:token));
                await tx.CommitAsync(token);
                await Status(pending,HttpStatusCode.Forbidden,token,"ORGANIZATION_FORBIDDEN");
            }
            // The aggregate did not change; the action flag must reflect the newly revoked
            // write permission rather than the old mutation response.
            winner.CanSubmit.Should().BeTrue();
            (await Read(a,orgA,idA,token)).Should().BeEquivalentTo(winner with { CanSubmit = false });
            await Status(a.PostAsJsonAsync(Route(orgA),new SaveLabRequestBody("Denied",null,["Denied"]),token),
                HttpStatusCode.Forbidden,token,"ORGANIZATION_FORBIDDEN");

            // Write-only does not disclose detail returned by the write response.
            await db.ExecuteAsync(new CommandDefinition("""
                DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@orgA AND RoleId=@roleA AND PermissionCode='requests.read';
                INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) VALUES(@orgA,@roleA,'requests.write');
                """,new{orgA,roleA},cancellationToken:token));
            await Status(a.GetAsync(Route(orgA,idA),token),HttpStatusCode.Forbidden,token,"ORGANIZATION_FORBIDDEN");
            await Status(a.PutAsJsonAsync(Route(orgA,idA),new SaveLabRequestBody("Denied",null,["Denied"],winner.Version),token),
                HttpStatusCode.Forbidden,token,"ORGANIZATION_FORBIDDEN");

            await db.ExecuteAsync(new CommandDefinition("""
                INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) VALUES(@orgA,@roleA,'requests.read');
                UPDATE dbo.OrganizationMemberships SET IsActive=0 WHERE OrganizationId=@orgA AND UserId=@userA;
                """,new{orgA,roleA,userA},cancellationToken:token));
            await Status(a.GetAsync(Route(orgA),token),HttpStatusCode.NotFound,token,"ORGANIZATION_NOT_FOUND");
            await Status(a.PutAsJsonAsync(Route(orgA,idA),new SaveLabRequestBody("Denied",null,["Denied"],winner.Version),token),
                HttpStatusCode.NotFound,token,"ORGANIZATION_NOT_FOUND");
            (await Read(b,orgB,idB,token)).Should().BeEquivalentTo(second);
        }
        finally
        {
            await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER IF EXISTS dbo.[{trigger}]",cancellationToken:token));
            foreach(var org in new[]{orgA,orgB}.Where(x=>x>0))
                await db.ExecuteAsync(new CommandDefinition("""
                    DELETE dbo.OrganizationNotifications WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId=@org;
                    DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId=@org;
                    DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId=@org;
                    DELETE dbo.LabRequestAudit WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestLinks WHERE OrganizationId=@org;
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

    private static string Route(long org,long? id=null) =>
        $"/api/organizations/{org}/lab-requests" + (id is null ? "" : $"/{id}");

    private static async Task<int> Register(HttpClient client,CancellationToken token)
    {
        using var response=await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"requests-lab-{Guid.NewGuid():N}@example.invalid",Guid.NewGuid().ToString("N")+"Aa1!","Request","Fixture"),token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth=(await response.Content.ReadFromJsonAsync<AuthResponse>(token))!;
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",auth.AccessToken);
        return auth.User.Id;
    }

    private static async Task<(long Organization,long Role)> SeedOrganization(SqlConnection db,int user,CancellationToken token)
    {
        var org=await db.QuerySingleAsync<long>(new CommandDefinition(
            "INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)",new{name=$"Request fixture {Guid.NewGuid():N}"},cancellationToken:token));
        var role=await db.QuerySingleAsync<long>(new CommandDefinition(
            "INSERT dbo.OrganizationRoles(OrganizationId,Name) OUTPUT INSERTED.RoleId VALUES(@org,'Fixture role')",new{org},cancellationToken:token));
        await db.ExecuteAsync(new CommandDefinition("""
            INSERT dbo.OrganizationMemberships VALUES(@org,@user,1);
            INSERT dbo.OrganizationMembershipRoles VALUES(@org,@user,@role);
            INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
            VALUES(@org,@role,'requests.read'),(@org,@role,'requests.write'),(@org,@role,'requests.notes.read');
            """,new{org,user,role},cancellationToken:token));
        return (org,role);
    }

    private static async Task<LabRequestDto> Save(HttpClient client,long org,SaveLabRequestBody body,CancellationToken token)
    {
        using var resp=await client.PostAsJsonAsync(Route(org),body,token);
        resp.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await resp.Content.ReadFromJsonAsync<LabRequestDto>(token))!;
    }

    private static async Task<LabRequestDto> Read(HttpClient client,long org,long id,CancellationToken token)
    {
        using var resp=await client.GetAsync(Route(org,id),token);
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        return(await resp.Content.ReadFromJsonAsync<LabRequestDto>(token))!;
    }

    private static async Task<LabRequestPage> List(HttpClient client,long org,CancellationToken token,int page=1,int pageSize=20)
    {
        using var resp=await client.GetAsync(Route(org)+$"?page={page}&pageSize={pageSize}",token);
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        return(await resp.Content.ReadFromJsonAsync<LabRequestPage>(token))!;
    }

    private static async Task Status(Task<HttpResponseMessage> task,HttpStatusCode expected,CancellationToken token,string? code=null)
    {
        using var response=await task;
        var body=await response.Content.ReadAsStringAsync(token);
        response.StatusCode.Should().Be(expected,body);
        if(code is not null) body.Should().Contain(code);
    }
}
