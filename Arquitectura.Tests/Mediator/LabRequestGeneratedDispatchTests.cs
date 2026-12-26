using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Mediator;

public sealed class LabRequestGeneratedDispatchTests
{
    [Fact]
    public async Task ConcreteGeneratedDispatchPreservesAuthorizationValidationAndSqlResults()
    {
        var token = TestContext.Current.CancellationToken;
        const long org = 9007199254740993L, id = 9007199254741011L;
        var current = new Mock<ICurrentUser>();
        var isAuthenticated = true;
        current.SetupGet(x => x.IsAuthenticated).Returns(() => isAuthenticated);
        current.SetupGet(x => x.UserId).Returns(42);

        var now = DateTimeOffset.UtcNow;
        var value = new LabRequestDto(org.ToString(), id.ToString(), "Fixture", null, "draft",
            "AABBCCDDEEFF0011", now, now, [new(1, "Line")]);
        var page = new LabRequestPage([new(org.ToString(), id.ToString(), value.Subject,
            value.State, value.Version, now, now)], 1, 1, 20);
        var body = new SaveLabRequestBody("Fixture", null, ["Line"]);
        var update = body with { Version = value.Version };
        var repository = new Mock<ILabRequestRepository>(MockBehavior.Strict);
        repository.Setup(x => x.ListAsync(42, org, 1, 20, token)).ReturnsAsync(Result<LabRequestPage>.Success(page));
        repository.Setup(x => x.GetAsync(42, org, id, token)).ReturnsAsync(Result<LabRequestDto>.Success(value));
        repository.Setup(x => x.SaveAsync(42, org, null, null, body, token)).ReturnsAsync(Result<LabRequestDto>.Failure(LabRequestErrors.Forbidden()));
        repository.Setup(x => x.SaveAsync(42, org, id, It.Is<byte[]>(version => version.SequenceEqual(Convert.FromHexString(value.Version))),
            update, token)).ReturnsAsync(Result<LabRequestDto>.Failure(LabRequestErrors.Conflict()));

        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(current.Object);
                services.AddSingleton(repository.Object);
            });
        });
        using var scope = factory.Services.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();

        // Concrete generic dispatch uses the generated typed path (not the ISender adapter).
        (await mediator.Send<ListLabRequestsQuery, Result<LabRequestPage, RequestError>>(new(org,1,20),token))
            .ShouldSucceed().Should().BeSameAs(page);
        (await mediator.Send<GetLabRequestQuery, Result<LabRequestDto, RequestError>>(new(org,id),token))
            .ShouldSucceed().Should().BeSameAs(value);
        (await mediator.Send<CreateLabRequestCommand, Result<LabRequestDto, RequestError>>(new(org,body),token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await mediator.Send<UpdateLabRequestCommand, Result<LabRequestDto, RequestError>>(new(org,id,update),token))
            .ShouldFail().Error.Code.Should().Be("LAB_REQUEST_CONFLICT");

        (await mediator.Send<ListLabRequestsQuery, Result<LabRequestPage, RequestError>>(new(org,1,101),token))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<GetLabRequestQuery, Result<LabRequestDto, RequestError>>(new(org,0),token))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<CreateLabRequestCommand, Result<LabRequestDto, RequestError>>(new(org,null!),token))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<CreateLabRequestCommand, Result<LabRequestDto, RequestError>>(new(org,body with { Subject = null }),token))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<CreateLabRequestCommand, Result<LabRequestDto, RequestError>>(new(org,body with { Lines = null }),token))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<UpdateLabRequestCommand, Result<LabRequestDto, RequestError>>(new(org,id,body),token))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");

        isAuthenticated = false;
        (await mediator.Send<ListLabRequestsQuery, Result<LabRequestPage, RequestError>>(new(org,1,20),token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<GetLabRequestQuery, Result<LabRequestDto, RequestError>>(new(org,id),token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<CreateLabRequestCommand, Result<LabRequestDto, RequestError>>(new(org,body),token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<UpdateLabRequestCommand, Result<LabRequestDto, RequestError>>(new(org,id,update),token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
    }
}
