using FluentAssertions;
using Modules.LabRequests.Errors;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabRequestErrorFactoryContractTests
{
    [Fact]
    public void CustomFieldFactoriesPreserveTheirErrorContracts()
    {
        AssertContract(LabCustomFieldErrors.SchemaConflict(), "LAB_CUSTOM_FIELD_SCHEMA_CONFLICT", ErrorType.Conflict,
            "The custom field schema changed or the operation would invalidate existing requests.");
        AssertContract(LabCustomFieldErrors.Invalid(), "LAB_CUSTOM_FIELD_INVALID", ErrorType.Validation,
            "The custom field definition or value is invalid.");
        AssertContract(LabCustomFieldErrors.NotFound(), "LAB_CUSTOM_FIELD_NOT_FOUND", ErrorType.NotFound,
            "The custom field is not available.");
        AssertContract(LabCustomFieldErrors.SchemaLimit(), "LAB_CUSTOM_FIELD_SCHEMA_LIMIT", ErrorType.Conflict,
            "The custom field schema has reached its limit.");
    }

    [Fact]
    public void OutboxFactoriesPreserveTheirErrorContracts()
    {
        AssertContract(LabRequestOutboxErrors.InvalidClaim(), "LAB_OUTBOX_INVALID", ErrorType.Validation,
            "The outbox claim parameters are invalid.");
        AssertContract(LabRequestOutboxErrors.LeaseLost(), "LAB_OUTBOX_LEASE_LOST", ErrorType.Conflict,
            "The outbox lease is no longer owned by this worker.");
        AssertContract(LabRequestOutboxErrors.ConsumerConfiguration(), "LAB_OUTBOX_CONSUMER_CONFIGURATION", ErrorType.Unexpected,
            "Required outbox receivers are not configured.");
        AssertContract(LabRequestOutboxErrors.ConsumerFailed(), "LAB_OUTBOX_CONSUMER_FAILED", ErrorType.Unexpected,
            "An outbox receiver failed.");
    }

    private static void AssertContract(Error error, string code, ErrorType type, string message)
    {
        error.Code.Should().Be(code);
        error.Type.Should().Be(type);
        error.Message.Should().Be(message);
    }
}
