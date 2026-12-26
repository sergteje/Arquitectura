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

/// <summary>Minimal API endpoints owned by the DataTable module.</summary>
public static class DataTableEndpoints
{
    /// <summary>Maps the DataTable module endpoints.</summary>
    /// <param name="app">The endpoint route builder.</param>
    /// <returns>The same endpoint route builder.</returns>
    public static IEndpointRouteBuilder MapDataTableEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/datatable")
            .WithTags("DataTable")
            .RequireAuthorization()
            .RequireRateLimiting("read");

        group.MapGet("/", async (
                ISender sender,
                CancellationToken cancellationToken) =>
                (await sender.Send(new GetDataTableDefinitionsQuery(), cancellationToken)).ToHttpResult())
            .Produces<List<DataTableDefinitionSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/{tableKey}/definition", async (
                string tableKey,
                ISender sender,
                CancellationToken cancellationToken) =>
                (await sender.Send(new GetDataTableDefinitionQuery(tableKey), cancellationToken)).ToHttpResult())
            .Produces<DataTableDefinitionDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{tableKey}/data", async (
                string tableKey,
                DataTableQueryRequestDto request,
                ISender sender,
                CancellationToken cancellationToken) =>
                (await sender.Send(new GetDataTableGridDataQuery(tableKey, request), cancellationToken)).ToHttpResult())
            .Produces<PaginatedResponse<Dictionary<string, object>>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{tableKey}/preferences", async (
                string tableKey,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new GetDataTablePreferencesQuery(tableKey, userId),
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces<DataTablePreferencesResponseDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{tableKey}/preferences", async (
                string tableKey,
                SaveDataTablePreferencesRequestDto request,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new SaveDataTablePreferencesCommand(tableKey, userId, request),
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .RequireRateLimiting("write")
            .Produces<DataTablePreferencesResponseDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{tableKey}/preferences", async (
                string tableKey,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new DeleteDataTablePreferencesCommand(tableKey, userId),
                        cancellationToken))
                    .ToNoContentHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .RequireRateLimiting("write")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{tableKey}/views", async (
                string tableKey,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new GetDataTableViewsQuery(tableKey, userId),
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces<List<DataTableViewDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{tableKey}/views/{id:int}", async (
                string tableKey,
                int id,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new GetDataTableViewQuery(tableKey, userId, id),
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces<DataTableViewDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{tableKey}/views", async (
                string tableKey,
                SaveDataTableViewRequestDto request,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId =>
                {
                    var result = await sender.Send(
                        new CreateDataTableViewCommand(tableKey, userId, request),
                        cancellationToken);

                    return result.Match<IResult>(
                        view => Results.Created($"/api/datatable/{tableKey}/views/{view.Id}", view),
                        error => error.ToProblemHttpResult());
                },
                error => Task.FromResult(error.ToProblemHttpResult())))
            .RequireRateLimiting("write")
            .Produces<DataTableViewDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{tableKey}/views/{id:int}/default", async (
                string tableKey,
                int id,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new SetDefaultDataTableViewCommand(tableKey, userId, id),
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .RequireRateLimiting("write")
            .Produces<DataTableViewDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{tableKey}/views/{id:int}", async (
                string tableKey,
                int id,
                SaveDataTableViewRequestDto request,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new UpdateDataTableViewCommand(tableKey, userId, id, request),
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .RequireRateLimiting("write")
            .Produces<DataTableViewDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{tableKey}/views/{id:int}", async (
                string tableKey,
                int id,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new DeleteDataTableViewCommand(tableKey, userId, id),
                        cancellationToken))
                    .ToNoContentHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .RequireRateLimiting("write")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{tableKey}/export", async (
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
                            new CreateDataTableExportCommand(userId, exportRequest),
                            cancellationToken))
                        .ToAcceptedHttpResult(),
                    error => Task.FromResult(error.ToProblemHttpResult()));
            })
            .RequireRateLimiting("export")
            .Produces<DataTableExportResponseDto>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/exports/{requestId:guid}", async (
                Guid requestId,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId => (await sender.Send(
                        new GetDataTableExportStatusQuery(requestId, userId),
                        cancellationToken))
                    .ToHttpResult(),
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces<DataTableExportStatusDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/exports/{requestId:guid}/download", async (
                Guid requestId,
                ISender sender,
                ICurrentUser currentUser,
                CancellationToken cancellationToken) =>
            await currentUser.UserIdResult.Match(
                async userId =>
                {
                    var result = await sender.Send(
                        new GetDataTableExportDownloadQuery(requestId, userId),
                        cancellationToken);
                    return result.Match<IResult>(
                        download => Results.File(download.Content, download.ContentType, download.FileName),
                        error => error.ToProblemHttpResult());
                },
                error => Task.FromResult(error.ToProblemHttpResult())))
            .Produces(StatusCodes.Status200OK, contentType: "text/csv", additionalContentTypes: ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"])
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        app.MapOrganizationDataTableEndpoints();
        return app;
    }
}
