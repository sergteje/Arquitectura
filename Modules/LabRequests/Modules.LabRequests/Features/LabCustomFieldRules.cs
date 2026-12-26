using System.Globalization;
using System.Text.Json;
using Modules.LabRequests.Contracts;

namespace Modules.LabRequests.Features;

public static class LabCustomFieldRules
{
    public const int MaximumActiveFields = 16;
    public const int MaximumTotalFields = 32;
    public const int MaximumOptions = 20;
    public const int MaximumLabelLength = 120;
    public const int MaximumTextLength = 500;
    public const string EmptySchemaVersion = "0000000000000000";

    public static bool IsCanonicalFieldId(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
        && id > 0 && value == id.ToString(CultureInfo.InvariantCulture);

    public static bool IsType(string? type) => type is "text" or "decimal" or "boolean" or "date" or "enum";
    public static bool IsLabel(string? label) => !string.IsNullOrWhiteSpace(label) && label.Length <= MaximumLabelLength;

    public static bool IsOptionCode(string? code) => code is { Length: >= 1 and <= 32 }
        && char.IsAsciiLetterOrDigit(code[0])
        && code.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');

    public static bool IsSchemaBody(SaveLabCustomFieldBody? body, bool creating)
    {
        if (body is null || !LabRequestRules.IsVersion(body.SchemaVersion) || !IsLabel(body.Label)
            || !IsType(body.Type) || body.Required is null || body.IsActive is null
            || (creating && body.IsActive != true) || body.Options is null)
            return false;
        if (body.Type != "enum") return body.Options.Count == 0;
        return body.Options.Count is >= 1 and <= MaximumOptions
            && body.Options.All(option => option is not null && IsOptionCode(option.Code) && IsLabel(option.Label))
            && body.Options.Select(option => option!.Code!).Distinct(StringComparer.OrdinalIgnoreCase).Count() == body.Options.Count;
    }

    // Schema-specific type/required checks occur under the SQL schema lock.
    // These are only fixed wire bounds, not a stale pre-read of definitions.
    public static bool IsValuesBody(SaveLabCustomFieldValues? body) => body is null
        || LabRequestRules.IsVersion(body.SchemaVersion) && body.Values is { Count: <= MaximumActiveFields }
        && body.Values.All(value => value is not null && IsCanonicalFieldId(value.FieldId) && IsWireValue(value.Value))
        && body.Values.Select(value => value!.FieldId!).Distinct(StringComparer.Ordinal).Count() == body.Values.Count;

    public static bool IsSchemaProjection(LabCustomFieldSchemaDto schema, bool includeInactive) =>
        LabRequestRules.IsVersion(schema.SchemaVersion) && schema.Fields is not null
        && schema.Fields.Count <= (includeInactive ? MaximumTotalFields : MaximumActiveFields)
        && (schema.Fields.Count == 0 || schema.SchemaVersion != EmptySchemaVersion)
        && schema.Fields.Count(field => field?.IsActive == true) <= MaximumActiveFields
        && schema.Fields.All(field => field is not null && IsCanonicalFieldId(field.FieldId) && IsLabel(field.Label)
            && IsType(field.Type) && (includeInactive || field.IsActive) && field.Options is not null
            && (field.Type == "enum" ? field.Options.Count is >= 1 and <= MaximumOptions : field.Options.Count == 0)
            && field.Options.All(option => option is not null && IsOptionCode(option.Code) && IsLabel(option.Label))
            && field.Options.Select(option => option.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count() == field.Options.Count)
        && schema.Fields.Select(field => field.FieldId).Distinct(StringComparer.Ordinal).Count() == schema.Fields.Count;

    public static bool IsValuesProjection(LabCustomFieldValuesDto? values) => values is null
        || LabRequestRules.IsVersion(values.SchemaVersion) && values.SchemaVersion != EmptySchemaVersion
        && values.Values is { Count: <= MaximumActiveFields }
        && values.Values.All(value => value is not null && IsCanonicalFieldId(value.FieldId) && IsWireValue(value.Value))
        && values.Values.Select(value => value.FieldId).Distinct(StringComparer.Ordinal).Count() == values.Values.Count;

    private static bool IsWireValue(JsonElement? value) => value is null || (value.Value.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.True or JsonValueKind.False => true,
        JsonValueKind.String => value.Value.GetString() is { Length: <= MaximumTextLength },
        _ => false
    });
}
