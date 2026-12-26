using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Modules.Organizations.Contracts;

namespace Modules.Organizations.Api;

public static partial class OrganizationsEndpoints
{
    public static IEndpointRouteBuilder MapOrganizationsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/organizations")
            .WithTags("Organizations")
            .RequireAuthorization()
            .RequireRateLimiting("read");

        group.MapGet("/", async (ISender sender, CancellationToken token) =>
                (await sender.Send(new ListMyOrganizationsQuery(), token)).ToHttpResult())
            .Produces<List<OrganizationMembershipDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapGet("/{organizationId:long}/context", async (long organizationId, ISender sender, CancellationToken token) =>
                (await sender.Send(new ResolveOrganizationContextQuery(organizationId), token)).ToHttpResult())
            .Produces<OrganizationContextDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status429TooManyRequests);

        var scoped = group.MapGroup("/{organizationId:long}");

        scoped.MapGet("/permissions", async (long organizationId, ISender sender, CancellationToken token) =>
                (await sender.Send(new ListOrganizationPermissionsQuery(organizationId), token)).ToHttpResult())
            .Produces<List<OrganizationPermissionDto>>();
        scoped.MapGet("/roles", async (long organizationId, ISender sender, CancellationToken token) =>
                (await sender.Send(new ListOrganizationRolesQuery(organizationId), token)).ToHttpResult())
            .Produces<List<OrganizationRoleDto>>();
        scoped.MapGet("/members", async (long organizationId, ISender sender, CancellationToken token) =>
                (await sender.Send(new ListOrganizationMembersQuery(organizationId), token)).ToHttpResult())
            .Produces<List<OrganizationMemberDto>>();

        scoped.MapPost("/roles", async (long organizationId, SetOrganizationRoleRequest request, ISender sender, CancellationToken token) =>
                (await sender.Send(new SetOrganizationRoleCommand(organizationId, null, request), token)).ToCreatedHttpResult(
                    role => $"/api/organizations/{organizationId}/roles/{role.RoleId}"))
            .RequireRateLimiting("write")
            .Produces<OrganizationRoleRefDto>(StatusCodes.Status201Created);
        scoped.MapPut("/roles/{roleId}", async (long organizationId, string roleId, SetOrganizationRoleRequest request, ISender sender, CancellationToken token) =>
                (await sender.Send(new SetOrganizationRoleCommand(organizationId, roleId, request), token)).ToHttpResult())
            .RequireRateLimiting("write")
            .Produces<OrganizationRoleRefDto>();
        scoped.MapPut("/members/{userId:int}", async (long organizationId, int userId, SetOrganizationMemberRequest request, ISender sender, CancellationToken token) =>
                (await sender.Send(new SetOrganizationMemberCommand(organizationId, userId, request), token)).ToNoContentHttpResult())
            .RequireRateLimiting("write")
            .Produces(StatusCodes.Status204NoContent);

        scoped.MapGet("/invitations", async (long organizationId, ISender sender, CancellationToken token) =>
                (await sender.Send(new ListOrganizationInvitationsQuery(organizationId), token)).ToHttpResult())
            .Produces<List<OrganizationInvitationDto>>();
        scoped.MapPost("/invitations", async (long organizationId, IssueOrganizationInvitationRequest request, ISender sender, CancellationToken token) =>
                (await sender.Send(new IssueOrganizationInvitationCommand(organizationId, request), token)).ToCreatedHttpResult(
                    invitation => $"/api/organizations/{organizationId}/invitations/{invitation.InvitationId}"))
            .RequireRateLimiting("write")
            .Produces<OrganizationInvitationIssuedDto>(StatusCodes.Status201Created);
        scoped.MapPost("/invitations/accept", async (long organizationId, AcceptOrganizationInvitationRequest request, ISender sender, CancellationToken token) =>
                (await sender.Send(new AcceptOrganizationInvitationCommand(organizationId, request), token)).ToHttpResult())
            .RequireRateLimiting("write")
            .Produces<OrganizationContextDto>();
        scoped.MapDelete("/invitations/{invitationId}", async (long organizationId, string invitationId, ISender sender, CancellationToken token) =>
                (await sender.Send(new RevokeOrganizationInvitationCommand(organizationId, invitationId), token)).ToNoContentHttpResult())
            .RequireRateLimiting("write")
            .Produces(StatusCodes.Status204NoContent);

        scoped.MapGet("/work-context", async (long organizationId, ISender sender, CancellationToken token) =>
                (await sender.Send(new ReadWorkContextQuery(organizationId), token)).ToHttpResult()).Produces<WorkContextDto>();
        scoped.MapPost("/work-context", async (long organizationId, WorkContextMutation request, ISender sender, CancellationToken token) =>
                (await sender.Send(new MutateWorkContextCommand(organizationId, request), token)).ToHttpResult())
            .RequireRateLimiting("write").Produces<WorkContextDto>();
        scoped.MapGet("/settings", async (long organizationId, string? branchId, ISender sender, CancellationToken token) =>
                (await sender.Send(new GetOrganizationSettingsQuery(organizationId, branchId), token)).ToHttpResult())
            .Produces<OrganizationSettingsDto>();
        scoped.MapPut("/settings", async (long organizationId, string? branchId, SetOrganizationSettingsRequest request,
                ISender sender, CancellationToken token) =>
                (await sender.Send(new SetOrganizationSettingsCommand(organizationId, branchId, request), token)).ToHttpResult())
            .RequireRateLimiting("write").Produces<OrganizationSettingsDto>();

        scoped.MapGet("/document-series/{fiscalYearId}", async (long organizationId, string fiscalYearId, ISender sender, CancellationToken token) =>
                (await sender.Send(new GetDocumentSeriesQuery(organizationId, fiscalYearId), token)).ToHttpResult())
            .Produces<DocumentSeriesDto>();
        scoped.MapPut("/document-series/{fiscalYearId}", async (long organizationId, string fiscalYearId, SetDocumentSeriesRequest request,
                ISender sender, CancellationToken token) =>
                (await sender.Send(new SetDocumentSeriesCommand(organizationId, fiscalYearId, request), token)).ToHttpResult())
            .RequireRateLimiting("write").Produces<DocumentSeriesDto>();
        return app;
    }
}
