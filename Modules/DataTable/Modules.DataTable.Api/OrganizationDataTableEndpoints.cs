using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Modules.DataTable.Contracts;

namespace Modules.DataTable.Api;

/// <summary>Explicit organization routes; every demand takes the authenticated actor, never the request body.</summary>
public static class OrganizationDataTableEndpoints
{
    public static IEndpointRouteBuilder MapOrganizationDataTableEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/organizations/{organizationId:long}/datatable")
            .WithTags("Organization DataTable")
            .RequireAuthorization()
            .RequireRateLimiting("read");

        group.MapGet("/", async (
                long organizationId,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(new GetDataTableDefinitionsQuery { OrganizationScope = new(organizationId,userId) }, cancellationToken)).ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces<List<DataTableDefinitionSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/{tableKey}/definition", async (
                long organizationId,
                string tableKey,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(new GetDataTableDefinitionQuery(tableKey) { OrganizationScope = new(organizationId,userId) }, cancellationToken)).ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces<DataTableDefinitionDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{tableKey}/data", async (
                long organizationId,
                string tableKey,
                DataTableQueryRequestDto request,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(new GetDataTableGridDataQuery(tableKey, request) { OrganizationScope = new(organizationId,userId) }, cancellationToken)).ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces<PaginatedResponse<Dictionary<string, object>>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{tableKey}/preferences", async (
                long organizationId,
                string tableKey,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new GetDataTablePreferencesQuery(tableKey, userId) { OrganizationScope = new(organizationId,userId) },
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces<DataTablePreferencesResponseDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{tableKey}/preferences", async (
                long organizationId,
                string tableKey,
                SaveDataTablePreferencesRequestDto request,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new SaveDataTablePreferencesCommand(tableKey, userId, request) { OrganizationScope = new(organizationId,userId) },
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .RequireRateLimiting("write")
            .Produces<DataTablePreferencesResponseDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{tableKey}/preferences", async (
                long organizationId,
                string tableKey,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new DeleteDataTablePreferencesCommand(tableKey, userId) { OrganizationScope = new(organizationId,userId) },
                        cancellationToken))
                    .ToNoContentHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .RequireRateLimiting("write")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{tableKey}/views", async (
                long organizationId,
                string tableKey,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new GetDataTableViewsQuery(tableKey, userId) { OrganizationScope = new(organizationId,userId) },
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces<List<DataTableViewDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{tableKey}/views/{id:int}", async (
                long organizationId,
                string tableKey,
                int id,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new GetDataTableViewQuery(tableKey, userId, id) { OrganizationScope = new(organizationId,userId) },
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces<DataTableViewDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{tableKey}/views", async (
                long organizationId,
                string tableKey,
                SaveDataTableViewRequestDto request,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId =>
                {
                    var result = await sender.Send(
                        new CreateDataTableViewCommand(tableKey, userId, request) { OrganizationScope = new(organizationId,userId) },
                        cancellationToken);

                    return result.Match<IResult>(
                        view => Results.Created($"/api/organizations/{organizationId}/datatable/{tableKey}/views/{view.Id}", view),
                        error => error.ToProblemHttpResult());
                },
                error => Task.FromResult(error.ToProblemHttpResult())))
            .RequireRateLimiting("write")
            .Produces<DataTableViewDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{tableKey}/views/{id:int}/default", async (
                long organizationId,
                string tableKey,
                int id,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new SetDefaultDataTableViewCommand(tableKey, userId, id) { OrganizationScope = new(organizationId,userId) },
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .RequireRateLimiting("write")
            .Produces<DataTableViewDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{tableKey}/views/{id:int}", async (
                long organizationId,
                string tableKey,
                int id,
                SaveDataTableViewRequestDto request,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new UpdateDataTableViewCommand(tableKey, userId, id, request) { OrganizationScope = new(organizationId,userId) },
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .RequireRateLimiting("write")
            .Produces<DataTableViewDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{tableKey}/views/{id:int}", async (
                long organizationId,
                string tableKey,
                int id,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new DeleteDataTableViewCommand(tableKey, userId, id) { OrganizationScope = new(organizationId,userId) },
                        cancellationToken))
                    .ToNoContentHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .RequireRateLimiting("write")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{tableKey}/export", async (
                long organizationId,
                string tableKey,
                DataTableExportRequestDto request,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            {
                var exportRequest = new DataTableExportRequestDto
                {
                    TableKey = tableKey,
                    Format = request.Format,
                    Filters = request.Filters,
                    FilterGroup = request.FilterGroup,
                    SortColumn = request.SortColumn,
                    SortDirection = request.SortDirection,
                    Page = request.Page,
                    PageSize = request.PageSize,
                    Search = request.Search,
                    Sorting = request.Sorting,
                    AllFiltered = request.AllFiltered,
                    HasQueryShapeProperties = request.HasQueryShapeProperties
                };

                return await currentUser.UserIdResult.Match(
                    async userId => (await sender.Send(
                            new CreateDataTableExportCommand(userId, exportRequest) { OrganizationScope = new(organizationId,userId) },
                            cancellationToken))
                        .ToAcceptedHttpResult(),
                    error => Task.FromResult(error.ToProblemHttpResult()));
            })
            .RequireRateLimiting("export")
            .Produces<DataTableExportResponseDto>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/exports/{requestId:guid}", async (
                long organizationId,
                Guid requestId,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new GetDataTableExportStatusQuery(requestId, userId) { OrganizationScope = new(organizationId,userId) },
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces<DataTableExportStatusDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/exports/{requestId:guid}/download", async (
                long organizationId,
                Guid requestId,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId =>
                {
                    var result = await sender.Send(
                        new GetDataTableExportDownloadQuery(requestId, userId) { OrganizationScope = new(organizationId,userId) },
                        cancellationToken);
                    return result.Match<IResult>(
                        download => Results.File(download.Content, download.ContentType, download.FileName),
                        error => error.ToProblemHttpResult());
                },
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces(StatusCodes.Status200OK, contentType: "text/csv", additionalContentTypes: ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"])
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }
}
