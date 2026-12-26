using ResulTus;

namespace BuildingBlocks.Abstractions.Jobs;

/// <summary>Read-model capability for the currently enabled private PDF job storage scope.</summary>
/// <remarks>Only the opaque scope identifier is exposed. No filesystem, document reader, or mutation grant.</remarks>
public interface IPdfReportJobScope
{
    Result<Guid> ScopeId { get; }
}
