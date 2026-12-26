using BuildingBlocks.Abstractions.Mediator;
using ResulTus;
using ResulTus.Contracts;

using Modules.LabRequests.Contracts;

namespace Modules.LabRequests.Importing;

public sealed class PreviewLabRequestImportHandler(LabRequestImportService service)
    : IRequestHandler<PreviewLabRequestImportCommand, LabRequestImportPreview>
{
    public async ValueTask<Result<LabRequestImportPreview, RequestError>> Handle(
        PreviewLabRequestImportCommand request, CancellationToken cancellationToken) =>
        (await service.PreviewAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class CommitLabRequestImportHandler(LabRequestImportService service)
    : IRequestHandler<CommitLabRequestImportCommand, LabRequestImportReceipt>
{
    public async ValueTask<Result<LabRequestImportReceipt, RequestError>> Handle(
        CommitLabRequestImportCommand request, CancellationToken cancellationToken) =>
        (await service.CommitAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class PreviewLabRequestImportValidator : ContractValidator<PreviewLabRequestImportCommand>
{
    public PreviewLabRequestImportValidator()
    {
        RuleFor(x => x.OrganizationId).GreaterThan(0);
        RuleFor(x => x.DocumentId).Must(id => id != Guid.Empty);
    }
}

public sealed class CommitLabRequestImportValidator : ContractValidator<CommitLabRequestImportCommand>
{
    public CommitLabRequestImportValidator()
    {
        RuleFor(x => x.OrganizationId).GreaterThan(0);
        RuleFor(x => x.PreviewId).Must(id => id != Guid.Empty);
    }
}
