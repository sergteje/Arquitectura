using BuildingBlocks.AspNetCore;
using Microsoft.AspNetCore.RateLimiting;

namespace Arquitectura.Host.Web.Jobs;

/// <summary>HTTP surface for managing Hangfire jobs.</summary>
public static class JobsEndpoints
{
    /// <summary>Maps the <c>/api/jobs</c> group.</summary>
    /// <param name="app">The application endpoint builder.</param>
    /// <returns>The same endpoint builder for chaining.</returns>
    public static IEndpointRouteBuilder MapJobsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/jobs")
            .RequireRateLimiting("jobs")
            .AddEndpointFilter<JobsApiAuthorizationFilter>();

        group.MapGet("/stats", (IHangfireJobsService jobs) =>
                jobs.GetStats().ToHttpResult())
            .Produces<JobStatsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/recurring", (IHangfireJobsService jobs) =>
                jobs.GetRecurringJobs().ToHttpResult())
            .Produces<IReadOnlyList<RecurringJobSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/recurring/{id}/trigger", (string id, IHangfireJobsService jobs) =>
                jobs.TriggerRecurringJob(id).ToAcceptedHttpResult())
            .Produces<JobActionResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/failed", (int? from, int? count, IHangfireJobsService jobs) =>
                jobs.GetFailedJobs(from ?? 0, count ?? 20).ToHttpResult())
            .Produces<FailedJobsPageDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/{jobId}", (string jobId, IHangfireJobsService jobs) =>
                jobs.GetJob(jobId).ToHttpResult())
            .Produces<JobDetailsSummaryDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/{jobId}/retry", (string jobId, IHangfireJobsService jobs) =>
                jobs.RetryJob(jobId).ToAcceptedHttpResult())
            .Produces<JobActionResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapDelete("/{jobId}", (string jobId, IHangfireJobsService jobs) =>
                jobs.DeleteJob(jobId).ToNoContentHttpResult())
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return app;
    }
}
