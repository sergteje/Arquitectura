using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using ResulTus.Contracts;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.LabRequests.Features;

public sealed class LabRequestTraceService(ICurrentUser currentUser,ILabRequestTraceRepository repository)
{
    private Result<int> Actor(long organizationId,long requestId) =>
        (currentUser.IsAuthenticated && currentUser.UserId is { } id && id>0
            ? Result<int>.Success(id):Result<int>.Failure(CommonErrors.AuthRequired()))
        .Ensure(_=>organizationId>0,()=>LabRequestErrors.ScopeRequired())
        .Ensure(_=>requestId>0,()=>LabRequestErrors.Invalid());

    public Task<Result<LabRequestTraceDto>> Read(GetLabRequestTraceQuery query,CancellationToken token) =>
        Actor(query.OrganizationId,query.RequestId).Match(
            actor=>repository.ExecuteAsync(actor,query.OrganizationId,query.RequestId,"read",null,null,null,null,null,token),
            error=>Task.FromResult(Result<LabRequestTraceDto>.Failure(error)));

    public Task<Result<LabRequestTraceDto>> Link(LinkLabRequestCommand command,CancellationToken token) =>
        Actor(command.OrganizationId,command.RequestId)
            .Ensure(_=>command.OtherId>0 && command.OtherId!=command.RequestId && command.Body is { Kind:"related" or "predecessor" or "replacement" }
                && LabRequestRules.IsVersion(command.Body.Version) && LabRequestRules.IsVersion(command.Body.OtherVersion),()=>LabRequestErrors.Invalid())
            .Match(actor=>repository.ExecuteAsync(actor,command.OrganizationId,command.RequestId,"link",command.OtherId,command.Body.Kind,
                Convert.FromHexString(command.Body.Version!),Convert.FromHexString(command.Body.OtherVersion!),null,token),
                error=>Task.FromResult(Result<LabRequestTraceDto>.Failure(error)));

    public Task<Result<LabRequestTraceDto>> Attach(AttachLabRequestCommand command,CancellationToken token) =>
        Actor(command.OrganizationId,command.RequestId)
            .Ensure(_=>command.DocumentId!=Guid.Empty && command.Body is not null && LabRequestRules.IsVersion(command.Body.Version),()=>LabRequestErrors.Invalid())
            .Match(actor=>repository.ExecuteAsync(actor,command.OrganizationId,command.RequestId,"attach",null,null,
                Convert.FromHexString(command.Body.Version!),null,command.DocumentId,token),
                error=>Task.FromResult(Result<LabRequestTraceDto>.Failure(error)));
}
public sealed class GetLabRequestTraceHandler(LabRequestTraceService service):IRequestHandler<GetLabRequestTraceQuery,LabRequestTraceDto>
{
    public async ValueTask<Result<LabRequestTraceDto,RequestError>> Handle(GetLabRequestTraceQuery request,CancellationToken token) =>
        (await service.Read(request,token)).ToRequestResult();
}
public sealed class LinkLabRequestHandler(LabRequestTraceService service):IRequestHandler<LinkLabRequestCommand,LabRequestTraceDto>
{
    public async ValueTask<Result<LabRequestTraceDto,RequestError>> Handle(LinkLabRequestCommand request,CancellationToken token) =>
        (await service.Link(request,token)).ToRequestResult();
}
public sealed class AttachLabRequestHandler(LabRequestTraceService service):IRequestHandler<AttachLabRequestCommand,LabRequestTraceDto>
{
    public async ValueTask<Result<LabRequestTraceDto,RequestError>> Handle(AttachLabRequestCommand request,CancellationToken token) =>
        (await service.Attach(request,token)).ToRequestResult();
}


public sealed class GetLabRequestTraceValidator:ContractValidator<GetLabRequestTraceQuery>
{
    public GetLabRequestTraceValidator()=>RuleFor(x=>x.RequestId).GreaterThan(0);
}
public sealed class LinkLabRequestValidator:ContractValidator<LinkLabRequestCommand>
{
    public LinkLabRequestValidator()
    {
        RuleFor(x=>x.RequestId).GreaterThan(0);
        RuleFor(x=>x.OtherId).GreaterThan(0);
        RuleFor(x=>x.Body).NotNull();
        When(x=>x.Body is not null,()=>
        {
            RuleFor(x=>x.Body.Kind).Must(kind=>kind is "related" or "predecessor" or "replacement");
            RuleFor(x=>x.Body.Version).Must(LabRequestRules.IsVersion);
            RuleFor(x=>x.Body.OtherVersion).Must(LabRequestRules.IsVersion);
        });
    }
}
public sealed class AttachLabRequestValidator:ContractValidator<AttachLabRequestCommand>
{
    public AttachLabRequestValidator()
    {
        RuleFor(x=>x.RequestId).GreaterThan(0);
        RuleFor(x=>x.DocumentId).Must(id=>id!=Guid.Empty);
        RuleFor(x=>x.Body).NotNull();
        When(x=>x.Body is not null,()=>RuleFor(x=>x.Body.Version).Must(LabRequestRules.IsVersion));
    }
}
