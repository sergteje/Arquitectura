using System.Text.Json;
using BuildingBlocks.Abstractions.Mediator;

namespace Modules.LabRequests.Contracts;

public sealed record LabCustomFieldOptionDto(string Code, string Label);
public sealed record LabCustomFieldDto(string FieldId, string Label, string Type, bool Required,
    bool IsActive, List<LabCustomFieldOptionDto> Options);
public sealed record LabCustomFieldSchemaDto(string SchemaVersion, List<LabCustomFieldDto> Fields);
public sealed record MutationLabCustomFieldDto(string SchemaVersion, string FieldId);

// JsonElement preserves the exact wire kind: string/boolean/null. Numeric
// decimals are intentionally strings, so the browser never rounds BIGINT or
// decimal(18,4) values. SQL checks each value against the locked field type.
public sealed record LabCustomFieldValueDto(string FieldId, JsonElement? Value)
{
    public override string ToString() => nameof(LabCustomFieldValueDto);
}
public sealed record LabCustomFieldValuesDto(string SchemaVersion, List<LabCustomFieldValueDto> Values);
public sealed record SaveLabCustomFieldValue(string? FieldId, JsonElement? Value)
{
    public override string ToString() => nameof(SaveLabCustomFieldValue);
}
public sealed record SaveLabCustomFieldValues(string? SchemaVersion, List<SaveLabCustomFieldValue?>? Values);
public sealed record SaveLabCustomFieldOption(string? Code, string? Label);
public sealed record SaveLabCustomFieldBody(string? SchemaVersion, string? Label, string? Type,
    bool? Required, bool? IsActive, List<SaveLabCustomFieldOption?>? Options)
{
    public override string ToString() => nameof(SaveLabCustomFieldBody);
}

public sealed record GetLabCustomFieldSchemaQuery(long OrganizationId, bool IncludeInactive) : IQuery<LabCustomFieldSchemaDto>;
public sealed record CreateLabCustomFieldCommand(long OrganizationId, SaveLabCustomFieldBody Body) : ICommand<MutationLabCustomFieldDto>;
public sealed record UpdateLabCustomFieldCommand(long OrganizationId, long FieldId, SaveLabCustomFieldBody Body) : ICommand<MutationLabCustomFieldDto>;
