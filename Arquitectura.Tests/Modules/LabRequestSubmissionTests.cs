using BuildingBlocks.Abstractions.Identity;
using FluentAssertions;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Features;
using Modules.LabRequests.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabRequestSubmissionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("key ")]
    [InlineData("é")]
    [InlineData("one,two")]
    [InlineData("one/two")]
    public void KeyRejectsAbsentOrUnsupportedCharacters(string? key) =>
        LabRequestSubmissionRules.IsKey(key).Should().BeFalse();

    [Fact]
    public void KeyIsOrdinalBoundedAndDoesNotNormalize()
    {
        LabRequestSubmissionRules.IsKey("A").Should().BeTrue(); // exact lower bound, opaque ASCII key
        LabRequestSubmissionRules.IsKey("Az09._:-").Should().BeTrue();
        LabRequestSubmissionRules.IsKey(new string('x',128)).Should().BeTrue();
        LabRequestSubmissionRules.IsKey(new string('x',129)).Should().BeFalse();
    }

    [Fact]
    public async Task ExpectedSubmissionFailuresAreResultsWithoutPersistenceForInvalidInputs()
    {
        var token = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        var isAuthenticated = false;
        actor.SetupGet(x => x.IsAuthenticated).Returns(() => isAuthenticated);
        int? actorId = 33;
        actor.SetupGet(x => x.UserId).Returns(() => actorId);
        var repository = new Mock<ILabRequestSubmissionRepository>(MockBehavior.Strict);
        var handler = new SubmitLabRequestHandler(actor.Object, repository.Object);
        var valid = new SubmitLabRequestCommand(2, 3, "Key", new("AABBCCDDEEFF0011"));

        (await handler.Handle(valid,token)).ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        isAuthenticated = true;
        foreach (var invalidActor in new int?[] { null, 0, -1 })
        {
            actorId = invalidActor;
            (await handler.Handle(valid,token)).ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        }
        actorId = 33;
        (await handler.Handle(valid with { OrganizationId=0 },token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await handler.Handle(valid with { RequestId=0 },token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_INVALID");
        (await handler.Handle(valid with { IdempotencyKey=null },token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_INVALID");
        (await handler.Handle(valid with { Body=null! },token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_INVALID");
        (await handler.Handle(valid with { Body=new(null) },token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_INVALID");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SubmissionPreservesActorScopeCanonicalVersionAndOpaqueKey()
    {
        var token = TestContext.Current.CancellationToken;
        const long org=9007199254740993L,id=9007199254741011L;
        var actor=new Mock<ICurrentUser>();
        actor.SetupGet(x=>x.IsAuthenticated).Returns(true);
        actor.SetupGet(x=>x.UserId).Returns(42);
        var repository=new Mock<ILabRequestSubmissionRepository>(MockBehavior.Strict);
        var receipt=new LabRequestSubmissionDto(org.ToString(),id.ToString(),"submitted","1122334455667788",DateTimeOffset.UtcNow);
        repository.SetupSequence(x=>x.SubmitAsync(42,org,id,"Key",It.Is<byte[]>(b=>b.SequenceEqual(Convert.FromHexString("AABBCCDDEEFF0011"))),token))
            .ReturnsAsync(Result<LabRequestSubmissionDto>.Success(receipt))
            .ReturnsAsync(Result<LabRequestSubmissionDto>.Success(receipt))
            .ReturnsAsync(Result<LabRequestSubmissionDto>.Failure(LabRequestErrors.IdempotencyConflict()));
        var handler=new SubmitLabRequestHandler(actor.Object,repository.Object);
        (await handler.Handle(new(org,id,"Key",new("AABBCCDDEEFF0011")),token)).ShouldSucceed().Should().BeSameAs(receipt);
        (await handler.Handle(new(org,id,"Key",new("aabbccddeeff0011")),token)).ShouldSucceed().Should().BeSameAs(receipt);
        (await handler.Handle(new(org,id,"Key",new("AABBCCDDEEFF0011")),token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_IDEMPOTENCY_CONFLICT");
        repository.Verify(x=>x.SubmitAsync(42,org,id,"Key",It.IsAny<byte[]>(),token),Times.Exactly(3));
    }

    [Fact]
    public void SubmissionValidatorEnforcesRequestKeyBodyAndExactVersionContract()
    {
        var validator=new SubmitLabRequestValidator();
        var valid=new SubmitLabRequestCommand(9007199254740993L,9007199254741011L,"A",new("aabbccddeeff0011"));
        validator.TestValidate(valid).IsValid.Should().BeTrue();
        validator.TestValidate(valid with {RequestId=0}).ShouldHaveValidationErrorFor(x=>x.RequestId);
        validator.TestValidate(valid with {IdempotencyKey="bad/key"}).ShouldHaveValidationErrorFor(x=>x.IdempotencyKey)
            .WithMessage("A 1–128 character ASCII idempotency key is required.");
        validator.TestValidate(valid with {Body=null!}).ShouldHaveValidationErrorFor(x=>x.Body);
        validator.TestValidate(valid with {Body=new("AABBCCDDEEFF001G")}).ShouldHaveValidationErrorFor(x=>x.Body.Version)
            .WithMessage("An exact 16-hex-character version is required.");
    }
}
