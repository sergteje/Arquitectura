using ResulTus.Validation;

namespace Arquitectura.Host.Web.Jobs;

/// <summary>Validation rules for the jobs API query parameters.</summary>
public static class JobQueryRules
{
    /// <summary>Validates the failed-jobs paging parameters.</summary>
    /// <param name="from">Zero-based offset.</param>
    /// <param name="count">Page size.</param>
    /// <returns>The validation errors, or <c>null</c> when the parameters are valid.</returns>
    public static ValidationErrors? ValidateFailedJobs(int from, int count)
    {
        var issues = new List<ValidationIssue>();
        if (from < 0)
        {
            issues.Add(new ValidationIssue("from", "from must be zero or greater"));
        }

        if (count is < 1 or > 200)
        {
            issues.Add(new ValidationIssue("count", "count must be between 1 and 200"));
        }

        return issues.Count > 0 ? new ValidationErrors(issues) : null;
    }
}
