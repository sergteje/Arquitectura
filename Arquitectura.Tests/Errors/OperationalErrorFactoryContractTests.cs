using Arquitectura.Host.Web.Jobs;
using FluentAssertions;
using Modules.LabRequests.Errors;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Errors;

public sealed class OperationalErrorFactoryContractTests
{
    [Fact]
    public void JobAvailabilityAndStateConflictFactoriesPreserveTheirErrorContracts()
    {
        AssertContract(JobsErrors.Unavailable(), "JOBS_UNAVAILABLE", ErrorType.Failure,
            "Background job processing is not configured.");
        AssertContract(JobsErrors.JobStateConflict("42"), "JOB_STATE_CONFLICT", ErrorType.Conflict,
            "Job '42' changed state or could not make the requested transition. Refresh its state and try again.");
    }

    [Fact]
    public void LabRequestBusinessFactoriesPreserveTheirErrorContracts()
    {
        AssertContract(LabRequestErrors.Invalid(), "LAB_REQUEST_INVALID", ErrorType.Validation,
            "The laboratory request content or identifier is invalid.");
        AssertContract(LabRequestErrors.Conflict(), "LAB_REQUEST_CONFLICT", ErrorType.Conflict,
            "The laboratory request changed or is no longer editable. Reload it before retrying.");
        AssertContract(LabRequestErrors.SeriesUnavailable(), "LAB_REQUEST_SERIES_UNAVAILABLE", ErrorType.Conflict,
            "Configure an available series for this fiscal year before submitting.");
    }

    private static void AssertContract(Error error, string code, ErrorType type, string message)
    {
        error.Code.Should().Be(code);
        error.Type.Should().Be(type);
        error.Message.Should().Be(message);
    }
}
