using BuildingBlocks.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Modules.Documents.Contracts;

namespace Modules.Documents.Api;

public static class DocumentsEndpoints
{
    public static IEndpointRouteBuilder MapDocumentsEndpoints(this IEndpointRouteBuilder app, bool reportsEnabled = false)
    {
        var group = app.MapGroup("/api/documents/{organizationId:long}")
            .WithTags("Documents").RequireAuthorization();

        group.MapPost("/", async (long organizationId, string? fileName, HttpRequest request,
                IDocumentService service, CancellationToken token) =>
            (await service.UploadAsync(organizationId, fileName, request.ContentType, request.ContentLength, request.Body, token))
                .Match<IResult>(document => Results.Created($"/api/documents/{organizationId}/{document.Id}", document),
                    error => error.ToProblemHttpResult()))
            .RequireRateLimiting("write")
            .Produces<DocumentDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{id:guid}", async (long organizationId, Guid id, IDocumentService service, CancellationToken token) =>
                (await service.StatusAsync(organizationId, id, token)).Match<IResult>(document => Results.Ok(document), error => error.ToProblemHttpResult()))
            .RequireRateLimiting("read")
            .Produces<DocumentDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/{id:guid}/content", async (long organizationId, Guid id, IDocumentService service, CancellationToken token) =>
                (await service.OpenAsync(organizationId, id, token)).Match<IResult>(
                    download => Results.File(download.Content, download.ContentType, download.FileName, enableRangeProcessing: false),
                    error => error.ToProblemHttpResult()))
            .RequireRateLimiting("read")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf",
                additionalContentTypes: ["text/csv", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"])
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapDelete("/{id:guid}", async (long organizationId, Guid id, IDocumentService service, CancellationToken token) =>
                (await service.DeleteAsync(organizationId, id, token)).Match<IResult>(_ => Results.NoContent(),
                    error => error.ToProblemHttpResult()))
            .RequireRateLimiting("write")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        if (reportsEnabled)
        {
            group.MapPost("/reports/{requestId:long}", async (long organizationId, long requestId, CreatePdfReportBody? body,
                    IPdfReportJobService service, CancellationToken token) =>
                    (await service.CreateAsync(organizationId, requestId, body, token)).Match<IResult>(
                        job => Results.Accepted($"/api/documents/{organizationId}/reports/{job.Id}", job),
                        error => error.ToProblemHttpResult()))
                .RequireRateLimiting("write")
                .Produces<PdfReportJobDto>(StatusCodes.Status202Accepted)
                .ProducesProblem(StatusCodes.Status400BadRequest)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);

            group.MapGet("/reports/{id:guid}", async (long organizationId, Guid id, IPdfReportJobService service, CancellationToken token) =>
                    (await service.StatusAsync(organizationId, id, token)).Match<IResult>(job => Results.Ok(job), error => error.ToProblemHttpResult()))
                .RequireRateLimiting("read")
                .Produces<PdfReportJobDto>()
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound);

            group.MapDelete("/reports/{id:guid}", async (long organizationId, Guid id, IPdfReportJobService service, CancellationToken token) =>
                    (await service.CancelAsync(organizationId, id, token)).Match<IResult>(() => Results.NoContent(),
                        error => error.ToProblemHttpResult()))
                .RequireRateLimiting("write")
                .Produces(StatusCodes.Status204NoContent)
                .ProducesProblem(StatusCodes.Status403Forbidden)
                .ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict);
        }

        return app;
    }
}
