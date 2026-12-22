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
            .RequireRateLimiting("fixed")
            .AddEndpointFilter<JobsApiAuthorizationFilter>();

        group.MapGet("/stats", (IHangfireJobsService jobs) =>
                jobs.IsAvailable ? Results.Ok(jobs.GetStats()) : JobsUnavailable())
            .Produces<JobStatsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/recurring", (IHangfireJobsService jobs) =>
                jobs.IsAvailable ? Results.Ok(jobs.GetRecurringJobs()) : JobsUnavailable())
            .Produces<IReadOnlyList<RecurringJobSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/recurring/{id}/trigger", (string id, IHangfireJobsService jobs) =>
            {
                if (!jobs.IsAvailable)
                {
                    return JobsUnavailable();
                }

                return jobs.TriggerRecurringJob(id)
                    ? Results.Accepted(value: new JobActionResponse(id, "Triggered"))
                    : JobNotFound($"Recurring job '{id}' was not found.");
            })
            .Produces<JobActionResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/failed", (int? from, int? count, IHangfireJobsService jobs) =>
            {
                if (!jobs.IsAvailable)
                {
                    return JobsUnavailable();
                }

                var offset = from ?? 0;
                var limit = count ?? 20;
                var errors = new Dictionary<string, string[]>();
                if (offset < 0)
                {
                    errors["from"] = ["from must be zero or greater"];
                }

                if (limit is < 1 or > 200)
                {
                    errors["count"] = ["count must be between 1 and 200"];
                }

                return errors.Count > 0
                    ? Results.ValidationProblem(errors, title: "Validation Error")
                    : Results.Ok(jobs.GetFailedJobs(offset, limit));
            })
            .Produces<FailedJobsPageDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/{jobId}", (string jobId, IHangfireJobsService jobs) =>
            {
                if (!jobs.IsAvailable)
                {
                    return JobsUnavailable();
                }

                var job = jobs.GetJob(jobId);
                return job is null ? JobNotFound($"Job '{jobId}' was not found.") : Results.Ok(job);
            })
            .Produces<JobDetailsSummaryDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/{jobId}/retry", (string jobId, IHangfireJobsService jobs) =>
            {
                if (!jobs.IsAvailable)
                {
                    return JobsUnavailable();
                }

                return jobs.RetryJob(jobId)
                    ? Results.Accepted(value: new JobActionResponse(jobId, "Enqueued"))
                    : JobNotFound($"Job '{jobId}' was not found.");
            })
            .Produces<JobActionResponse>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapDelete("/{jobId}", (string jobId, IHangfireJobsService jobs) =>
            {
                if (!jobs.IsAvailable)
                {
                    return JobsUnavailable();
                }

                return jobs.DeleteJob(jobId) ? Results.NoContent() : JobNotFound($"Job '{jobId}' was not found.");
            })
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return app;
    }

    private static IResult JobsUnavailable() => Results.Problem(
        statusCode: StatusCodes.Status503ServiceUnavailable,
        title: "Service Unavailable",
        detail: "Background job processing is not configured.",
        extensions: new Dictionary<string, object?> { ["code"] = "JOBS_UNAVAILABLE" });

    private static IResult JobNotFound(string detail) => Results.Problem(
        statusCode: StatusCodes.Status404NotFound,
        title: "Not Found",
        detail: detail,
        extensions: new Dictionary<string, object?> { ["code"] = "JOB_NOT_FOUND" });
}
