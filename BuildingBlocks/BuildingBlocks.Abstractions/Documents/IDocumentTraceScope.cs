using ResulTus;

namespace BuildingBlocks.Abstractions.Documents;

/// <summary>Internal partition identity for scoped SQL document associations.</summary>
/// <remarks>Does not confer authorization, expose file paths, or permit opening/deleting bytes.
/// Callers still enforce actor, organization, permission, ownership and current resource access in SQL.</remarks>
public interface IDocumentTraceScope
{
    Result<Guid> ScopeId { get; }
}
