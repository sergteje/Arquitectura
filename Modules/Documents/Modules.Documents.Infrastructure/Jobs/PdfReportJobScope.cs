using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Jobs;
using ResulTus;

namespace Modules.Documents.Infrastructure.Jobs;

internal sealed class PdfReportJobScope(IPrivateDocumentFileStore files) : IPdfReportJobScope
{
    public Result<Guid> ScopeId => files.ScopeId;
}
