using FluentAssertions;
using Modules.Organizations.Infrastructure.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class OrganizationRepositoryFailureTests
{
    [Fact]
    public async Task SqlFailuresDoNotLeakDetailsOrGrantMembership()
    {
        var token = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<OrganizationRepository>();
        var repository = new OrganizationRepository(new ThrowingConnectionFactory(), logger);

        var membership = (await repository.HasMembershipAsync(42, 10, token)).ShouldFail();
        var list = (await repository.ListAsync(42, token)).ShouldFail();
        membership.Code.Should().Be("DATABASE_ERROR");
        list.Code.Should().Be("DATABASE_ERROR");
        membership.Message.Should().NotContain("Salary");
        list.Message.Should().NotContain("Salary");
        logger.Entries.Should().HaveCount(2);
    }

    [Fact]
    public async Task CancellationIsNotARepositoryFailure()
    {
        var token = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<OrganizationRepository>();
        var repository = new OrganizationRepository(new CancellingConnectionFactory(), logger);
        var membership = () => repository.HasMembershipAsync(42, 10, token);
        await membership.Should().ThrowAsync<OperationCanceledException>();
        var list = () => repository.ListAsync(42, token);
        await list.Should().ThrowAsync<OperationCanceledException>();
        logger.Entries.Should().BeEmpty();
    }
}
