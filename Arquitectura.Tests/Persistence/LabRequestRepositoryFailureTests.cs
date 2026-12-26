using FluentAssertions;
using Modules.LabRequests.Infrastructure.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class LabRequestRepositoryFailureTests
{
    [Fact]
    public async Task AllOperationsTreatSqlFailureAsClientSafeErrorAndPropagateCancellation()
    {
        var token = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<LabRequestRepository>();
        var repository = new LabRequestRepository(new ThrowingConnectionFactory(), logger);
        var list = (await repository.ListAsync(1, 2, 1, 20, token)).ShouldFail();
        var get = (await repository.GetAsync(1, 2, 3, token)).ShouldFail();
        var write = (await repository.SaveAsync(1, 2, null, null, new("Fixture", null, ["Line"]), token)).ShouldFail();
        foreach (var error in new[] { list, get, write })
        {
            error.Code.Should().Be("DATABASE_ERROR");
            error.Message.Should().NotContain("Salary");
        }
        logger.Entries.Should().HaveCount(3);
        var cancelledLogger = new RecordingLogger<LabRequestRepository>();
        var cancelled = new LabRequestRepository(new CancellingConnectionFactory(), cancelledLogger);
        var operation = () => cancelled.SaveAsync(1, 2, null, null, new("Fixture", null, ["Line"]), token);
        await operation.Should().ThrowAsync<OperationCanceledException>();
        cancelledLogger.Entries.Should().BeEmpty();
    }
}
