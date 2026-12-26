using FluentAssertions;
using Modules.Organizations.Infrastructure.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class OrganizationRbacRepositoryFailureTests
{
    [Fact]
    public async Task DatabaseFailuresNeverReturnGrantsOrLeakDetails()
    {
        var token = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<OrganizationRbacRepository>();
        var repository = new OrganizationRbacRepository(new ThrowingConnectionFactory(), logger);
        (await repository.PermissionsAsync(10, 42, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        (await repository.RolesAsync(10, 42, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        (await repository.MembersAsync(10, 42, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        (await repository.SetRoleAsync(10, 42, null, "Name", [], token)).ShouldFail().Message.Should().NotContain("Salary");
        (await repository.SetMemberAsync(10, 42, 43, true, [], token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        logger.Entries.Should().HaveCount(5);
    }
    [Fact]
    public async Task SensitiveInvitationFailuresLogClassificationWithoutExceptionPayload()
    {
        var token = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<OrganizationRbacRepository>();
        var repository = new OrganizationRbacRepository(new ThrowingConnectionFactory(), logger);
        var hash = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        (await repository.IssueInvitationAsync(10, 42, 43, [], hash, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        (await repository.AcceptInvitationAsync(10, 43, hash, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        (await repository.ListInvitationsAsync(10, 42, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        (await repository.RevokeInvitationAsync(10, 42, 1, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        logger.Entries.Should().HaveCount(4);
        logger.Entries.Should().OnlyContain(entry => entry.Exception == null);
    }
}
