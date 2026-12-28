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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.LabRequests.Infrastructure.Jobs;
using Modules.Auth.Contracts;
using Modules.DataTable.Contracts;
using Modules.Documents.Contracts;
using Modules.LabRequests.Contracts;
using Xunit;
using static BuildingBlocks.Abstractions.Identity.OrganizationPermissionCodes;

namespace Arquitectura.Tests.Integration;

[Collection("LabRequestOutboxIsolation")]
public sealed class LabRequestWorkflowLiveTests
{
    public static bool Enabled=>Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION")=="1";

    [Fact(Skip="Requires disposable SQL and Redis services.",SkipUnless=nameof(Enabled))]
    [Trait("Category","AuthLive")]
    public async Task NeutralWorkflowAuthorizesSeparatelyReplaysAtomicallyAndExposesOnlyScopedSafeHistory()
    {
        var token=TestContext.Current.CancellationToken;
        using var traceProbe=new OutboxTraceProbe();
        var storage=Path.Combine(Path.GetTempPath(),"arquitectura-workflow-pdf-fixture-"+Guid.NewGuid().ToString("N"));
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("LabRequests:Outbox:Enabled","false");
            builder.UseSetting("Documents:Enabled","true");
            builder.UseSetting("Documents:Reports:Enabled","true");
            builder.UseSetting("Documents:Reports:License","Community");
            builder.UseSetting("Documents:Storage:RootDirectory",storage);
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit","1000");
            builder.UseSetting("RateLimiting:write:PermitLimit","1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit","1000");
        });
        using var owner=factory.CreateClient();
        using var submitter=factory.CreateClient();
        using var approver=factory.CreateClient();
        using var outsider=factory.CreateClient();
        var ownerId=await Register(owner,token);
        var submitterId=await Register(submitter,token);
        var approverId=await Register(approver,token);
        var outsiderId=await Register(outsider,token);
        var cs=Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(cs);
        await using var db=new SqlConnection(cs);
        await db.OpenAsync(token);
        long org=0,otherOrg=0;
        var trigger="TR_LabWorkflowFixture_"+Guid.NewGuid().ToString("N");
        try
        {
            org=await Org(db,token);otherOrg=await Org(db,token);
            var ownerRole=await Role(db,org,ownerId,[ReadRequests,ReadRequestNotes,WriteRequests,ManageRequestCustomFields,ApproveRequests,ExecuteRequests,ReadDocuments,WriteDocuments,ReadOwnNotifications],token);
            var submitterRole=await Role(db,org,submitterId,[ReadRequests,ReadRequestNotes,WriteRequests,ApproveRequests],token);
            var approverRole=await Role(db,org,approverId,[ReadRequests,ApproveRequests,ExecuteRequests],token);
            _=await Role(db,otherOrg,outsiderId,[ReadRequests,ReadRequestNotes,WriteRequests,ApproveRequests,ExecuteRequests],token);
            var other=await Create(outsider,otherOrg,"Other neutral",token);
            var schema=(await owner.GetFromJsonAsync<LabCustomFieldSchemaDto>($"/api/organizations/{org}/lab-requests/custom-fields/admin",token))!;
            using var fieldResponse=await owner.PostAsJsonAsync($"/api/organizations/{org}/lab-requests/custom-fields",
                new SaveLabCustomFieldBody(schema.SchemaVersion,"Workflow decimal","decimal",true,true,[]),token);
            fieldResponse.StatusCode.Should().Be(HttpStatusCode.Created);
            var field=(await fieldResponse.Content.ReadFromJsonAsync<MutationLabCustomFieldDto>(token))!;
            const string privateDecimal="99999999999999.9999";
            var custom=new SaveLabCustomFieldValues(field.SchemaVersion,[new(field.FieldId,JsonSerializer.SerializeToElement(privateDecimal))]);
            var first=await Create(owner,org,"Workflow neutral",token,custom);
            first.CustomFields!.Values.Single().Value!.Value.GetString().Should().Be(privateDecimal);
            var id=Id(first.RequestId);
            first.CanSubmit.Should().BeTrue();
            first.CanApprove.Should().BeFalse();
            first.CanReject.Should().BeFalse();
            first.CanExecute.Should().BeFalse();
            var submitted=await Submit(submitter,org,id,first.Version,token);
            submitted.State.Should().Be("submitted");
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT SubmittedByUserId FROM dbo.LabRequests WHERE OrganizationId=@org AND RequestId=@id",
                new{org,id},cancellationToken:token))).Should().Be(submitterId);

            var noUnit=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Transition",
                new{OrganizationId=org,ActorUserId=approverId,RequestId=id,Operation="approve",IdempotencyKey="NoUnit",
                    ExpectedVersion=Convert.FromHexString(submitted.Version)},commandType:CommandType.StoredProcedure,cancellationToken:token));
            noUnit.Status.Should().Be(9);
            await using(var trustedTx=(SqlTransaction)await db.BeginTransactionAsync(token))
            {
                var separated=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Transition",
                    new{OrganizationId=org,ActorUserId=ownerId,RequestId=id,Operation="approve",IdempotencyKey="DirectSeparation",
                        ExpectedVersion=Convert.FromHexString(submitted.Version)},trustedTx,commandType:CommandType.StoredProcedure,cancellationToken:token));
                separated.Status.Should().Be(5);
                separated.Payload.Should().BeNull();
                await trustedTx.RollbackAsync(token);
            }
            await Status(Transition(owner,org,id,"approve","Owner",submitted.Version,token),HttpStatusCode.Forbidden,"LAB_REQUEST_SEPARATION_REQUIRED",token);
            await Status(Transition(submitter,org,id,"reject","Submitter",submitted.Version,token),HttpStatusCode.Forbidden,"LAB_REQUEST_SEPARATION_REQUIRED",token);
            await Status(Transition(outsider,org,id,"approve","Foreign",submitted.Version,token),HttpStatusCode.NotFound,"ORGANIZATION_NOT_FOUND",token);
            await Status(Transition(approver,org,Id(other.RequestId),"approve","ForeignRequest",other.Version,token),HttpStatusCode.NotFound,"LAB_REQUEST_NOT_FOUND",token);
            await Status(Transition(approver,org,id,"execute","NotApproved",submitted.Version,token),HttpStatusCode.Conflict,"LAB_REQUEST_CONFLICT",token);
            // Approver has no Notes permission. A compact transition must not need or return Notes.
            var before=await Read(approver,org,id,token);
            before.Notes.Should().BeNull();
            before.CustomFields.Should().BeNull();
            before.CanApprove.Should().BeTrue();
            before.CanReject.Should().BeTrue();
            before.CanSubmit.Should().BeFalse();
            before.CanExecute.Should().BeFalse();
            (await Read(owner,org,id,token)).CanApprove.Should().BeFalse();
            (await Read(submitter,org,id,token)).CanReject.Should().BeFalse();
            var approveCaller=OutboxTraceProbe.ResetClientOrigin(approver);
            var (approved,approvedJson)=await Success(Transition(approver,org,id,"approve","Approve._:-",submitted.Version,token),token);
            var approveOrigin=await db.QuerySingleAsync<string>(new CommandDefinition("""
                SELECT o.TraceParent FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
                WHERE a.OrganizationId=@org AND a.RequestId=@id AND a.ChangeType='approved'
                """,new{org,id},cancellationToken:token));
            approveOrigin.Should().StartWith(approveCaller[..36]).And.NotBe(approveCaller);
            traceProbe.IsObservedServer(approveOrigin).Should().BeTrue();
            approved.State.Should().Be("approved");
            approved.Version.Should().NotBe(submitted.Version);
            var readyForExecution=await Read(owner,org,id,token);
            readyForExecution.CanExecute.Should().BeTrue();
            readyForExecution.CanApprove.Should().BeFalse();
            (await Read(submitter,org,id,token)).CanExecute.Should().BeFalse();
            var replayCaller=OutboxTraceProbe.ResetClientOrigin(approver);
            var (replay,replayJson)=await Success(Transition(approver,org,id,"approve","Approve._:-",submitted.Version.ToLowerInvariant(),token),token);
            (await db.QuerySingleAsync<string>(new CommandDefinition("""
                SELECT o.TraceParent FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
                WHERE a.OrganizationId=@org AND a.RequestId=@id AND a.ChangeType='approved'
                """,new{org,id},cancellationToken:token))).Should().Be(approveOrigin).And.NotStartWith(replayCaller[..36]);
            replay.Should().BeEquivalentTo(approved);
            replayJson.Should().Be(approvedJson);
            approvedJson.Should().NotContain("private-fixture-notes");
            await Status(Transition(approver,org,id,"approve","Approve._:-",approved.Version,token),HttpStatusCode.Conflict,"LAB_REQUEST_IDEMPOTENCY_CONFLICT",token);
            await Status(Transition(submitter,org,id,"execute","NoExecuteGrant",approved.Version,token),HttpStatusCode.Forbidden,"ORGANIZATION_FORBIDDEN",token);

            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@approverRole AND PermissionCode='requests.approve'",
                new{org,approverRole},cancellationToken:token));
            await Status(Transition(approver,org,id,"approve","Approve._:-",submitted.Version,token),HttpStatusCode.Forbidden,"ORGANIZATION_FORBIDDEN",token);
            // Even bypassing the read-only workflow preflight, SQL independently denies a
            // now-revoked actor before looking at the old receipt or returning its payload.
            await using(var revokedTx=(SqlTransaction)await db.BeginTransactionAsync(token))
            {
                var denied=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Transition",
                    new{OrganizationId=org,ActorUserId=approverId,RequestId=id,Operation="approve",IdempotencyKey="Approve._:-",
                        ExpectedVersion=Convert.FromHexString(submitted.Version)},revokedTx,commandType:CommandType.StoredProcedure,cancellationToken:token));
                denied.Status.Should().Be(2);
                denied.Payload.Should().BeNull();
                await revokedTx.RollbackAsync(token);
            }
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions VALUES(@org,@approverRole,'requests.approve')",
                new{org,approverRole},cancellationToken:token));

            // Execution has its own explicit permission. Unlike approval, the creator may
            // execute a genuinely approved request if granted that permission.
            var (executed,executedJson)=await Success(Transition(owner,org,id,"execute","Execute",approved.Version,token),token);
            executed.State.Should().Be("executed");
            var executedDetail=await Read(owner,org,id,token);
            executedDetail.CustomFields.Should().NotBeNull();
            var initialFields=first.CustomFields!;
            var finalFields=executedDetail.CustomFields!;
            finalFields.SchemaVersion.Should().Be(initialFields.SchemaVersion);
            var initialValue=initialFields.Values.Single();
            var finalValue=finalFields.Values.Single();
            finalValue.FieldId.Should().Be(initialValue.FieldId);
            JsonElement.DeepEquals(initialValue.Value!.Value,finalValue.Value!.Value).Should().BeTrue();
            finalValue.Value!.Value.GetString().Should().Be(privateDecimal);
            var terminal=await Read(owner,org,id,token);
            terminal.CanSubmit.Should().BeFalse();
            terminal.CanApprove.Should().BeFalse();
            terminal.CanReject.Should().BeFalse();
            terminal.CanExecute.Should().BeFalse();
            (await Success(Transition(owner,org,id,"execute","Execute",approved.Version,token),token)).Json.Should().Be(executedJson);
            using(var gridDefinition=await approver.GetAsync($"/api/organizations/{org}/datatable/LabRequests/definition",token))
            {
                gridDefinition.StatusCode.Should().Be(HttpStatusCode.OK);
                var definition=(await gridDefinition.Content.ReadFromJsonAsync<DataTableDefinitionDto>(token))!;
                definition.Columns.Single(x=>x.Key=="State").Metadata!.Value.GetProperty("options").EnumerateArray()
                    .Select(x=>x.GetProperty("value").GetString()).Should().Equal("draft","submitted","approved","rejected","executed");
            }
            await AssertStateFilter(approver,org,id,"executed",token);
            await VerifyExecutedPdf(owner,approver,outsider,org,id,executed.Version,token);
            // Replaying the original approval still returns its original receipt after execution.
            (await Success(Transition(approver,org,id,"approve","Approve._:-",submitted.Version,token),token)).Json.Should().Be(approvedJson);
            await Status(Transition(approver,org,id,"reject","TooLate",executed.Version,token),HttpStatusCode.Conflict,"LAB_REQUEST_CONFLICT",token);

            var history=await History(owner,org,id,1,2,token);
            history.TotalCount.Should().Be(4);
            history.Items.Select(x=>x.Action).Should().Equal("executed","approved");
            history.Items.Select(x=>x.PreviousState).Should().Equal("approved","submitted");
            var earlier=await History(owner,org,id,2,2,token);
            earlier.Items.Select(x=>x.Action).Should().Equal("submitted","created");
            (await History(owner,org,id,3,2,token)).Items.Should().BeEmpty();
            var rawHistory=await owner.GetStringAsync($"{Route(org,id)}/history",token);
            rawHistory.Should().NotContain(privateDecimal).And.NotContain("private-fixture-notes").And.NotContain("actorUserId").And.NotContain("correlationId");
            using(var invalidPage=await owner.GetAsync($"{Route(org,id)}/history?pageSize=51",token))
            {
                invalidPage.StatusCode.Should().Be(HttpStatusCode.BadRequest);
                // The public validation boundary emits RFC ValidationProblemDetails,
                // not the internal mediator error code. Verify the precise rejected field.
                var problem=await invalidPage.Content.ReadFromJsonAsync<JsonElement>(token);
                problem.GetProperty("errors").GetProperty("PageSize").GetArrayLength().Should().BeGreaterThan(0);
                problem.TryGetProperty("totalCount",out _).Should().BeFalse();
            }
            await Status(outsider.GetAsync($"{Route(org,id)}/history",token),HttpStatusCode.NotFound,"ORGANIZATION_NOT_FOUND",token);
            var auditCount=await db.QuerySingleAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.LabRequestAudit a JOIN dbo.LabRequestOutbox o ON o.EventId=a.EventId
                WHERE a.OrganizationId=@org AND a.RequestId=@id;
                """,new{org,id},cancellationToken:token));
            auditCount.Should().Be(4,"each committed action produces a single durable audit/outbox event, not replays");
            await DispatchOutbox(factory,token);
            await AssertInbox(owner,org,id,["lab-request.created","lab-request.submitted","lab-request.approved","lab-request.executed"],token);


            // Explicit rejected path and terminal denial.
            var rejectedRequest=await Create(owner,org,"Rejected neutral",token,custom);
            var rid=Id(rejectedRequest.RequestId);
            var rejectedSubmitted=await Submit(submitter,org,rid,rejectedRequest.Version,token);
            var (rejected,rejectedJson)=await Success(Transition(approver,org,rid,"reject","Reject",rejectedSubmitted.Version,token),token);
            rejected.State.Should().Be("rejected");
            await DispatchOutbox(factory,token);
            await AssertInbox(owner,org,rid,["lab-request.created","lab-request.submitted","lab-request.rejected"],token);

            await AssertStateFilter(approver,org,rid,"rejected",token);
            (await Success(Transition(approver,org,rid,"reject","Reject",rejectedSubmitted.Version,token),token)).Json.Should().Be(rejectedJson);
            await Status(Transition(owner,org,rid,"execute","RejectedCannotExecute",rejected.Version,token),HttpStatusCode.Conflict,"LAB_REQUEST_CONFLICT",token);

            // Competing approve/reject with one original CAS. Only one true transition commits.
            var contested=await Create(owner,org,"Contested neutral",token,custom);
            var cid=Id(contested.RequestId);
            var contestedSubmitted=await Submit(submitter,org,cid,contested.Version,token);
            var races=await Task.WhenAll(Transition(approver,org,cid,"approve","RaceApprove",contestedSubmitted.Version,token),
                Transition(approver,org,cid,"reject","RaceReject",contestedSubmitted.Version,token));
            try
            {
                races.Select(x=>x.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK,HttpStatusCode.Conflict]);
            }
            finally {foreach(var response in races)response.Dispose();}
            (await History(owner,org,cid,1,20,token)).TotalCount.Should().Be(3);

            // Force a real outbox insert failure after CAS/audit, so the entire new transition and
            // receipt roll back. The original key is safe to retry explicitly after the fixture is removed.
            var rollback=await Create(owner,org,"Rollback neutral",token,custom);
            var xid=Id(rollback.RequestId);
            var rollbackSubmitted=await Submit(submitter,org,xid,rollback.Version,token);
            await db.ExecuteAsync(new CommandDefinition($"""
                CREATE TRIGGER dbo.[{trigger}] ON dbo.LabRequestOutbox AFTER INSERT AS
                BEGIN
                    IF EXISTS(SELECT 1 FROM inserted i JOIN dbo.LabRequestAudit a ON a.EventId=i.EventId
                        WHERE a.OrganizationId={org.ToString(CultureInfo.InvariantCulture)} AND a.RequestId={xid.ToString(CultureInfo.InvariantCulture)}
                            AND a.ChangeType='approved')
                        THROW 51045,'Lab workflow rollback fixture',1;
                END;
                """,cancellationToken:token));
            try
            {
                await Status(Transition(approver,org,xid,"approve","Rollback",rollbackSubmitted.Version,token),
                    HttpStatusCode.InternalServerError,"DATABASE_ERROR",token);
            }
            finally{await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER IF EXISTS dbo.[{trigger}]",cancellationToken:token));}
            (await Read(owner,org,xid,token)).Version.Should().Be(rollbackSubmitted.Version);
            (await History(owner,org,xid,1,20,token)).TotalCount.Should().Be(2);
            (await db.QuerySingleAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.LabRequestCommandReceipts
                WHERE OrganizationId=@org AND RequestId=@xid AND Operation='approve';
                """,new{org,xid},cancellationToken:token))).Should().Be(0);
            (await Success(Transition(approver,org,xid,"approve","Rollback",rollbackSubmitted.Version,token),token)).Receipt.State.Should().Be("approved");

            // Own-only still receives history for its own row, without Notes grant; own-only
            // foreign, revoked membership, and foreign organization cannot leak even counts.
            await db.ExecuteAsync(new CommandDefinition("""
                DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId IN (@ownerRole,@submitterRole);
                INSERT dbo.OrganizationRolePermissions VALUES(@org,@ownerRole,'requests.read.own'),(@org,@submitterRole,'requests.read.own');
                """,new{org,ownerRole,submitterRole},cancellationToken:token));
            (await History(owner,org,id,1,20,token)).TotalCount.Should().Be(4);
            await Status(submitter.GetAsync($"{Route(org,id)}/history",token),HttpStatusCode.NotFound,"LAB_REQUEST_NOT_FOUND",token);
            await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.OrganizationMemberships SET IsActive=0 WHERE OrganizationId=@org AND UserId=@ownerId",
                new{org,ownerId},cancellationToken:token));
            await Status(owner.GetAsync($"{Route(org,id)}/history",token),HttpStatusCode.NotFound,"ORGANIZATION_NOT_FOUND",token);
        }
        finally
        {
            // Stop the disposable host before removing its report storage and fixture records,
            // including on failure while a background job might still be running.
            factory.Dispose();
            await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER IF EXISTS dbo.[{trigger}]",cancellationToken:token));
            foreach(var scope in new[]{org,otherOrg}.Where(x=>x>0))
                await db.ExecuteAsync(new CommandDefinition("""
                    DELETE dbo.OrganizationNotifications WHERE OrganizationId=@scope;
                    DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId=@scope;
                    DELETE dbo.PdfReportJobs WHERE OrganizationId=@scope;
                    DELETE dbo.PrivateDocuments WHERE OrganizationId=@scope;
                    DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId=@scope;
                    DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId=@scope;
                    DELETE dbo.LabRequestAudit WHERE OrganizationId=@scope;
                    DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId=@scope;
                    DELETE dbo.LabRequestCustomValues WHERE OrganizationId=@scope;
                    DELETE dbo.LabRequestCustomOptions WHERE OrganizationId=@scope;
                    DELETE dbo.LabRequestCustomFields WHERE OrganizationId=@scope;
                    DELETE dbo.LabRequestCustomSchemas WHERE OrganizationId=@scope;
                    DELETE dbo.LabRequestLines WHERE OrganizationId=@scope;
                    DELETE dbo.LabRequests WHERE OrganizationId=@scope;
                    DELETE dbo.OrganizationRbacAudit WHERE OrganizationId=@scope;
                    DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=@scope;
                    DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@scope;
                    DELETE dbo.OrganizationRoles WHERE OrganizationId=@scope;
                    DELETE dbo.OrganizationMemberships WHERE OrganizationId=@scope;
                    DELETE dbo.Organizations WHERE Id=@scope;
                    """,new{scope},cancellationToken:token));
            if(Directory.Exists(storage))Directory.Delete(storage,true);
        }
    }

    private sealed record SqlStatus(int Status,string? Payload);

    private static long Id(string value)=>long.Parse(value,CultureInfo.InvariantCulture);
    private static string Route(long org,long? id=null)=>$"/api/organizations/{org}/lab-requests"+(id is null?"":$"/{id}");

    private static async Task<HttpResponseMessage> Transition(HttpClient client,long org,long id,string action,string key,string version,CancellationToken token)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,$"{Route(org,id)}/transitions/{action}")
            {Content=JsonContent.Create(new TransitionLabRequestBody(version))};
        request.Headers.Add("Idempotency-Key",key);
        return await client.SendAsync(request,token);
    }

    private static async Task<(LabRequestTransitionDto Receipt,string Json)> Success(Task<HttpResponseMessage> pending,CancellationToken token)
    {
        using var response=await pending;
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var json=await response.Content.ReadAsStringAsync(token);
        return (JsonSerializer.Deserialize<LabRequestTransitionDto>(json,new JsonSerializerOptions(JsonSerializerDefaults.Web))!,json);
    }

    private static async Task Status(Task<HttpResponseMessage> pending,HttpStatusCode expected,string code,CancellationToken token)
    {
        using var response=await pending;
        response.StatusCode.Should().Be(expected);
        var json=await response.Content.ReadAsStringAsync(token);
        json.Should().Contain(code).And.NotContain("totalCount");
    }

    private static async Task<LabRequestDto> Create(HttpClient client,long org,string subject,CancellationToken token,SaveLabCustomFieldValues? custom=null)
    {
        using var response=await client.PostAsJsonAsync(Route(org),new SaveLabRequestBody(subject,"private-fixture-notes",["Fixture line"],null,custom),token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<LabRequestDto>(token))!;
    }

    private static async Task<LabRequestSubmissionDto> Submit(HttpClient client,long org,long id,string version,CancellationToken token)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,$"{Route(org,id)}/submit"){Content=JsonContent.Create(new SubmitLabRequestBody(version))};
        request.Headers.Add("Idempotency-Key","submit-"+Guid.NewGuid().ToString("N"));
        using var response=await client.SendAsync(request,token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<LabRequestSubmissionDto>(token))!;
    }

    private static async Task<LabRequestDto> Read(HttpClient client,long org,long id,CancellationToken token)
    {
        using var response=await client.GetAsync(Route(org,id),token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<LabRequestDto>(token))!;
    }

    private static async Task DispatchOutbox(WebApplicationFactory<global::Program> factory,CancellationToken token)
    {
        using var worker=new LabRequestOutboxWorker(factory.Services.GetRequiredService<IServiceScopeFactory>(),
            TimeProvider.System,NullLogger<LabRequestOutboxWorker>.Instance);
        (await worker.DispatchAsync(token)).IsSuccess.Should().BeTrue();
    }

    private static async Task AssertInbox(HttpClient owner,long org,long requestId,string[] kinds,CancellationToken token)
    {
        using var response=await owner.GetAsync($"/api/organizations/{org}/notifications?limit=30",token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var page=await response.Content.ReadFromJsonAsync<JsonElement>(token);
        var events=page.GetProperty("items").EnumerateArray()
            .Where(item=>item.GetProperty("requestId").GetString()==requestId.ToString(CultureInfo.InvariantCulture))
            .Select(item=>item.GetProperty("kindCode").GetString()).ToArray();
        events.Should().BeEquivalentTo(kinds);
        page.ToString().Should().NotContain("private-fixture-notes");
    }

    private static async Task VerifyExecutedPdf(HttpClient owner,HttpClient reviewer,HttpClient outsider,long org,long requestId,
        string version,CancellationToken token)
    {
        using var created=await owner.PostAsJsonAsync($"/api/documents/{org}/reports/{requestId}",new CreatePdfReportBody("es-ES"),token);
        created.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var job=(await created.Content.ReadFromJsonAsync<PdfReportJobDto>(token))!;
        job.RequestId.Should().Be(requestId.ToString(CultureInfo.InvariantCulture));
        job.SourceVersion.Should().Be(version);
        var deadline=System.Diagnostics.Stopwatch.StartNew();
        while(job.State is "Pending" or "Running")
        {
            deadline.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(90),"the real durable report job should finish in disposable CI");
            await Task.Delay(TimeSpan.FromSeconds(1),token);
            job=(await owner.GetFromJsonAsync<PdfReportJobDto>($"/api/documents/{org}/reports/{job.Id}",token))!;
        }
        job.State.Should().Be("Completed");
        job.SourceVersion.Should().Be(version);
        job.DocumentId.Should().NotBeNull();
        var content=$"/api/documents/{org}/{job.DocumentId}/content";
        using(var response=await owner.GetAsync(content,token))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
            var bytes=await response.Content.ReadAsByteArrayAsync(token);
            bytes.AsSpan().StartsWith("%PDF-"u8).Should().BeTrue();
        }
        await Status(reviewer.GetAsync(content,token),HttpStatusCode.Forbidden,"ORGANIZATION_FORBIDDEN",token);
        await Status(outsider.GetAsync(content,token),HttpStatusCode.NotFound,"ORGANIZATION_NOT_FOUND",token);
    }

    private static async Task AssertStateFilter(HttpClient client,long org,long expectedId,string state,CancellationToken token)
    {
        using var filtered=await client.PostAsJsonAsync($"/api/organizations/{org}/datatable/LabRequests/data",
            new DataTableQueryRequestDto{Filters=[new(){Id="State",Operator="equals",Value=JsonSerializer.SerializeToElement(state)}]},token);
        filtered.StatusCode.Should().Be(HttpStatusCode.OK);
        var page=await filtered.Content.ReadFromJsonAsync<JsonElement>(token);
        page.GetProperty("totalCount").GetInt32().Should().Be(1);
        var item=page.GetProperty("items")[0];
        item.GetProperty("Id").GetString().Should().Be(expectedId.ToString(CultureInfo.InvariantCulture));
        item.GetProperty("State").GetString().Should().Be(state);
    }

    private static async Task<LabRequestHistoryPage> History(HttpClient client,long org,long id,int page,int size,CancellationToken token)
    {
        using var response=await client.GetAsync($"{Route(org,id)}/history?page={page}&pageSize={size}",token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<LabRequestHistoryPage>(token))!;
    }

    private static async Task<int> Register(HttpClient client,CancellationToken token)
    {
        using var response=await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"workflow-fixture-{Guid.NewGuid():N}@example.invalid",Guid.NewGuid().ToString("N")+"Aa1!","Workflow","Fixture"),token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth=(await response.Content.ReadFromJsonAsync<AuthResponse>(token))!;
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",auth.AccessToken);
        return auth.User.Id;
    }

    private static Task<long> Org(SqlConnection db,CancellationToken token)=>db.QuerySingleAsync<long>(new CommandDefinition("""
        INSERT dbo.Organizations(Name,IsActive) OUTPUT inserted.Id VALUES(@name,1)
        """,new{name="Workflow-Fiction-"+Guid.NewGuid().ToString("N")},cancellationToken:token));

    private static async Task<long> Role(SqlConnection db,long org,int user,string[] permissions,CancellationToken token)
    {
        await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationMemberships(OrganizationId,UserId,IsActive) VALUES(@org,@user,1)",
            new{org,user},cancellationToken:token));
        var role=await db.QuerySingleAsync<long>(new CommandDefinition("""
            INSERT dbo.OrganizationRoles(OrganizationId,Name) OUTPUT inserted.RoleId VALUES(@org,@name)
            """,new{org,name="Workflow-"+Guid.NewGuid().ToString("N")},cancellationToken:token));
        await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId) VALUES(@org,@user,@role)",
            new{org,user,role},cancellationToken:token));
        foreach(var permission in permissions)
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) VALUES(@org,@role,@permission)",
                new{org,role,permission},cancellationToken:token));
        return role;
    }
}
