using BuildingBlocks.Abstractions.Documents;
using ResulTus;

namespace Modules.Documents.Infrastructure.Persistence;

public sealed class DocumentTraceScope(IPrivateDocumentFileStore files):IDocumentTraceScope
{
    public Result<Guid> ScopeId=>files.ScopeId;
}
