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

public sealed class LabRequestTests
{
    private static readonly SaveLabRequestBody ValidBody = new("Fixture", null, ["First", "Second"]);
    private static ICurrentUser Actor(bool authenticated, int? id)
    {
        var mock = new Mock<ICurrentUser>();
        mock.SetupGet(x => x.IsAuthenticated).Returns(authenticated);
        mock.SetupGet(x => x.UserId).Returns(id);
        return mock.Object;
    }

    [Theory]
    [InlineData(false, 33)]
    [InlineData(true, null)]
    [InlineData(true, 0)]
    public async Task InvalidActorDoesNotTouchPersistence(bool authenticated, int? id)
    {
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<ILabRequestRepository>(MockBehavior.Strict);
        var service = new LabRequestService(Actor(authenticated, id), repository.Object);
        (await service.ListAsync(new(1, 1, 20), token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await service.GetAsync(new(1, 2), token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await service.CreateAsync(new(1, ValidBody), token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await service.CreateAsync(new(1, null!), token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await service.UpdateAsync(new(1, 2, null!), token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await service.UpdateAsync(new(1, 2, ValidBody), token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task InvalidScopesAndContentFailClosedEvenWhenCalledDirectly()
    {
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<ILabRequestRepository>(MockBehavior.Strict);
        var service = new LabRequestService(Actor(true, 33), repository.Object);
        (await service.ListAsync(new(0, 1, 20), token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await service.ListAsync(new(1, 0, 20), token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.ListAsync(new(1, 1, 101), token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.GetAsync(new(1, 0), token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");

        foreach (var invalid in new[]
        {
            ValidBody with { Subject = null },
            ValidBody with { Subject = new string('s', 201) },
            ValidBody with { Notes = new string('n', 1001) },
            ValidBody with { Lines = null },
            ValidBody with { Lines = [] },
            ValidBody with { Lines = [null] },
            ValidBody with { Lines = [" "] },
            ValidBody with { Lines = [new string('x', 201)] },
            ValidBody with { Lines = Enumerable.Repeat<string?>("x", 51).ToList() },
            ValidBody with { Version = "0011223344556677" }
        })
            (await service.CreateAsync(new(1, invalid), token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");

        (await service.CreateAsync(new(1, null!), token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.UpdateAsync(new(1, 2, null!), token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.UpdateAsync(new(1, 2, ValidBody), token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.UpdateAsync(new(1, 2, ValidBody with { Version = "not-a-version" }), token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.UpdateAsync(new(1, 0, ValidBody with { Version = "AABBCCDDEEFF0011" }), token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.UpdateAsync(new(1, 2, ValidBody with { Version = "AABBCCDDEEFF001G" }), token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.CreateAsync(new(1, ValidBody with { Lines = ["Valid", " "] }), token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HandlersPreserveActorAndBigintIdentityAndCompareVersionExactly()
    {
        var token = TestContext.Current.CancellationToken;
        const long org = 9007199254740993L, id = 9007199254741011L;
        var now = DateTimeOffset.UtcNow;
        var value = new LabRequestDto(org.ToString(), id.ToString(), "Fixture", null, "draft",
            "AABBCCDDEEFF0011", now, now, [new(1,"First"), new(2,"Second")]);
        var page = new LabRequestPage([new(org.ToString(), id.ToString(),"Fixture","draft",value.Version,now,now)],1,1,1);
        var repository = new Mock<ILabRequestRepository>(MockBehavior.Strict);
        repository.Setup(x => x.ListAsync(33, org, 1, 1, token)).ReturnsAsync(Result<LabRequestPage>.Success(page));
        var lastPage = new LabRequestPage([],0,LabRequestRules.MaximumPage,LabRequestRules.MaximumPageSize);
        repository.Setup(x => x.ListAsync(33,org,LabRequestRules.MaximumPage,LabRequestRules.MaximumPageSize,token))
            .ReturnsAsync(Result<LabRequestPage>.Success(lastPage));
        repository.Setup(x => x.GetAsync(33, org, id, token)).ReturnsAsync(Result<LabRequestDto>.Success(value));
        repository.Setup(x => x.SaveAsync(33, org, null, null, ValidBody, token)).ReturnsAsync(Result<LabRequestDto>.Success(value));
        var update = ValidBody with { Version = "aabbccddeeff0011" };
        repository.Setup(x => x.SaveAsync(33, org, id, It.Is<byte[]>(bytes => bytes.SequenceEqual(Convert.FromHexString(value.Version))),
            update, token)).ReturnsAsync(Result<LabRequestDto>.Failure(LabRequestErrors.Conflict()));

        var service = new LabRequestService(Actor(true, 33), repository.Object);
        (await new ListLabRequestsHandler(service).Handle(new(org,1,1),token)).ShouldSucceed().Should().BeSameAs(page);
        (await new ListLabRequestsHandler(service).Handle(new(org,LabRequestRules.MaximumPage,LabRequestRules.MaximumPageSize),token))
            .ShouldSucceed().Should().BeSameAs(lastPage);
        (await new GetLabRequestHandler(service).Handle(new(org,id),token)).ShouldSucceed().Should().BeSameAs(value);
        (await new CreateLabRequestHandler(service).Handle(new(org,ValidBody),token)).ShouldSucceed().Should().BeSameAs(value);
        (await new UpdateLabRequestHandler(service).Handle(new(org,id,update),token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_CONFLICT");
        repository.VerifyAll();
    }

    private static SaveLabRequestBody MaximumContent() =>
        new(new string('s',LabRequestRules.MaximumTextLength),new string('n',LabRequestRules.MaximumNotesLength),
            Enumerable.Repeat<string?>(new string('x',LabRequestRules.MaximumTextLength),LabRequestRules.MaximumLines).ToList());

    [Fact]
    public void ContentRulesAcceptExactBoundsAndRejectMixedInvalidWireValues()
    {
        var body=MaximumContent();
        LabRequestRules.IsContent(body).Should().BeTrue();
        LabRequestRules.IsText(new string('s',LabRequestRules.MaximumTextLength)).Should().BeTrue();
        LabRequestRules.IsLines(body.Lines).Should().BeTrue();
        LabRequestRules.IsVersion("aabbccddeeff0011").Should().BeTrue();
        LabRequestRules.IsVersion("AABBCCDDEEFF001G").Should().BeFalse();
        LabRequestRules.IsLines(["Valid"," "]).Should().BeFalse();
        LabRequestRules.IsContent(body with {Notes=new string('n',LabRequestRules.MaximumNotesLength+1)}).Should().BeFalse();
    }

    [Fact]
    public void ListAndGetValidatorsEnforcePageAndIdentityBoundaries()
    {
        var list=new ListLabRequestsValidator();
        var valid=new ListLabRequestsQuery(1,LabRequestRules.MaximumPage,LabRequestRules.MaximumPageSize);
        list.TestValidate(valid).IsValid.Should().BeTrue();
        list.TestValidate(new ListLabRequestsQuery(1,1,1)).IsValid.Should().BeTrue();
        list.TestValidate(valid with {Page=0}).ShouldHaveValidationErrorFor(x=>x.Page);
        list.TestValidate(valid with {Page=LabRequestRules.MaximumPage+1}).ShouldHaveValidationErrorFor(x=>x.Page);
        list.TestValidate(valid with {PageSize=0}).ShouldHaveValidationErrorFor(x=>x.PageSize);
        list.TestValidate(valid with {PageSize=LabRequestRules.MaximumPageSize+1}).ShouldHaveValidationErrorFor(x=>x.PageSize);
        var get=new GetLabRequestValidator();
        get.TestValidate(new GetLabRequestQuery(1,1)).IsValid.Should().BeTrue();
        get.TestValidate(new GetLabRequestQuery(1,0)).ShouldHaveValidationErrorFor(x=>x.RequestId);
    }

    [Fact]
    public void CreateValidatorEnforcesContentAndNoVersionWithSpecificErrors()
    {
        var validator=new CreateLabRequestValidator();
        var valid=new CreateLabRequestCommand(1,MaximumContent());
        validator.TestValidate(valid).IsValid.Should().BeTrue();
        validator.TestValidate(valid with {Body=valid.Body with {Notes=null}}).IsValid.Should().BeTrue();
        validator.TestValidate(valid with {Body=null!}).ShouldHaveValidationErrorFor(x=>x.Body);
        validator.TestValidate(valid with {Body=valid.Body with {Subject=" "}}).ShouldHaveValidationErrorFor(x=>x.Body.Subject)
            .WithMessage("A subject of 1–200 characters is required.");
        validator.TestValidate(valid with {Body=valid.Body with {Notes=new string('n',LabRequestRules.MaximumNotesLength+1)}})
            .ShouldHaveValidationErrorFor(x=>x.Body.Notes);
        validator.TestValidate(valid with {Body=valid.Body with {Lines=["Valid"," "]}}).ShouldHaveValidationErrorFor(x=>x.Body.Lines)
            .WithMessage("Provide 1–50 nonempty text lines of at most 200 characters.");
        validator.TestValidate(valid with {Body=valid.Body with {Version="AABBCCDDEEFF0011"}}).ShouldHaveValidationErrorFor(x=>x.Body.Version)
            .WithMessage("A new request must not specify a version.");
    }

    [Fact]
    public void UpdateValidatorEnforcesContentIdentityAndExactVersion()
    {
        var validator=new UpdateLabRequestValidator();
        var valid=new UpdateLabRequestCommand(1,2,MaximumContent() with {Version="aabbccddeeff0011"});
        validator.TestValidate(valid).IsValid.Should().BeTrue();
        validator.TestValidate(valid with {Body=valid.Body with {Notes=null}}).IsValid.Should().BeTrue();
        validator.TestValidate(valid with {RequestId=0}).ShouldHaveValidationErrorFor(x=>x.RequestId);
        validator.TestValidate(valid with {Body=null!}).ShouldHaveValidationErrorFor(x=>x.Body);
        validator.TestValidate(valid with {Body=valid.Body with {Subject=" "}}).ShouldHaveValidationErrorFor(x=>x.Body.Subject);
        validator.TestValidate(valid with {Body=valid.Body with {Notes=new string('n',LabRequestRules.MaximumNotesLength+1)}})
            .ShouldHaveValidationErrorFor(x=>x.Body.Notes);
        validator.TestValidate(valid with {Body=valid.Body with {Lines=["Valid",null]}}).ShouldHaveValidationErrorFor(x=>x.Body.Lines);
        validator.TestValidate(valid with {Body=valid.Body with {Version="AABBCCDDEEFF001G"}}).ShouldHaveValidationErrorFor(x=>x.Body.Version)
            .WithMessage("An exact 16-hex-character version is required.");
    }
}
