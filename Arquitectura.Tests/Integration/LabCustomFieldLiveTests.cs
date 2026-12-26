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
using Modules.LabRequests.Features;
using Xunit;

namespace Arquitectura.Tests.Integration;

[Collection("LabRequestOutboxIsolation")]
public sealed class LabCustomFieldLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION")=="1";

    [Fact(Skip="Requires disposable SQL and Redis services.",SkipUnless=nameof(Enabled))]
    [Trait("Category","AuthLive")]
    public async Task TypedValuesAndSchemaAreAuthorizedVersionedAndAtomicWithRequestAndAudit()
    {
        var ct=TestContext.Current.CancellationToken;
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("LabRequests:Outbox:Enabled","false");
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit","1000");
            builder.UseSetting("RateLimiting:write:PermitLimit","1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit","1000");
        });
        using var writer=factory.CreateClient();
        using var reader=factory.CreateClient();
        using var ownReader=factory.CreateClient();
        using var administrator=factory.CreateClient();
        var writerId=await Register(writer,ct);
        var readerId=await Register(reader,ct);
        var ownReaderId=await Register(ownReader,ct);
        var administratorId=await Register(administrator,ct);
        var cs=Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(cs);
        await using var db=new SqlConnection(cs);
        await db.OpenAsync(ct);
        long org=0,otherOrg=0;
        var trigger="TR_CustomFixture_"+Guid.NewGuid().ToString("N");
        try
        {
            org=await SeedOrg(db,ct);
            otherOrg=await SeedOrg(db,ct);
            await Grant(db,org,writerId,["requests.read","requests.write","requests.notes.read","requests.customFields.manage"],ct);
            await Grant(db,org,readerId,["requests.read"],ct);
            await Grant(db,org,ownReaderId,["requests.read.own","requests.notes.read"],ct);
            await Grant(db,org,administratorId,["requests.customFields.manage"],ct);
            await Grant(db,otherOrg,writerId,["requests.read","requests.write","requests.notes.read","requests.customFields.manage"],ct);

            var schema=await GetSchema(writer,org,true,ct);
            schema.SchemaVersion.Should().Be(LabCustomFieldRules.EmptySchemaVersion);
            schema.Fields.Should().BeEmpty();
            await Status(reader.GetAsync(SchemaRoute(org,true),ct),HttpStatusCode.Forbidden,ct,"ORGANIZATION_FORBIDDEN");
            await Status(reader.GetAsync(SchemaRoute(org,false),ct),HttpStatusCode.Forbidden,ct,"ORGANIZATION_FORBIDDEN");
            await Status(administrator.GetAsync(Route(org),ct),HttpStatusCode.Forbidden,ct,"ORGANIZATION_FORBIDDEN");
            (await GetSchema(administrator,org,true,ct)).Fields.Should().BeEmpty();
            await Status(administrator.GetAsync(SchemaRoute(org,false),ct),HttpStatusCode.Forbidden,ct,"ORGANIZATION_FORBIDDEN");

            var seedVersion=schema.SchemaVersion;
            var text=await Field(writer,org,null,new(schema.SchemaVersion,"Text","text",true,true,[]),ct);
            var amount=await Field(writer,org,null,new(text.SchemaVersion,"Decimal","decimal",true,true,[]),ct);
            var flag=await Field(writer,org,null,new(amount.SchemaVersion,"Boolean","boolean",true,true,[]),ct);
            var date=await Field(writer,org,null,new(flag.SchemaVersion,"Date","date",true,true,[]),ct);
            var kind=await Field(writer,org,null,new(date.SchemaVersion,"Enum","enum",true,true,[new("A1","First"),new("B2","Second")]),ct);
            var active=await GetSchema(writer,org,false,ct);
            active.SchemaVersion.Should().Be(kind.SchemaVersion);
            active.Fields.Select(x=>x.FieldId).Should().Equal(text.FieldId,amount.FieldId,flag.FieldId,date.FieldId,kind.FieldId);
            active.Fields.Should().OnlyContain(x=>x.Required&&x.IsActive);
            (await GetSchema(ownReader,org,false,ct)).Fields.Should().HaveCount(5);
            await Status(writer.PostAsJsonAsync(SchemaRoute(org,false),new SaveLabCustomFieldBody(seedVersion,"Stale","text",false,true,[]),ct),
                HttpStatusCode.Conflict,ct,"LAB_CUSTOM_FIELD_SCHEMA_CONFLICT");
            await Status(writer.PutAsJsonAsync(SchemaRoute(org,false)+"/"+kind.FieldId,
                new SaveLabCustomFieldBody(kind.SchemaVersion,"Enum","text",true,true,[]),ct),
                HttpStatusCode.BadRequest,ct,"LAB_CUSTOM_FIELD_INVALID");
            await Status(writer.PutAsJsonAsync(SchemaRoute(org,false)+"/"+kind.FieldId,
                new SaveLabCustomFieldBody(kind.SchemaVersion,"Enum","enum",true,true,[new("A1","First"),new("C3","Other")]),ct),
                HttpStatusCode.BadRequest,ct,"LAB_CUSTOM_FIELD_INVALID");
            var foreign=await Field(writer,otherOrg,null,new(LabCustomFieldRules.EmptySchemaVersion,"Foreign","text",false,true,[]),ct);
            await Status(writer.PutAsJsonAsync(SchemaRoute(org,false)+"/"+foreign.FieldId,
                new SaveLabCustomFieldBody(kind.SchemaVersion,"Foreign","text",true,true,[]),ct),
                HttpStatusCode.NotFound,ct,"LAB_CUSTOM_FIELD_NOT_FOUND");

            var marker="fixture-private-"+Guid.NewGuid().ToString("N");
            var literal=marker+"\"\n\\";
            var values=new List<SaveLabCustomFieldValue?>
            {
                V(text.FieldId,literal),V(amount.FieldId,"99999999999999.9999"),V(flag.FieldId,false),
                V(date.FieldId,"2024-02-29"),V(kind.FieldId,"A1")
            };
            SaveLabRequestBody Body(List<SaveLabCustomFieldValue?>? input,string? version=null,string? schemaVersion=null,string subject="Request") =>
                new(subject,"Notes",["Line"],version,input is null?null:new SaveLabCustomFieldValues(schemaVersion??kind.SchemaVersion,input));
            await Status(writer.PostAsJsonAsync(Route(org),Body(null),ct),HttpStatusCode.BadRequest,ct,"LAB_CUSTOM_FIELD_INVALID");
            foreach(var bad in new[]
            {
                values.Skip(1).ToList(),
                values.Select(v=>v!.FieldId==text.FieldId?V(text.FieldId," "):v).ToList(),
                values.Select(v=>v!.FieldId==text.FieldId?V(text.FieldId,new string('x',501)):v).ToList(),
                values.Select(v=>v!.FieldId==amount.FieldId?V(amount.FieldId,"01.20"):v).ToList(),
                values.Select(v=>v!.FieldId==amount.FieldId?V(amount.FieldId,"1e2"):v).ToList(),
                values.Select(v=>v!.FieldId==amount.FieldId?V(amount.FieldId,"1.00001"):v).ToList(),
                values.Select(v=>v!.FieldId==amount.FieldId?V(amount.FieldId,"100000000000000.0000"):v).ToList(),
                values.Select(v=>v!.FieldId==amount.FieldId?V(amount.FieldId,1.25m):v).ToList(),
                values.Select(v=>v!.FieldId==flag.FieldId?V(flag.FieldId,"false"):v).ToList(),
                values.Select(v=>v!.FieldId==date.FieldId?V(date.FieldId,"2026-02-29"):v).ToList(),
                values.Select(v=>v!.FieldId==kind.FieldId?V(kind.FieldId,"a1"):v).ToList(),
                values.Select(v=>v!.FieldId==kind.FieldId?V(kind.FieldId,null):v).ToList(),
                values.Append(V(text.FieldId,"Duplicate")).ToList(),
                values.Append(V(foreign.FieldId,"Foreign")).ToList()
            })
                await Status(writer.PostAsJsonAsync(Route(org),Body(bad),ct),HttpStatusCode.BadRequest,ct,"LAB_CUSTOM_FIELD_INVALID");
            // Direct SQL fixture calls cannot sneak duplicate or padded JSON
            // property names past the typed wire contract either.
            foreach(var malformed in new[]
            {
                $$"""[{"fieldId ":"{{text.FieldId}}","value":"x"}]""",
                $$"""[{"fieldId":"{{text.FieldId}}","fieldId":"{{text.FieldId}}","value":"x"}]""",
                $$"""[{"fieldId":"{{text.FieldId}}","value":"x","extra":false}]"""
            })
            {
                var response=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_Save",
                    new{OrganizationId=org,ActorUserId=writerId,RequestId=(long?)null,ExpectedVersion=(byte[]?)null,
                        Subject="Fixture",Notes=(string?)null,LinesJson="""["Line"]""",CorrelationId=Guid.NewGuid().ToString("N"),
                        ExpectedCustomSchemaVersion=Convert.FromHexString(kind.SchemaVersion),CustomValuesJson=malformed},
                    commandType:CommandType.StoredProcedure,cancellationToken:ct));
                response.Status.Should().Be(21);
                response.Payload.Should().BeNull();
            }
            foreach(var malformedOptions in new[] { """[{"code ":"C","label":"Invalid"}]""", """[{"code":"C","code":"D","label":"Invalid"}]""" })
            {
                var response=await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequest_CustomFields_Save",
                    new{OrganizationId=org,ActorUserId=writerId,FieldId=(long?)null,ExpectedSchemaVersion=Convert.FromHexString(kind.SchemaVersion),
                        Label="Fixture",FieldType="enum",IsRequired=false,IsActive=true,OptionsJson=malformedOptions},
                    commandType:CommandType.StoredProcedure,cancellationToken:ct));
                response.Status.Should().Be(21);
                response.Payload.Should().BeNull();
            }
            (await GetSchema(writer,org,true,ct)).SchemaVersion.Should().Be(kind.SchemaVersion);
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequests WHERE OrganizationId=@org",new{org},cancellationToken:ct))).Should().Be(0);

            var created=await Save(writer,org,null,Body(values),ct);
            var id=long.Parse(created.RequestId,CultureInfo.InvariantCulture);
            Assert.NotNull(created.CustomFields);
            created.CustomFields.SchemaVersion.Should().Be(kind.SchemaVersion);
            var returned=created.CustomFields.Values.ToDictionary(x=>x.FieldId,x=>x.Value!.Value);
            returned[text.FieldId].GetString().Should().Be(literal);
            returned[amount.FieldId].GetString().Should().Be("99999999999999.9999");
            returned[flag.FieldId].GetBoolean().Should().BeFalse();
            returned[date.FieldId].GetString().Should().Be("2024-02-29");
            returned[kind.FieldId].GetString().Should().Be("A1");
            var stored=await db.QuerySingleAsync<decimal>(new CommandDefinition("""
                SELECT DecimalValue FROM dbo.LabRequestCustomValues
                WHERE OrganizationId=@org AND RequestId=@id AND FieldId=@field
                """,new{org,id,field=long.Parse(amount.FieldId,CultureInfo.InvariantCulture)},cancellationToken:ct));
            stored.Should().Be(99999999999999.9999m);
            var hidden=await Read(reader,org,id,ct);
            hidden.Notes.Should().BeNull();
            hidden.CustomFields.Should().BeNull();
            await Status(ownReader.GetAsync(Route(org,id),ct),HttpStatusCode.NotFound,ct,"LAB_REQUEST_NOT_FOUND");

            var renamed=await Field(writer,org,text.FieldId,new(kind.SchemaVersion,"Renamed","text",true,true,[]),ct);
            await Status(writer.PutAsJsonAsync(Route(org,id),Body(values,created.Version),ct),HttpStatusCode.Conflict,ct,"LAB_CUSTOM_FIELD_SCHEMA_CONFLICT");
            var current=await Read(writer,org,id,ct);
            current.Version.Should().Be(created.Version);
            current.CustomFields!.SchemaVersion.Should().Be(renamed.SchemaVersion);
            JsonElement.DeepEquals(JsonSerializer.SerializeToElement(current.CustomFields.Values),
                JsonSerializer.SerializeToElement(created.CustomFields.Values)).Should().BeTrue();

            // Two writers using the same request and schema versions cannot
            // mix header/line/extension data from different successful writes.
            List<SaveLabCustomFieldValue?> Changed(string value)=>values.Select(v=>v!.FieldId==text.FieldId?V(text.FieldId,value):v).ToList();
            var races=await Task.WhenAll(writer.PutAsJsonAsync(Route(org,id),Body(Changed("one"),current.Version,renamed.SchemaVersion,"One"),ct),
                writer.PutAsJsonAsync(Route(org,id),Body(Changed("two"),current.Version,renamed.SchemaVersion,"Two"),ct));
            LabRequestDto winner;
            try
            {
                races.Select(x=>x.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK,HttpStatusCode.Conflict]);
                winner=(await races.Single(x=>x.StatusCode==HttpStatusCode.OK).Content.ReadFromJsonAsync<LabRequestDto>(ct))!;
                winner.CustomFields!.Values.Single(x=>x.FieldId==text.FieldId).Value!.Value.GetString()
                    .Should().Be(winner.Subject.ToLowerInvariant());
            }
            finally{foreach(var response in races)response.Dispose();}
            var beforeAudit=await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequestAudit WHERE OrganizationId=@org",new{org},cancellationToken:ct));
            await db.ExecuteAsync(new CommandDefinition($"""
                CREATE TRIGGER dbo.[{trigger}] ON dbo.LabRequestCustomValues AFTER INSERT AS
                BEGIN
                    IF EXISTS(SELECT 1 FROM inserted WHERE OrganizationId={org.ToString(CultureInfo.InvariantCulture)})
                        THROW 51043,'Custom value rollback fixture',1;
                END;
                """,cancellationToken:ct));
            try
            {
                await Status(writer.PutAsJsonAsync(Route(org,id),Body(Changed("rollback"),winner.Version,renamed.SchemaVersion,"Rollback"),ct),
                    HttpStatusCode.InternalServerError,ct,"DATABASE_ERROR");
            }
            finally{await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER IF EXISTS dbo.[{trigger}]",cancellationToken:ct));}
            var afterRollback=await Read(writer,org,id,ct);
            JsonElement.DeepEquals(JsonSerializer.SerializeToElement(afterRollback),
                JsonSerializer.SerializeToElement(winner)).Should().BeTrue();
            var afterAudit=await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequestAudit WHERE OrganizationId=@org",new{org},cancellationToken:ct));
            afterAudit.Should().Be(beforeAudit);
            var auditPayload=await db.QuerySingleAsync<string>(new CommandDefinition("SELECT (SELECT * FROM dbo.LabRequestAudit WHERE OrganizationId=@org FOR JSON PATH)",new{org},cancellationToken:ct));
            auditPayload.Should().NotContain(marker).And.NotContain("99999999999999.9999");
            var outboxPayload=await db.QuerySingleAsync<string>(new CommandDefinition("""
                SELECT (SELECT o.* FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
                    WHERE a.OrganizationId=@org FOR JSON PATH)
                """,new{org},cancellationToken:ct));
            outboxPayload.Should().NotContain(marker).And.NotContain("99999999999999.9999");

            var optional=await Field(writer,org,null,new(renamed.SchemaVersion,"Optional","text",false,true,[]),ct);
            var explicitlyAbsent=await Save(writer,org,id,Body(values.Append(V(optional.FieldId,null)).ToList(),
                winner.Version,optional.SchemaVersion,"Optional null"),ct);
            explicitlyAbsent.CustomFields!.Values.Should().NotContain(x=>x.FieldId==optional.FieldId);
            await Status(writer.PutAsJsonAsync(SchemaRoute(org,false)+"/"+optional.FieldId,
                new SaveLabCustomFieldBody(optional.SchemaVersion,"Optional","text",true,true,[]),ct),HttpStatusCode.Conflict,ct,"LAB_CUSTOM_FIELD_SCHEMA_CONFLICT");
            var filledValues=values.Select(v=>v!.FieldId==amount.FieldId?V(amount.FieldId,"-99999999999999.9999"):v)
                .Append(V(optional.FieldId,"Filled")).ToList();
            var filled=await Save(writer,org,id,Body(filledValues,explicitlyAbsent.Version,optional.SchemaVersion,"Filled"),ct);
            filled.CustomFields!.Values.Single(x=>x.FieldId==amount.FieldId).Value!.Value.GetString().Should().Be("-99999999999999.9999");
            var tightened=await Field(writer,org,optional.FieldId,new(optional.SchemaVersion,"Optional","text",true,true,[]),ct);
            var inactive=await Field(writer,org,kind.FieldId,new(tightened.SchemaVersion,"Enum","enum",true,false,[new("A1","First"),new("B2","Second")]),ct);
            var afterDeactivate=await Read(writer,org,id,ct);
            afterDeactivate.CustomFields!.Values.Should().NotContain(x=>x.FieldId==kind.FieldId);
            (await GetSchema(writer,org,true,ct)).Fields.Single(x=>x.FieldId==kind.FieldId).IsActive.Should().BeFalse();
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequestCustomValues WHERE OrganizationId=@org AND RequestId=@id AND FieldId=@field",
                new{org,id,field=long.Parse(kind.FieldId,CultureInfo.InvariantCulture)},cancellationToken:ct))).Should().Be(1);
            await Status(writer.PutAsJsonAsync(Route(org,id),Body(values,filled.Version,inactive.SchemaVersion),ct),HttpStatusCode.BadRequest,ct,"LAB_CUSTOM_FIELD_INVALID");

            var reactivated=await Field(writer,org,kind.FieldId,new(inactive.SchemaVersion,"Enum","enum",true,true,[new("A1","First"),new("B2","Second")]),ct);
            (await Read(writer,org,id,ct)).CustomFields!.Values.Single(x=>x.FieldId==kind.FieldId).Value!.Value.GetString().Should().Be("A1");

            // A trusted fixture corruption proves submit revalidates invariants
            // without exposing which sensitive required field is missing.
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.LabRequestCustomValues WHERE OrganizationId=@org AND RequestId=@id AND FieldId=@field",
                new{org,id,field=long.Parse(optional.FieldId,CultureInfo.InvariantCulture)},cancellationToken:ct));
            var submitKey=Guid.NewGuid().ToString("N");
            await Status(Submit(writer,org,id,filled.Version,submitKey,ct),HttpStatusCode.Conflict,ct,"LAB_REQUEST_CONFLICT");
            var repaired=await Save(writer,org,id,Body(filledValues,filled.Version,reactivated.SchemaVersion,"Repaired"),ct);
            using(var submitted=await Submit(writer,org,id,repaired.Version,submitKey,ct))
                submitted.StatusCode.Should().Be(HttpStatusCode.OK);

            // On an otherwise empty organization, either tightening an optional
            // field or creating an empty draft wins, never both.
            var otherVersion=foreign.SchemaVersion;
            var otherSave=new SaveLabRequestBody("Race","Notes",["Line"],null,new(otherVersion,[]));
            var schemaRace=await Task.WhenAll(writer.PostAsJsonAsync(Route(otherOrg),otherSave,ct),
                writer.PutAsJsonAsync(SchemaRoute(otherOrg,false)+"/"+foreign.FieldId,
                    new SaveLabCustomFieldBody(otherVersion,"Foreign","text",true,true,[]),ct));
            try
            {
                schemaRace.Count(x=>x.IsSuccessStatusCode).Should().Be(1);
                schemaRace.Count(x=>x.StatusCode==HttpStatusCode.Conflict).Should().Be(1);
            }
            finally{foreach(var response in schemaRace)response.Dispose();}

            // The schema count limits are authoritative SQL checks, even for
            // individually valid requests and current schema tokens.
            var limitVersion=(await GetSchema(writer,otherOrg,true,ct)).SchemaVersion;
            MutationLabCustomFieldDto? newest=null;
            for(var i=1;i<LabCustomFieldRules.MaximumActiveFields;i++)
            {
                newest=await Field(writer,otherOrg,null,new(limitVersion,$"Optional {i}","text",false,true,[]),ct);
                limitVersion=newest.SchemaVersion;
            }
            await Status(writer.PostAsJsonAsync(SchemaRoute(otherOrg,false),new SaveLabCustomFieldBody(limitVersion,"Overflow","text",false,true,[]),ct),
                HttpStatusCode.Conflict,ct,"LAB_CUSTOM_FIELD_SCHEMA_LIMIT");
            Assert.NotNull(newest);
            for(var i=LabCustomFieldRules.MaximumActiveFields;i<LabCustomFieldRules.MaximumTotalFields;i++)
            {
                var off=await Field(writer,otherOrg,newest.FieldId,new(limitVersion,"Historical","text",false,false,[]),ct);
                newest=await Field(writer,otherOrg,null,new(off.SchemaVersion,$"Optional {i}","text",false,true,[]),ct);
                limitVersion=newest.SchemaVersion;
            }
            var lastOff=await Field(writer,otherOrg,newest.FieldId,new(limitVersion,"Historical","text",false,false,[]),ct);
            await Status(writer.PostAsJsonAsync(SchemaRoute(otherOrg,false),new SaveLabCustomFieldBody(lastOff.SchemaVersion,"Total overflow","text",false,true,[]),ct),
                HttpStatusCode.Conflict,ct,"LAB_CUSTOM_FIELD_SCHEMA_LIMIT");
            (await GetSchema(writer,otherOrg,true,ct)).Fields.Should().HaveCount(LabCustomFieldRules.MaximumTotalFields);
        }
        finally
        {
            await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER IF EXISTS dbo.[{trigger}]",cancellationToken:ct));
            foreach(var scope in new[]{org,otherOrg}.Where(x=>x>0))
                await db.ExecuteAsync(new CommandDefinition("""
                    DELETE dbo.OrganizationNotifications WHERE OrganizationId=@scope;
                    DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId=@scope;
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
                    """,new{scope},cancellationToken:ct));
        }
    }

    private sealed record SqlStatus(int Status,string? Payload);

    private static SaveLabCustomFieldValue? V(string id,object? value)=>new(id, value is null?null:JsonSerializer.SerializeToElement(value));
    private static string Route(long org,long? id=null)=>$"/api/organizations/{org}/lab-requests"+(id is null?"":$"/{id}");
    private static string SchemaRoute(long org,bool administrator)=>Route(org)+"/custom-fields"+(administrator?"/admin":"");

    private static async Task<int> Register(HttpClient client,CancellationToken ct)
    {
        using var response=await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"custom-fixture-{Guid.NewGuid():N}@example.invalid",Guid.NewGuid().ToString(),"Custom","Fixture"),ct);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var account=(await response.Content.ReadFromJsonAsync<AuthResponse>(ct))!;
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",account.AccessToken);
        return account.User.Id;
    }

    private static Task<long> SeedOrg(SqlConnection db,CancellationToken ct)=>
        db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)",
            new{name=$"Custom fixture {Guid.NewGuid():N}"},cancellationToken:ct));

    private static async Task Grant(SqlConnection db,long org,int user,string[] permissions,CancellationToken ct)
    {
        var role=await db.QuerySingleAsync<long>(new CommandDefinition(
            "INSERT dbo.OrganizationRoles(OrganizationId,Name) OUTPUT INSERTED.RoleId VALUES(@org,@name)",
            new{org,name=$"Fixture {Guid.NewGuid():N}"},cancellationToken:ct));
        await db.ExecuteAsync(new CommandDefinition("""
            INSERT dbo.OrganizationMemberships VALUES(@org,@user,1);
            INSERT dbo.OrganizationMembershipRoles VALUES(@org,@user,@role);
            """,new{org,user,role},cancellationToken:ct));
        foreach(var permission in permissions)
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) VALUES(@org,@role,@permission)",
                new{org,role,permission},cancellationToken:ct));
    }

    private static async Task<LabCustomFieldSchemaDto> GetSchema(HttpClient client,long org,bool admin,CancellationToken ct)
    {
        using var response=await client.GetAsync(SchemaRoute(org,admin),ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<LabCustomFieldSchemaDto>(ct))!;
    }

    private static async Task<MutationLabCustomFieldDto> Field(HttpClient client,long org,string? id,SaveLabCustomFieldBody body,CancellationToken ct)
    {
        using var response=id is null?await client.PostAsJsonAsync(SchemaRoute(org,false),body,ct)
            :await client.PutAsJsonAsync(SchemaRoute(org,false)+"/"+id,body,ct);
        response.StatusCode.Should().Be(id is null?HttpStatusCode.Created:HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<MutationLabCustomFieldDto>(ct))!;
    }

    private static async Task<LabRequestDto> Save(HttpClient client,long org,long? id,SaveLabRequestBody body,CancellationToken ct)
    {
        using var response=id is null?await client.PostAsJsonAsync(Route(org),body,ct):await client.PutAsJsonAsync(Route(org,id),body,ct);
        response.StatusCode.Should().Be(id is null?HttpStatusCode.Created:HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<LabRequestDto>(ct))!;
    }

    private static async Task<LabRequestDto> Read(HttpClient client,long org,long id,CancellationToken ct)
    {
        using var response=await client.GetAsync(Route(org,id),ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<LabRequestDto>(ct))!;
    }

    private static async Task<HttpResponseMessage> Submit(HttpClient client,long org,long id,string version,string key,CancellationToken ct)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,Route(org,id)+"/submit");
        request.Headers.Add("Idempotency-Key",key);
        request.Content=JsonContent.Create(new SubmitLabRequestBody(version));
        return await client.SendAsync(request,ct);
    }

    private static async Task Status(Task<HttpResponseMessage> pending,HttpStatusCode expected,CancellationToken ct,string code)
    {
        using var response=await pending;
        response.StatusCode.Should().Be(expected);
        using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        json.RootElement.GetProperty("code").GetString().Should().Be(code);
    }
}
