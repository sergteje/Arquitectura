using BuildingBlocks.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Modules.Organizations.Contracts;

namespace Modules.Organizations.Api;

public static partial class OrganizationsEndpoints
{
    public static IEndpointRouteBuilder MapOrganizationJobEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/organizations/{organizationId:long}/jobs")
            .WithTags("Organization jobs").RequireAuthorization();
        group.MapGet("/", async (long organizationId, int? page, int? pageSize, IOrganizationJobPanel panel, CancellationToken token) =>
                (await panel.ListAsync(organizationId, page ?? 1, pageSize ?? 20, token)).Match<IResult>(
                    jobs => Results.Ok(jobs), error => error.ToProblemHttpResult()))
            .RequireRateLimiting("read")
            .Produces<OrganizationJobPage>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapDelete("/pdf-report/{id:guid}", async (long organizationId, Guid id, IOrganizationJobPanel panel, CancellationToken token) =>
                (await panel.CancelPdfAsync(organizationId, id, token)).Match<IResult>(() => Results.NoContent(),
                    error => error.ToProblemHttpResult()))
            .RequireRateLimiting("write")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return app;
    }
}
