using System.Text.Json;
using BuildingBlocks.Abstractions.Identity;
using FluentAssertions;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Features;
using Modules.LabRequests.Persistence;
using Moq;
using ResulTus;
using ResulTus.Contracts;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabCustomFieldServiceTests
{
    [Fact]
    public async Task ServiceAndHandlersRejectInvalidScopeAndPreserveSchemaCas()
    {
        const long org=9007199254740993L,field=9007199254741001L;
        const string version="AABBCCDDEEFF0011";
        var ct=TestContext.Current.CancellationToken;
        var actor=new Mock<ICurrentUser>();
        var authenticated=false;
        actor.SetupGet(x=>x.IsAuthenticated).Returns(()=>authenticated);
        actor.SetupGet(x=>x.UserId).Returns(42);
        var repository=new Mock<ILabRequestRepository>(MockBehavior.Strict);
        var service=new LabRequestService(actor.Object,repository.Object);
        var body=new SaveLabCustomFieldBody(version,"Fixture","text",false,true,[]);
        (await service.GetCustomFieldsAsync(new(org,false),ct)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await service.CreateCustomFieldAsync(new(org,body),ct)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await service.UpdateCustomFieldAsync(new(org,field,body),ct)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        authenticated=true;
        (await service.GetCustomFieldsAsync(new(0,false),ct)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await service.CreateCustomFieldAsync(new(org,body with { Label=" " }),ct)).ShouldFail().Code.Should().Be("LAB_CUSTOM_FIELD_INVALID");
        var inactive=body with {IsActive=false};
        (await service.CreateCustomFieldAsync(new(org,inactive),ct)).ShouldFail().Code.Should().Be("LAB_CUSTOM_FIELD_INVALID");
        (await service.UpdateCustomFieldAsync(new(org,0,body),ct)).ShouldFail().Code.Should().Be("LAB_CUSTOM_FIELD_INVALID");
        (await service.UpdateCustomFieldAsync(new(org,field,body with { SchemaVersion="invalid" }),ct)).ShouldFail().Code.Should().Be("LAB_CUSTOM_FIELD_INVALID");
        var badValues=new SaveLabCustomFieldValues(version,[new(field.ToString(),JsonSerializer.SerializeToElement(1.2m))]);
        var bad=new SaveLabRequestBody("Fixture",null,["Line"],null,badValues);
        (await service.CreateAsync(new(org,bad),ct)).ShouldFail().Code.Should().Be("LAB_CUSTOM_FIELD_INVALID");
        (await service.UpdateAsync(new(org,field,bad with { Version=version }),ct)).ShouldFail().Code.Should().Be("LAB_CUSTOM_FIELD_INVALID");
        repository.VerifyNoOtherCalls();

        var schema=new LabCustomFieldSchemaDto(version,[new(field.ToString(),"Fixture","text",false,true,[])]);
        var saved=new MutationLabCustomFieldDto(version,field.ToString());
        repository.Setup(x=>x.GetCustomFieldsAsync(42,org,true,ct)).ReturnsAsync(Result<LabCustomFieldSchemaDto>.Success(schema));
        repository.Setup(x=>x.SaveCustomFieldAsync(42,org,null,It.Is<byte[]>(v=>v.SequenceEqual(Convert.FromHexString(version))),body,ct))
            .ReturnsAsync(Result<MutationLabCustomFieldDto>.Success(saved));
        repository.Setup(x=>x.SaveCustomFieldAsync(42,org,field,It.Is<byte[]>(v=>v.SequenceEqual(Convert.FromHexString(version))),body,ct))
            .ReturnsAsync(Result<MutationLabCustomFieldDto>.Failure(LabCustomFieldErrors.SchemaConflict()));
        (await new GetLabCustomFieldSchemaHandler(service).Handle(new(org,true),ct)).ShouldSucceed().Should().BeSameAs(schema);
        (await new CreateLabCustomFieldHandler(service).Handle(new(org,body),ct)).ShouldSucceed().Should().BeSameAs(saved);
        (await new UpdateLabCustomFieldHandler(service).Handle(new(org,field,body),ct)).ShouldFail().Error.Code.Should().Be("LAB_CUSTOM_FIELD_SCHEMA_CONFLICT");
        repository.Setup(x=>x.SaveCustomFieldAsync(42,org,field,It.Is<byte[]>(v=>v.SequenceEqual(Convert.FromHexString(version))),inactive,ct))
            .ReturnsAsync(Result<MutationLabCustomFieldDto>.Success(saved));
        (await new UpdateLabCustomFieldHandler(service).Handle(new(org,field,inactive),ct)).ShouldSucceed().Should().BeSameAs(saved);
        repository.VerifyAll();
    }

    private static SaveLabCustomFieldBody ValidBody() =>
        new("AABBCCDDEEFF0011", "Fixture", "text", false, true, []);

    private static string[] ContractIssues<T>(IContractValidator<T> validator, T request)
    {
        var result = validator.Validate(request);
        Assert.True(result.TryGetError(out var errors));
        Assert.NotNull(errors);
        return errors.Issues.Select(issue => $"{issue.Field}|{issue.Code}").ToArray();
    }

    [Fact]
    public void ReadSchemaContractRequiresPositiveOrganization()
    {
        var validator = new GetLabCustomFieldSchemaValidator();
        foreach (var invalid in new long[] { long.MinValue, -1, 0 })
            ContractIssues(validator, new GetLabCustomFieldSchemaQuery(invalid, false))
                .Should().Equal("OrganizationId|Contract.GreaterThan");
        foreach (var valid in new long[] { 1, long.MaxValue })
            validator.TestValidate(new GetLabCustomFieldSchemaQuery(valid, true)).IsValid.Should().BeTrue();
    }

    [Fact]
    public void CreateFieldContractRequiresOrganizationAndBodyIndependently()
    {
        var validator = new CreateLabCustomFieldValidator();
        var body = ValidBody();
        foreach (var invalid in new long[] { -1, 0 })
            ContractIssues(validator, new CreateLabCustomFieldCommand(invalid, body))
                .Should().Equal("OrganizationId|Contract.GreaterThan");
        ContractIssues(validator, new CreateLabCustomFieldCommand(1, null!))
            .Should().Equal("Body|Contract.NotNull");
        validator.TestValidate(new CreateLabCustomFieldCommand(1, body)).IsValid.Should().BeTrue();
        validator.TestValidate(new CreateLabCustomFieldCommand(long.MaxValue, body)).IsValid.Should().BeTrue();
    }

    [Fact]
    public void UpdateFieldContractRequiresPositiveIdsAndBodyIndependently()
    {
        var validator = new UpdateLabCustomFieldValidator();
        var body = ValidBody();
        foreach (var invalid in new long[] { -1, 0 })
        {
            ContractIssues(validator, new UpdateLabCustomFieldCommand(invalid, 1, body))
                .Should().Equal("OrganizationId|Contract.GreaterThan");
            ContractIssues(validator, new UpdateLabCustomFieldCommand(1, invalid, body))
                .Should().Equal("FieldId|Contract.GreaterThan");
        }
        ContractIssues(validator, new UpdateLabCustomFieldCommand(1, 1, null!))
            .Should().Equal("Body|Contract.NotNull");
        validator.TestValidate(new UpdateLabCustomFieldCommand(1, 1, body)).IsValid.Should().BeTrue();
        validator.TestValidate(new UpdateLabCustomFieldCommand(long.MaxValue, long.MaxValue, body)).IsValid.Should().BeTrue();
    }
}
