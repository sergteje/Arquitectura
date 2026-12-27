using System.Text.Json;
using BuildingBlocks.Abstractions.Identity;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Features;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabCustomFieldRulesTests
{
    private static SaveLabCustomFieldBody Schema(string type = "enum") =>
        new(LabCustomFieldRules.EmptySchemaVersion, "Source", type, false, true,
            type == "enum" ? [new("A-01", "First"), new("b_02", "Second")] : []);

    [Fact]
    public void SchemaBody_RejectsInvalidShapeWithoutThrowing()
    {
        Assert.True(LabCustomFieldRules.IsSchemaBody(Schema(), creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(null, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { SchemaVersion = "1" }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { Label = " " }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { Label = new('x', 121) }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { Type = "text " }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { Required = null }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { IsActive = null }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { IsActive = false }, creating: true));
        Assert.True(LabCustomFieldRules.IsSchemaBody(Schema() with { IsActive = false }, creating: false));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { Options = null }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { Options = [] }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { Options = [null] }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { Options = [new("-A", "Invalid")] }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { Options = [new("A.", "Invalid")] }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { Options = [new("A", "First"), new("a", "Duplicate")] }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { Options = [new("A", " ")] }, creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema() with { Options = Enumerable.Range(1, 21).Select(i => (SaveLabCustomFieldOption?)new(i.ToString(), "Option")).ToList() }, creating: true));
        foreach (var type in new[] { "text", "decimal", "boolean", "date" })
            Assert.True(LabCustomFieldRules.IsSchemaBody(Schema(type), creating: true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(Schema("text") with { Options = [new("A", "Invalid")] }, creating: true));
    }

    [Fact]
    public void ValuesBody_BoundsWireTypesIdentifiersAndDuplicatesWithoutReadingSchema()
    {
        Assert.True(LabCustomFieldRules.IsValuesBody(null)); // legacy empty-schema client
        var valid = new SaveLabCustomFieldValues(LabCustomFieldRules.EmptySchemaVersion,
            [new("9223372036854775807", JsonSerializer.SerializeToElement("99999999999999.9999")),
             new("9223372036854775806", JsonSerializer.SerializeToElement(false)),
             new("3", null), new("4", JsonSerializer.SerializeToElement("2024-02-29"))]);
        Assert.True(LabCustomFieldRules.IsValuesBody(valid));
        Assert.False(LabCustomFieldRules.IsValuesBody(valid with { SchemaVersion = null }));
        Assert.False(LabCustomFieldRules.IsValuesBody(valid with { Values = null }));
        Assert.False(LabCustomFieldRules.IsValuesBody(valid with { Values = [null] }));
        Assert.False(LabCustomFieldRules.IsValuesBody(valid with { Values = [new("01", null)] }));
        Assert.False(LabCustomFieldRules.IsValuesBody(valid with { Values = [new("9223372036854775808", null)] }));
        Assert.False(LabCustomFieldRules.IsValuesBody(valid with { Values = [new("0", null)] }));
        Assert.False(LabCustomFieldRules.IsValuesBody(valid with { Values = [new("1", null),new("1", null)] }));
        Assert.False(LabCustomFieldRules.IsValuesBody(valid with { Values = [new("1", JsonSerializer.SerializeToElement(1.25m))] }));
        Assert.False(LabCustomFieldRules.IsValuesBody(valid with { Values = [new("1", JsonSerializer.SerializeToElement(new { text = "bad" }))] }));
        Assert.False(LabCustomFieldRules.IsValuesBody(valid with { Values = [new("1", JsonSerializer.SerializeToElement(new string('x', 501)))] }));
        Assert.False(LabCustomFieldRules.IsValuesBody(valid with { Values = Enumerable.Range(1,17).Select(i => (SaveLabCustomFieldValue?)new(i.ToString(),null)).ToList() }));
    }
    [Fact]
    public void SensitiveCustomRecordsDoNotFormatValuesAndGrantIsExplicit()
    {
        var privateValue=JsonSerializer.SerializeToElement("fixture-private-value");
        Assert.Equal(nameof(SaveLabCustomFieldValue),new SaveLabCustomFieldValue("1",privateValue).ToString());
        Assert.Equal(nameof(LabCustomFieldValueDto),new LabCustomFieldValueDto("1",privateValue).ToString());
        var definition=Schema() with { Label="fixture-private-label" };
        Assert.Equal(nameof(SaveLabCustomFieldBody),definition.ToString());
        Assert.True(OrganizationPermissionCodes.IsKnown("requests.customFields.manage"));
        Assert.False(OrganizationPermissionCodes.IsKnown("requests.customfields.manage"));
    }

    [Fact]
    public void WireBoundsAcceptExactMaximumsAndRejectMixedInvalidEntries()
    {
        var maxCode=new string('A',32);
        var one=Schema() with {Label=new string('x',LabCustomFieldRules.MaximumLabelLength),
            Options=[new(maxCode,"Label")]};
        Assert.True(LabCustomFieldRules.IsSchemaBody(one,creating:true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(one with {Options=[new(maxCode+"B","Label")]},creating:true));
        var options=Enumerable.Range(1,LabCustomFieldRules.MaximumOptions)
            .Select(i=>(SaveLabCustomFieldOption?)new SaveLabCustomFieldOption("A"+i,"Label")).ToList();
        Assert.True(LabCustomFieldRules.IsSchemaBody(one with {Options=options},creating:true));
        Assert.False(LabCustomFieldRules.IsSchemaBody(one with {Options=[new("A","Valid"),new("B"," ")]},creating:true));

        var explicitNull=JsonSerializer.SerializeToElement<object?>(null);
        var values=Enumerable.Range(1,LabCustomFieldRules.MaximumActiveFields)
            .Select(i=>(SaveLabCustomFieldValue?)new SaveLabCustomFieldValue(i.ToString(),
                i==1?JsonSerializer.SerializeToElement(new string('x',LabCustomFieldRules.MaximumTextLength)):explicitNull)).ToList();
        var body=new SaveLabCustomFieldValues(LabCustomFieldRules.EmptySchemaVersion,values);
        Assert.True(LabCustomFieldRules.IsValuesBody(body));
        Assert.False(LabCustomFieldRules.IsValuesBody(body with {Values=[values[0],new("01",null)]}));
    }

    private const string PopulatedSchemaVersion="0000000000000001";

    private static LabCustomFieldDto ProjectionField(int id,bool active=true,string type="text") =>
        new(id.ToString(),"Field",type,false,active,[]);

    [Fact]
    public void SchemaProjectionDistinguishesActiveAndTotalLimitsWithCanonicalVersion()
    {
        var active=Enumerable.Range(1,LabCustomFieldRules.MaximumActiveFields)
            .Select(i=>ProjectionField(i)).ToList();
        var inactive=Enumerable.Range(LabCustomFieldRules.MaximumActiveFields+1,
            LabCustomFieldRules.MaximumTotalFields-LabCustomFieldRules.MaximumActiveFields)
            .Select(i=>ProjectionField(i,active:false)).ToList();
        var schema=new LabCustomFieldSchemaDto(PopulatedSchemaVersion,active);

        Assert.True(LabCustomFieldRules.IsSchemaProjection(new(LabCustomFieldRules.EmptySchemaVersion,[]),includeInactive:false));
        Assert.False(LabCustomFieldRules.IsSchemaProjection(schema with {SchemaVersion=LabCustomFieldRules.EmptySchemaVersion},includeInactive:false));
        Assert.True(LabCustomFieldRules.IsSchemaProjection(schema,includeInactive:false));
        Assert.True(LabCustomFieldRules.IsSchemaProjection(schema with {Fields=[..active,..inactive]},includeInactive:true));
        Assert.True(LabCustomFieldRules.IsSchemaProjection(schema with {Fields=inactive},includeInactive:true));
        Assert.False(LabCustomFieldRules.IsSchemaProjection(schema with {Fields=[..active,ProjectionField(17)]},includeInactive:true));
        Assert.False(LabCustomFieldRules.IsSchemaProjection(schema with {Fields=[..active,..inactive,ProjectionField(33,active:false)]},includeInactive:true));
        Assert.False(LabCustomFieldRules.IsSchemaProjection(schema with {Fields=[..active,..inactive]},includeInactive:false));
        Assert.False(LabCustomFieldRules.IsSchemaProjection(schema with {Fields=[active[0],inactive[0]]},includeInactive:false));
        Assert.False(LabCustomFieldRules.IsSchemaProjection(schema with {Fields=[active[0],ProjectionField(2) with {Label=" "}]},includeInactive:false));
    }

    [Fact]
    public void ProjectionValidatesEveryFieldOptionAndWireValue()
    {
        var text=ProjectionField(1);
        var options=Enumerable.Range(1,LabCustomFieldRules.MaximumOptions)
            .Select(i=>new LabCustomFieldOptionDto("A"+i,"Label")).ToList();
        var choice=ProjectionField(2,type:"enum") with {Options=options};
        var schema=new LabCustomFieldSchemaDto(PopulatedSchemaVersion,[text,choice]);
        Assert.True(LabCustomFieldRules.IsSchemaProjection(schema,includeInactive:false));
        Assert.True(LabCustomFieldRules.IsSchemaProjection(schema with {Fields=[choice with {Options=[options[0]]}]},includeInactive:false));
        Assert.False(LabCustomFieldRules.IsSchemaProjection(schema with {Fields=[text with {Options=[options[0]]}]},includeInactive:false));
        Assert.False(LabCustomFieldRules.IsSchemaProjection(schema with {Fields=[choice with {Options=[]}]},includeInactive:false));
        Assert.False(LabCustomFieldRules.IsSchemaProjection(schema with {Fields=[choice with {Options=[..options,new("Z","Extra")]}]},includeInactive:false));
        Assert.False(LabCustomFieldRules.IsSchemaProjection(schema with {Fields=[choice with {Options=[options[0],new("B"," ")]}]},includeInactive:false));

        var explicitNull=JsonSerializer.SerializeToElement<object?>(null);
        var values=Enumerable.Range(1,LabCustomFieldRules.MaximumActiveFields)
            .Select(i=>new LabCustomFieldValueDto(i.ToString(),i==1?
                JsonSerializer.SerializeToElement(new string('x',LabCustomFieldRules.MaximumTextLength)):explicitNull)).ToList();
        var projection=new LabCustomFieldValuesDto(PopulatedSchemaVersion,values);
        Assert.True(LabCustomFieldRules.IsValuesProjection(null));
        Assert.True(LabCustomFieldRules.IsValuesProjection(projection));
        Assert.False(LabCustomFieldRules.IsValuesProjection(projection with {SchemaVersion=LabCustomFieldRules.EmptySchemaVersion}));
        Assert.False(LabCustomFieldRules.IsValuesProjection(projection with {SchemaVersion="invalid"}));
        Assert.False(LabCustomFieldRules.IsValuesProjection(projection with {Values=[values[0],new("01",null)]}));
        Assert.False(LabCustomFieldRules.IsValuesProjection(projection with {Values=[values[0],null!]}));
    }
}
