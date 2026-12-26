using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Mediator;

public sealed class LabCustomFieldGeneratedDispatchTests
{
    [Fact]
    public async Task ConcreteGeneratedDispatchEnforcesCustomSchemaContracts()
    {
        const long org=9007199254740993L,field=9007199254741001L;
        const string version="AABBCCDDEEFF0011";
        var ct=TestContext.Current.CancellationToken;
        var current=new Mock<ICurrentUser>();
        current.SetupGet(x=>x.IsAuthenticated).Returns(true);
        current.SetupGet(x=>x.UserId).Returns(42);
        var repository=new Mock<ILabRequestRepository>(MockBehavior.Strict);
        var schema=new LabCustomFieldSchemaDto(version,[new(field.ToString(),"Fixture","text",false,true,[])]);
        var receipt=new MutationLabCustomFieldDto(version,field.ToString());
        var body=new SaveLabCustomFieldBody(version,"Fixture","text",false,true,[]);
        repository.Setup(x=>x.GetCustomFieldsAsync(42,org,false,ct)).ReturnsAsync(Result<LabCustomFieldSchemaDto>.Success(schema));
        repository.Setup(x=>x.SaveCustomFieldAsync(42,org,null,It.Is<byte[]>(b=>b.SequenceEqual(Convert.FromHexString(version))),body,ct))
            .ReturnsAsync(Result<MutationLabCustomFieldDto>.Success(receipt));
        repository.Setup(x=>x.SaveCustomFieldAsync(42,org,field,It.Is<byte[]>(b=>b.SequenceEqual(Convert.FromHexString(version))),body,ct))
            .ReturnsAsync(Result<MutationLabCustomFieldDto>.Success(receipt));
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection"," ");
            builder.UseSetting("Jwt:Key",Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services=>
            {
                services.AddSingleton(current.Object);
                services.AddSingleton(repository.Object);
            });
        });
        using var scope=factory.Services.CreateScope();
        var mediator=scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();
        (await mediator.Send<GetLabCustomFieldSchemaQuery,Result<LabCustomFieldSchemaDto,RequestError>>(new(org,false),ct))
            .ShouldSucceed().Should().BeSameAs(schema);
        (await mediator.Send<CreateLabCustomFieldCommand,Result<MutationLabCustomFieldDto,RequestError>>(new(org,body),ct))
            .ShouldSucceed().Should().BeSameAs(receipt);
        (await mediator.Send<UpdateLabCustomFieldCommand,Result<MutationLabCustomFieldDto,RequestError>>(new(org,field,body),ct))
            .ShouldSucceed().Should().BeSameAs(receipt);
        (await mediator.Send<GetLabCustomFieldSchemaQuery,Result<LabCustomFieldSchemaDto,RequestError>>(new(0,false),ct))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<CreateLabCustomFieldCommand,Result<MutationLabCustomFieldDto,RequestError>>(new(org,null!),ct))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<UpdateLabCustomFieldCommand,Result<MutationLabCustomFieldDto,RequestError>>(new(org,0,body),ct))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<CreateLabCustomFieldCommand,Result<MutationLabCustomFieldDto,RequestError>>(new(org,body with { Type="script" }),ct))
            .ShouldFail().Error.Code.Should().Be("LAB_CUSTOM_FIELD_INVALID");
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
    }
}
