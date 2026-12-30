using ResulTus;

namespace Arquitectura.Host.Web.Jobs;

/// <summary>Errors owned by the Hangfire jobs API.</summary>
[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class JobsErrors
{
    /// <summary>Hangfire storage is not configured.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("JOBS_UNAVAILABLE", ErrorType.Failure, "Background job processing is not configured.")]
    public static partial Error Unavailable();

    /// <summary>The caller is not allowed to use the jobs API.</summary>
    /// <returns>A forbidden error.</returns>
    [ErrorFactory("JOBS_API_FORBIDDEN", ErrorType.Forbidden, "The jobs API is only available from the local machine outside Production.")]
    public static partial Error Forbidden();

    /// <summary>No recurring job matches the identifier.</summary>
    /// <param name="id">The recurring job identifier.</param>
    /// <returns>A not-found error.</returns>
    [ErrorFactory("RECURRING_JOB_NOT_FOUND", ErrorType.NotFound, "Recurring job '{id}' was not found.")]
    public static partial Error RecurringJobNotFound(string id);

    /// <summary>No Hangfire job matches the identifier.</summary>
    /// <param name="jobId">The Hangfire job identifier.</param>
    /// <returns>A not-found error.</returns>
    [ErrorFactory("JOB_NOT_FOUND", ErrorType.NotFound, "Job '{jobId}' was not found.")]
    public static partial Error JobNotFound(string jobId);

    /// <summary>The job's observed state could not be changed.</summary>
    /// <param name="jobId">The Hangfire job identifier.</param>
    /// <returns>A conflict error.</returns>
    [ErrorFactory("JOB_STATE_CONFLICT", ErrorType.Conflict, "Job '{jobId}' changed state or could not make the requested transition. Refresh its state and try again.")]
    public static partial Error JobStateConflict(string jobId);
}
