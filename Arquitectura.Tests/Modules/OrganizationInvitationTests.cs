using System.Security.Cryptography;
using System.Text;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using FluentAssertions;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Features;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class OrganizationInvitationTests
{
    private static ICurrentUser Actor(bool authenticated, int? id)
    {
        var mock = new Mock<ICurrentUser>();
        mock.SetupGet(x => x.IsAuthenticated).Returns(authenticated);
        mock.SetupGet(x => x.UserId).Returns(id);
        return mock.Object;
    }

    [Theory]
    [InlineData(false, 42)]
    [InlineData(true, null)]
    [InlineData(true, 0)]
    public async Task CurrentSignedActorMandatoryForAllInvitationOperations(bool authenticated, int? id)
    {
        var token = TestContext.Current.CancellationToken;
        var repo = new Mock<IOrganizationInvitationRepository>(MockBehavior.Strict);
        var invitations = new OrganizationInvitations(Actor(authenticated, id), repo.Object);
        (await invitations.ListAsync(1, token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await invitations.IssueAsync(new(1, new(43, [])), token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await invitations.AcceptAsync(new(1, new(new string('a', 64))), token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await invitations.RevokeAsync(new(1, "1"), token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        repo.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task InvalidScopeAndInvitationInputNeverReachSql()
    {
        var token = TestContext.Current.CancellationToken;
        var repo = new Mock<IOrganizationInvitationRepository>(MockBehavior.Strict);
        var invitations = new OrganizationInvitations(Actor(true, 42), repo.Object);
        (await invitations.ListAsync(0, token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await invitations.IssueAsync(new(-1, new(43, [])), token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await invitations.AcceptAsync(new(0, new(null)), token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await invitations.RevokeAsync(new(0, "1"), token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        foreach (var request in new IssueOrganizationInvitationRequest[]
        {
            new(0, []), new(42, []), new(43, null), new(43, ["01"]), new(43, ["1", "1"]),
            new(43, [null]), new(43, ["9223372036854775808"]), new(43, Enumerable.Range(1, 33).Select(i => (string?)i.ToString()).ToList())
        })
            (await invitations.IssueAsync(new(1, request), token)).ShouldFail().Code.Should().Be("ORGANIZATION_INVITATION_INVALID");
        foreach (var secret in new[] { null, "", new string('a', 63), new string('A', 64), new string('z', 64), new string('a', 63) + " " })
            (await invitations.AcceptAsync(new(1, new(secret)), token)).ShouldFail().Code.Should().Be("ORGANIZATION_INVITATION_INVALID");
        foreach (var id in new[] { "0", "01", "+1", "1 ", "9223372036854775808" })
            (await invitations.RevokeAsync(new(1, id), token)).ShouldFail().Code.Should().Be("ORGANIZATION_INVITATION_INVALID");
        repo.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task IssueAndAcceptanceBindPurposeHashToSignedActorAndNeverExposeSecretInDiagnosticText()
    {
        const long org = 9007199254740993L;
        const string invitationId = "9223372036854775807";
        var token = TestContext.Current.CancellationToken;
        var expiry = DateTimeOffset.UtcNow.AddHours(24);
        byte[]? firstHash = null, secondHash = null;
        var issuerRepo = new Mock<IOrganizationInvitationRepository>(MockBehavior.Strict);
        issuerRepo.Setup(x => x.IssueInvitationAsync(org, 42, 43, It.IsAny<List<string?>>(), It.IsAny<byte[]>(), token))
            .Callback<long, int, int, List<string?>, byte[], CancellationToken>((_, _, _, _, hash, _) =>
            {
                if (firstHash is null) firstHash = hash.ToArray();
                else secondHash = hash.ToArray();
            })
            .ReturnsAsync(Result<OrganizationInvitationReceiptDto>.Success(new(invitationId, expiry)));
        issuerRepo.Setup(x => x.ListInvitationsAsync(org, 42, token))
            .ReturnsAsync(Result<List<OrganizationInvitationDto>>.Success([new(invitationId, 43, 42, expiry, "pending", [])]));
        issuerRepo.Setup(x => x.RevokeInvitationAsync(org, 42, long.MaxValue, token)).ReturnsAsync(Result<bool>.Success(true));
        var issuer = new OrganizationInvitations(Actor(true, 42), issuerRepo.Object);
        var issued = (await new IssueOrganizationInvitationHandler(issuer).Handle(new(org, new(43, [])), token)).ShouldSucceed();
        var second = (await issuer.IssueAsync(new(org, new(43, [])), token)).ShouldSucceed();
        Assert.True(issued.Token.Length == 64 && second.Token.Length == 64 && issued.Token != second.Token,
            "Each invitation must have its own 256-bit secret.");
        Assert.True(firstHash is not null && secondHash is not null && CryptographicOperations.FixedTimeEquals(firstHash,
            SHA256.HashData(Encoding.UTF8.GetBytes("organization-invitation:v1:" + issued.Token))),
            "Repository received an incorrect purpose hash.");
        Assert.False(CryptographicOperations.FixedTimeEquals(firstHash!, secondHash!), "Distinct invitations reused a hash.");
        var issuedDiagnostic = issued.ToString();
        Assert.False(issuedDiagnostic.Contains(issued.Token, StringComparison.Ordinal), "Issued DTO exposed secret in diagnostic text.");
        issuedDiagnostic.Should().Contain(invitationId).And.Contain(org.ToString()).And.Contain("token redacted");
        issued.InvitationId.Should().Be(invitationId);
        issued.OrganizationId.Should().Be(org.ToString());
        (await new ListOrganizationInvitationsHandler(issuer).Handle(new(org), token)).ShouldSucceed().Single().InvitationId.Should().Be(invitationId);
        (await new RevokeOrganizationInvitationHandler(issuer).Handle(new(org, invitationId), token)).ShouldSucceed().Should().BeTrue();

        var recipient = new Mock<IOrganizationInvitationRepository>(MockBehavior.Strict);
        recipient.Setup(x => x.AcceptInvitationAsync(org, 43,
                It.Is<byte[]>(hash => CryptographicOperations.FixedTimeEquals(hash, firstHash!)), token))
            .ReturnsAsync(Result<OrganizationContextDto>.Success(new(org.ToString())));
        var acceptance = new AcceptOrganizationInvitationRequest(issued.Token);
        var acceptanceDiagnostic = acceptance.ToString();
        Assert.False(acceptanceDiagnostic.Contains(issued.Token, StringComparison.Ordinal), "Acceptance DTO exposed token in diagnostic text.");
        acceptanceDiagnostic.Should().Contain("Invitation acceptance").And.Contain("token redacted");
        (await new AcceptOrganizationInvitationHandler(new OrganizationInvitations(Actor(true, 43), recipient.Object))
            .Handle(new(org, acceptance), token)).ShouldSucceed().OrganizationId.Should().Be(org.ToString());
        issuerRepo.VerifyAll();
        recipient.VerifyAll();
    }

    [Fact]
    public async Task DatabaseRejectionsRemainTypedResultsAndNeverMintAnInvitationResponse()
    {
        var token = TestContext.Current.CancellationToken;
        var repo = new Mock<IOrganizationInvitationRepository>(MockBehavior.Strict);
        repo.Setup(x => x.IssueInvitationAsync(1, 42, 43, It.IsAny<List<string?>>(), It.IsAny<byte[]>(), token))
            .ReturnsAsync(Result<OrganizationInvitationReceiptDto>.Failure(OrganizationErrors.Forbidden()));
        repo.Setup(x => x.AcceptInvitationAsync(1, 42, It.IsAny<byte[]>(), token))
            .ReturnsAsync(Result<OrganizationContextDto>.Failure(OrganizationErrors.InvitationNotAvailable()));
        repo.Setup(x => x.RevokeInvitationAsync(1, 42, 2, token)).ReturnsAsync(Result<bool>.Failure(CommonErrors.DatabaseUnavailable()));
        var invitations = new OrganizationInvitations(Actor(true, 42), repo.Object);
        (await invitations.IssueAsync(new(1, new(43, [])), token)).ShouldFail().Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await invitations.AcceptAsync(new(1, new(new string('a', 64))), token)).ShouldFail().Code.Should().Be("ORGANIZATION_INVITATION_NOT_FOUND");
        (await invitations.RevokeAsync(new(1, "2"), token)).ShouldFail().Code.Should().Be("DATABASE_UNAVAILABLE");
        repo.VerifyAll();
    }
}
