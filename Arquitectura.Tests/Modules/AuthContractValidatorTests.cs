using FluentAssertions;
using Modules.Auth.Contracts;
using Modules.Auth.Features.Auth.Validators;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class AuthContractValidatorTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(1, true)]
    public void DerivedIdentityMustBePositive(int userId, bool valid)
    {
        var session = Guid.NewGuid();
        var verification = new RequestEmailVerificationCommandValidator()
            .TestValidate(new RequestEmailVerificationCommand(userId, session));
        var list = new GetOwnSessionsQueryValidator().TestValidate(new GetOwnSessionsQuery(userId, session));
        var revoke = new RevokeOwnSessionsCommandValidator()
            .TestValidate(new RevokeOwnSessionsCommand(userId, session, SessionRevocationMode.All));
        if (valid)
        {
            verification.IsValid.Should().BeTrue();
            list.IsValid.Should().BeTrue();
            revoke.IsValid.Should().BeTrue();
        }
        else
        {
            verification.ShouldHaveValidationErrorFor(x => x.UserId);
            list.ShouldHaveValidationErrorFor(x => x.UserId);
            revoke.ShouldHaveValidationErrorFor(x => x.UserId);
        }
    }

    [Fact]
    public void RevokeRequiresNonemptyCurrentSignedSession()
    {
        var validator = new RevokeOwnSessionsCommandValidator();
        validator.TestValidate(new RevokeOwnSessionsCommand(1, Guid.Empty, SessionRevocationMode.All))
            .ShouldHaveValidationErrorFor(x => x.CurrentSessionId);
        validator.TestValidate(new RevokeOwnSessionsCommand(1, Guid.NewGuid(), SessionRevocationMode.All))
            .IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("empty", false)]
    [InlineData("mixed", false)]
    [InlineData("valid", true)]
    public void ResetRequiresWellFormedAccountTokenBeforePersistence(string kind, bool valid)
    {
        var token = kind switch
        {
            "empty" => string.Empty,
            "mixed" => new string('A', 63) + 'G',
            _ => new string('A', 64)
        };
        var result = new ResetPasswordCommandValidator()
            .TestValidate(new ResetPasswordCommand(new ResetPasswordRequest(token, Guid.NewGuid().ToString("N"))));
        if (valid) result.IsValid.Should().BeTrue();
        else result.ShouldHaveValidationErrorFor(x => x.Request.Token);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void RegisterLastNameIsRequiredAndBounded(int length, bool valid)
    {
        var request = new RegisterRequest("fixture@example.invalid", Guid.NewGuid().ToString("N"), "Fixture", new string('A', length));
        var result = new RegisterCommandValidator().TestValidate(new RegisterCommand(request));
        if (valid) result.IsValid.Should().BeTrue();
        else result.ShouldHaveValidationErrorFor(x => x.Request.LastName);
    }

    [Fact]
    public void ChangePasswordRequiresCurrentPassword()
    {
        var validator = new ChangePasswordCommandValidator();
        var session = Guid.NewGuid();
        var replacement = Guid.NewGuid().ToString("N");
        validator.TestValidate(new ChangePasswordCommand(1, session, new ChangePasswordRequest(string.Empty, replacement)))
            .ShouldHaveValidationErrorFor(x => x.Request.CurrentPassword);
        validator.TestValidate(new ChangePasswordCommand(1, session, new ChangePasswordRequest(Guid.NewGuid().ToString("N"), replacement)))
            .IsValid.Should().BeTrue();
    }
}
