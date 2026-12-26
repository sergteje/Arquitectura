using System.Net;
using System.Net.Http.Json;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.LabRequests.Importing;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Mediator;

public sealed class LabRequestImportGeneratedDispatchTests
{
    [Fact]
    public async Task DisabledImportDoesNotBreakOtherGeneratedRequestsAndRoutesAreAbsent()
    {
        var token=TestContext.Current.CancellationToken;
        const long organization=9007199254740993L;
        var id=Guid.NewGuid();
        var current=new Mock<ICurrentUser>();current.SetupGet(x=>x.IsAuthenticated).Returns(true);current.SetupGet(x=>x.UserId).Returns(42);
        var requests=new Mock<ILabRequestRepository>(MockBehavior.Strict);
        requests.Setup(x=>x.ListAsync(42,organization,1,20,token)).ReturnsAsync(Result<LabRequestPage>.Success(new([],0,1,20)));
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Documents:Enabled","false");
            builder.UseSetting("ConnectionStrings:DefaultConnection"," ");
            builder.UseSetting("Jwt:Key",Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services=>
            {
                services.RemoveAll<ICurrentUser>();services.AddSingleton(current.Object);
                services.RemoveAll<ILabRequestRepository>();services.AddSingleton(requests.Object);
            });
        });
        using var scope=factory.Services.CreateScope();
        var mediator=scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();
        (await mediator.Send<ListLabRequestsQuery,Result<LabRequestPage,RequestError>>(new(organization,1,20),token)).ShouldSucceed();
        (await mediator.Send<PreviewLabRequestImportCommand,Result<LabRequestImportPreview,RequestError>>(new(organization,id),token))
            .ShouldFail().Error.Code.Should().Be("LAB_IMPORT_NOT_AVAILABLE");
        (await mediator.Send<CommitLabRequestImportCommand,Result<LabRequestImportReceipt,RequestError>>(new(organization,id),token))
            .ShouldFail().Error.Code.Should().Be("LAB_IMPORT_NOT_AVAILABLE");
        using var client=factory.CreateClient();
        using var login=await client.PostAsJsonAsync("/api/auth/login",new{email="",password=""},token);
        login.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var preview=await client.PostAsync($"/api/organizations/{organization}/lab-requests/imports/{id}/preview",null,token);
        using var commit=await client.PostAsync($"/api/organizations/{organization}/lab-requests/imports/{id}/commit",null,token);
        preview.StatusCode.Should().Be(HttpStatusCode.NotFound);
        commit.StatusCode.Should().Be(HttpStatusCode.NotFound);
        requests.VerifyAll();
    }

    [Fact]
    public async Task ConcreteGeneratedDispatchPreservesResultValidationActorScopeAndReceipt()
    {
        var token = TestContext.Current.CancellationToken;
        const long organization = 9007199254740993L;
        var id = Guid.NewGuid();
        var current = new Mock<ICurrentUser>();
        var isAuthenticated = true;
        current.SetupGet(x => x.IsAuthenticated).Returns(() => isAuthenticated);
        current.SetupGet(x => x.UserId).Returns(42);

        var snapshot = new LabRequestImportSnapshot(new string('A', 64), [new(2, null, "Neutral", null, "Line", [])]);
        var preview = new LabRequestImportPreview(id, snapshot.Sha256Hex, DateTimeOffset.UtcNow.AddHours(1), snapshot.Rows, true, null, null);
        var receipt = new LabRequestImportReceipt(id, 1, DateTimeOffset.UtcNow);
        var access = new Mock<IOrganizationPermissionAccess>(MockBehavior.Strict);
        access.Setup(x => x.RequireAsync(organization, OrganizationPermissionCodes.ReadRequests, token))
            .ReturnsAsync(Result<long>.Success(organization));
        access.Setup(x => x.RequireAsync(organization, OrganizationPermissionCodes.WriteRequests, token))
            .ReturnsAsync(Result<long>.Success(organization));
        access.Setup(x => x.RequireAsync(organization, OrganizationPermissionCodes.ReadRequestNotes, token))
            .ReturnsAsync(Result<long>.Success(organization));
        var reader = new Mock<ILabRequestImportReader>(MockBehavior.Strict);
        reader.Setup(x => x.ReadAsync(organization, id, token)).ReturnsAsync(Result<LabRequestImportSnapshot>.Success(snapshot));
        var repository = new Mock<ILabRequestImportRepository>(MockBehavior.Strict);
        repository.Setup(x=>x.CheckEnabledAsync(42,organization,token)).ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.StorePreviewAsync(42, organization, id, snapshot, token))
            .ReturnsAsync(Result<LabRequestImportPreview>.Success(preview));
        repository.SetupSequence(x => x.CommitAsync(42, organization, id, token))
            .ReturnsAsync(Result<LabRequestImportReceipt>.Success(receipt))
            .ReturnsAsync(Result<LabRequestImportReceipt>.Failure(LabRequestImportErrors.NotCommittable()));

        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Documents:Enabled","true");
            builder.UseSetting("Documents:Storage:RootDirectory",Path.Combine(Path.GetTempPath(),"lab-import-mediator-"+Guid.NewGuid().ToString("N")));
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ILabRequestImportReader>();
                services.RemoveAll<ILabRequestImportRepository>();
                services.RemoveAll<IOrganizationPermissionAccess>();
                services.AddSingleton(current.Object);
                services.AddSingleton(access.Object);
                services.AddSingleton(reader.Object);
                services.AddSingleton(repository.Object);
            });
        });
        using var scope = factory.Services.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();

        (await mediator.Send<PreviewLabRequestImportCommand, Result<LabRequestImportPreview, RequestError>>(new(organization, id), token))
            .ShouldSucceed().Should().BeSameAs(preview);
        (await mediator.Send<CommitLabRequestImportCommand, Result<LabRequestImportReceipt, RequestError>>(new(organization, id), token))
            .ShouldSucceed().Should().BeSameAs(receipt);
        (await mediator.Send<CommitLabRequestImportCommand, Result<LabRequestImportReceipt, RequestError>>(new(organization, id), token))
            .ShouldFail().Error.Code.Should().Be("LAB_IMPORT_NOT_COMMITTABLE");

        (await mediator.Send<PreviewLabRequestImportCommand, Result<LabRequestImportPreview, RequestError>>(new(0, id), token))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<PreviewLabRequestImportCommand, Result<LabRequestImportPreview, RequestError>>(new(organization, Guid.Empty), token))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<CommitLabRequestImportCommand, Result<LabRequestImportReceipt, RequestError>>(new(0, id), token))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<CommitLabRequestImportCommand, Result<LabRequestImportReceipt, RequestError>>(new(organization, Guid.Empty), token))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");

        isAuthenticated = false;
        (await mediator.Send<PreviewLabRequestImportCommand, Result<LabRequestImportPreview, RequestError>>(new(organization, id), token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<CommitLabRequestImportCommand, Result<LabRequestImportReceipt, RequestError>>(new(organization, id), token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        repository.VerifyAll();
        reader.VerifyAll();
        access.VerifyAll();
    }
}
