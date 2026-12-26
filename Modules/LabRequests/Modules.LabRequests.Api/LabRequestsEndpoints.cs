using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Modules.LabRequests.Contracts;

namespace Modules.LabRequests.Api;

public static class LabRequestsEndpoints
{
    public static IEndpointRouteBuilder MapLabRequestsEndpoints(this IEndpointRouteBuilder app,bool importEnabled=false)
    {
        var group = app.MapGroup("/api/organizations/{organizationId:long}/lab-requests")
            .WithTags("Laboratory requests").RequireAuthorization().RequireRateLimiting("read");

        group.MapGet("/", async (long organizationId, [FromQuery] int? page, [FromQuery] int? pageSize, ISender sender, CancellationToken token) =>
            (await sender.Send(new ListLabRequestsQuery(organizationId, page ?? 1, pageSize ?? 20), token)).ToHttpResult())
            .Produces<LabRequestPage>().ProducesProblem(400).ProducesProblem(403).ProducesProblem(404);

        group.MapGet("/audit", async (long organizationId, [FromQuery] long? requestId, [FromQuery] int? actorUserId,
            [FromQuery] string? action, [FromQuery] int? page, [FromQuery] int? pageSize, ISender sender, CancellationToken token) =>
            (await sender.Send(new ListLabRequestAuditQuery(organizationId, requestId, actorUserId, action, page ?? 1, pageSize ?? 20), token)).ToHttpResult())
            .Produces<LabRequestAuditPage>().ProducesProblem(400).ProducesProblem(403).ProducesProblem(404);

        group.MapGet("/{requestId:long}", async (long organizationId, long requestId, ISender sender, CancellationToken token) =>
            (await sender.Send(new GetLabRequestQuery(organizationId, requestId), token)).ToHttpResult())
            .Produces<LabRequestDto>().ProducesProblem(400).ProducesProblem(403).ProducesProblem(404);

        group.MapGet("/{requestId:long}/history", async (long organizationId, long requestId, [FromQuery] int? page,
            [FromQuery] int? pageSize, ISender sender, CancellationToken token) =>
            (await sender.Send(new GetLabRequestHistoryQuery(organizationId, requestId, page ?? 1, pageSize ?? 20), token)).ToHttpResult())
            .Produces<LabRequestHistoryPage>().ProducesProblem(400).ProducesProblem(403).ProducesProblem(404);

        group.MapGet("/{requestId:long}/trace",async (long organizationId,long requestId,ISender sender,CancellationToken token)=>
            (await sender.Send(new GetLabRequestTraceQuery(organizationId,requestId),token)).ToHttpResult()).Produces<LabRequestTraceDto>();
        group.MapPost("/{requestId:long}/links/{otherId:long}",async (long organizationId,long requestId,long otherId,LinkLabRequestBody body,ISender sender,CancellationToken token)=>
            (await sender.Send(new LinkLabRequestCommand(organizationId,requestId,otherId,body),token)).ToHttpResult())
            .RequireRateLimiting("write").Produces<LabRequestTraceDto>().ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);
        if(importEnabled)
            group.MapPost("/{requestId:long}/attachments/{documentId:guid}",async (long organizationId,long requestId,Guid documentId,AttachLabRequestBody body,ISender sender,CancellationToken token)=>
                (await sender.Send(new AttachLabRequestCommand(organizationId,requestId,documentId,body),token)).ToHttpResult())
                .RequireRateLimiting("write").Produces<LabRequestTraceDto>().ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);

        group.MapPost("/", async (long organizationId, SaveLabRequestBody body, ISender sender, CancellationToken token) =>
        {
            var result = await sender.Send(new CreateLabRequestCommand(organizationId, body), token);
            return result.Match<IResult>(value => Results.Created($"/api/organizations/{value.OrganizationId}/lab-requests/{value.RequestId}", value),
                error => error.ToProblemHttpResult());
        }).RequireRateLimiting("write").Produces<LabRequestDto>(201)
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);

        group.MapPut("/{requestId:long}", async (long organizationId, long requestId, SaveLabRequestBody body, ISender sender, CancellationToken token) =>
            (await sender.Send(new UpdateLabRequestCommand(organizationId, requestId, body), token)).ToHttpResult())
            .RequireRateLimiting("write").Produces<LabRequestDto>()
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);

        group.MapPost("/{requestId:long}/submit", async (long organizationId, long requestId,
            [FromHeader(Name = "Idempotency-Key")] string? key, SubmitLabRequestBody body,
            ISender sender, CancellationToken token) =>
            (await sender.Send(new SubmitLabRequestCommand(organizationId, requestId, key, body), token)).ToHttpResult())
            .RequireRateLimiting("write").Produces<LabRequestSubmissionDto>()
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);

        group.MapGet("/custom-fields", async (long organizationId, ISender sender, CancellationToken token) =>
            (await sender.Send(new GetLabCustomFieldSchemaQuery(organizationId, false), token)).ToHttpResult())
            .Produces<LabCustomFieldSchemaDto>().ProducesProblem(400).ProducesProblem(403).ProducesProblem(404);

        group.MapGet("/custom-fields/admin", async (long organizationId, ISender sender, CancellationToken token) =>
            (await sender.Send(new GetLabCustomFieldSchemaQuery(organizationId, true), token)).ToHttpResult())
            .Produces<LabCustomFieldSchemaDto>().ProducesProblem(400).ProducesProblem(403).ProducesProblem(404);

        group.MapPost("/custom-fields", async (long organizationId, SaveLabCustomFieldBody body, ISender sender, CancellationToken token) =>
        {
            var result = await sender.Send(new CreateLabCustomFieldCommand(organizationId, body), token);
            return result.Match<IResult>(value => Results.Created($"/api/organizations/{organizationId}/lab-requests/custom-fields/{value.FieldId}", value),
                error => error.ToProblemHttpResult());
        }).RequireRateLimiting("write").Produces<MutationLabCustomFieldDto>(201)
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);

        group.MapPut("/custom-fields/{fieldId:long}", async (long organizationId, long fieldId, SaveLabCustomFieldBody body, ISender sender, CancellationToken token) =>
            (await sender.Send(new UpdateLabCustomFieldCommand(organizationId, fieldId, body), token)).ToHttpResult())
            .RequireRateLimiting("write").Produces<MutationLabCustomFieldDto>()
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);
        if (importEnabled)
        {
            group.MapPost("/imports/{documentId:guid}/preview",
                async (long organizationId, Guid documentId, ISender sender, CancellationToken token) =>
                    (await sender.Send(new PreviewLabRequestImportCommand(organizationId, documentId), token)).ToHttpResult())
                .RequireRateLimiting("write").Produces<LabRequestImportPreview>()
                .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404);

            group.MapPost("/imports/{previewId:guid}/commit",
                async (long organizationId, Guid previewId, ISender sender, CancellationToken token) =>
                    (await sender.Send(new CommitLabRequestImportCommand(organizationId, previewId), token)).ToHttpResult())
                .RequireRateLimiting("write").Produces<LabRequestImportReceipt>()
                .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);

        }

        group.MapPost("/{requestId:long}/transitions/{action}", async (long organizationId, long requestId, string action,
            [FromHeader(Name = "Idempotency-Key")] string? key, TransitionLabRequestBody body,
            ISender sender, CancellationToken token) =>
            (await sender.Send(new TransitionLabRequestCommand(organizationId, requestId, action, key, body), token)).ToHttpResult())
            .RequireRateLimiting("write").Produces<LabRequestTransitionDto>()
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);

        return app;
    }
}
