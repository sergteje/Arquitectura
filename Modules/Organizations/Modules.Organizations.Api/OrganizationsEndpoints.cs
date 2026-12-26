using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Modules.Organizations.Contracts;

namespace Modules.Organizations.Api;

public static class OrganizationsEndpoints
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

        return app;
    }
}
