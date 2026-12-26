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
}
