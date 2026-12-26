using System.Text.Json;
using FluentAssertions;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Infrastructure.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class LabCustomFieldRepositoryTests
{
    private const long Org=9007199254740993L,Field=9007199254741001L;
    private const string Version="AABBCCDDEEFF0011";
    private const string Schema="""
        {"schemaVersion":"AABBCCDDEEFF0011","fields":[{"fieldId":"9007199254741001","label":"Fixture","type":"enum","required":false,"isActive":true,"options":[{"code":"A","label":"First"}]}]}
        """;
    private const string Detail="""
        {"organizationId":"9007199254740993","requestId":"9007199254741001","subject":"Fixture","notes":null,"state":"draft","version":"AABBCCDDEEFF0011","createdAtUtc":"2026-12-26T00:00:00Z","updatedAtUtc":"2026-12-26T00:00:00Z","lines":[{"lineNumber":1,"text":"First"}],"customFields":{"schemaVersion":"AABBCCDDEEFF0011","values":[{"fieldId":"9007199254741001","value":"99999999999999.9999"}]}}
        """;

    [Theory]
    [InlineData(20,"LAB_CUSTOM_FIELD_SCHEMA_CONFLICT")]
    [InlineData(21,"LAB_CUSTOM_FIELD_INVALID")]
    [InlineData(22,"LAB_CUSTOM_FIELD_NOT_FOUND")]
    [InlineData(23,"LAB_CUSTOM_FIELD_SCHEMA_LIMIT")]
    public async Task MapsSchemaResults(int status,string code)
    {
        var ct=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(status,null);
        var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
        (await repository.GetCustomFieldsAsync(42,Org,false,ct)).ShouldFail().Code.Should().Be(code);
    }

    [Fact]
    public async Task ContractsPreserveSchemaVersionAndFullTypedValues()
    {
        var ct=TestContext.Current.CancellationToken;
        using(var fixture=new LabRequestSqlFixture(0,Schema))
        {
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            var schema=(await repository.GetCustomFieldsAsync(42,Org,true,ct)).ShouldSucceed();
            schema.Fields.Single().FieldId.Should().Be(Field.ToString());
            fixture.AssertCommand("dbo.sp_LabRequest_CustomFields_Read",Org,42);
            fixture.Value("IncludeInactive").Should().Be(true);
        }
        using(var fixture=new LabRequestSqlFixture(0,"""{"schemaVersion":"AABBCCDDEEFF0011","fieldId":"9007199254741001"}"""))
        {
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            var body=new SaveLabCustomFieldBody(Version,"Fixture","enum",false,true,[new("A","First")]);
            (await repository.SaveCustomFieldAsync(42,Org,Field,Convert.FromHexString(Version),body,ct)).ShouldSucceed().FieldId.Should().Be(Field.ToString());
            fixture.AssertCommand("dbo.sp_LabRequest_CustomFields_Save",Org,42);
            fixture.Value("FieldId").Should().Be(Field);
            fixture.Value("ExpectedSchemaVersion").Should().BeEquivalentTo(Convert.FromHexString(Version));
            fixture.Value("OptionsJson").Should().Be("""[{"code":"A","label":"First"}]""");
        }
        using(var fixture=new LabRequestSqlFixture(0,Detail))
        {
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            var custom=new SaveLabCustomFieldValues(Version,[new(Field.ToString(),JsonSerializer.SerializeToElement("99999999999999.9999"))]);
            var saved=(await repository.SaveAsync(42,Org,Field,Convert.FromHexString(Version),new("Fixture",null,["Line"],Version,custom),ct)).ShouldSucceed();
            saved.CustomFields!.Values.Single().Value!.Value.GetString().Should().Be("99999999999999.9999");
            fixture.AssertCommand("dbo.sp_LabRequest_Save",Org,42);
            fixture.Value("ExpectedCustomSchemaVersion").Should().BeEquivalentTo(Convert.FromHexString(Version));
            fixture.Value("CustomValuesJson").Should().Be("""[{"fieldId":"9007199254741001","value":"99999999999999.9999"}]""");
            var invalid=custom with { Values=[new(Field.ToString(),JsonSerializer.SerializeToElement(1))] };
            (await repository.SaveAsync(42,Org,Field,Convert.FromHexString(Version),new("Fixture",null,["Line"],Version,invalid),ct))
                .ShouldFail().Code.Should().Be("LAB_CUSTOM_FIELD_INVALID");
        }
    }

    [Theory]
    [InlineData("fieldId","9007199254741001","01")]
    [InlineData("type","enum","script")]
    [InlineData("schemaVersion","AABBCCDDEEFF0011","bad")]
    [InlineData("code","A","_bad")]
    public async Task RejectsMalformedSchemaProjection(string property,string original,string replacement)
    {
        var ct=TestContext.Current.CancellationToken;
        var payload=Schema.Replace($"\"{property}\":\"{original}\"",$"\"{property}\":\"{replacement}\"");
        using var fixture=new LabRequestSqlFixture(0,payload);
        var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
        (await repository.GetCustomFieldsAsync(42,Org,false,ct)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
    }

    [Fact]
    public async Task RejectsUnrelatedReceiptAndMalformedValueProjection()
    {
        var ct=TestContext.Current.CancellationToken;
        using(var fixture=new LabRequestSqlFixture(0,"""{"schemaVersion":"AABBCCDDEEFF0011","fieldId":"9007199254741002"}"""))
        {
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            var body=new SaveLabCustomFieldBody(Version,"Fixture","text",false,true,[]);
            (await repository.SaveCustomFieldAsync(42,Org,Field,Convert.FromHexString(Version),body,ct)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
        using(var fixture=new LabRequestSqlFixture(0,Detail.Replace("\"value\":\"99999999999999.9999\"","\"value\":123")))
        {
            var repository=new LabRequestRepository(fixture.ConnectionFactory,new RecordingLogger<LabRequestRepository>());
            (await repository.GetAsync(42,Org,Field,ct)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        }
    }
}
