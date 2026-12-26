using Arquitectura.Host.Web.Notifications;
using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.DependencyInjection;
using BuildingBlocks.Infrastructure.Notifications;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Modules.Auth.Contracts;
using Modules.Auth.Infrastructure.DependencyInjection;
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using Modules.DataTable.Infrastructure.DependencyInjection;
using Modules.Documents.Infrastructure.DependencyInjection;
using Modules.LabRequests.Infrastructure.DependencyInjection;
using Modules.Organizations.Infrastructure.DependencyInjection;
using Modules.Notifications.Contracts;
using Modules.Notifications.Infrastructure.DependencyInjection;
using Modules.Weather.Infrastructure.DependencyInjection;
using Moq;
using ResulTus;
using ResulTus.Testing;
using StackExchange.Redis;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class IdentityCompositionTests
{
    [Fact]
    public async Task TransientGeneratedMediator_StillValidatesAccountRecoveryAndResolvesOwnScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var token = AccountToken.Generate();
        var replacement = Guid.NewGuid().ToString();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            ["Notifications:Email:UseSharedDeduplication"] = "true"
        }).Build();

        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Development");
        var requests = new Mock<IAccountRecoveryRequests>();
        requests.SetupGet(x => x.Enabled).Returns(true);
        var mail = new Mock<IEmailSender>(MockBehavior.Strict);
        var repositories = new List<Mock<IUserRepository>>();
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(config)
            .AddSingleton(environment.Object)
            .AddSingleton(Mock.Of<IConnectionMultiplexer>())
            .AddScoped(_ => Mock.Of<IDistributedCacheService>())
            .AddScoped(_ => Mock.Of<ICurrentUser>())
            .AddSingleton(mail.Object)
            .AddBuildingBlocksInfrastructure(config)
            .AddFailureAlertEmails(config)
            .AddAuthModule(config)
            .AddLabRequestsModule(config)
            .AddDocumentsModule(config)
            .AddOrganizationsModule()
            .AddOrganizationNotifications()
            .AddSingleton(Mock.Of<INotificationWakePublisher>())
            .AddWeatherModule(config)
            .AddDataTableModule(config);

        services.RemoveAll<IAccountRecoveryRequests>();
        services.AddSingleton(requests.Object);
        services.RemoveAll<IUserRepository>();
        services.AddScoped<IUserRepository>(_ =>
        {
            var repository = new Mock<IUserRepository>(MockBehavior.Strict);
            repository.Setup(x => x.ResetPasswordAsync(AccountToken.Hash(token), It.IsAny<string>(), ct))
                .ReturnsAsync(Result<bool>.Success(true));
            repositories.Add(repository);
            return repository.Object;
        });

        // The real source-generated registration supports this lifetime. The
        // actual Host composition continues to use Scoped by default.
        services.AddResulTusMediator(ServiceLifetime.Transient);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        provider.GetRequiredService<IEmailSender>().Should().BeSameAs(mail.Object);
        provider.GetRequiredService<IFailureAlertDeduplicator>().Should().BeOfType<RedisFailureAlertDeduplicator>();

        for (var scopeNumber = 0; scopeNumber < 2; scopeNumber++)
        {
            using var scope = provider.CreateScope();
            var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();
            mediator.Should().NotBeSameAs(scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>());
            repositories.Should().HaveCount(scopeNumber + 1, "the transient dispatcher must share only its scope's repository");
            var repository = repositories[scopeNumber];

            var rejected = await mediator.Send<ResetPasswordCommand, Result<Unit, RequestError>>(
                new ResetPasswordCommand(new ResetPasswordRequest(token, "abc")), ct);
            rejected.ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
            repository.VerifyNoOtherCalls();

            var accepted = await mediator.Send<ResetPasswordCommand, Result<Unit, RequestError>>(
                new ResetPasswordCommand(new ResetPasswordRequest(token, replacement)), ct);
            accepted.ShouldSucceed();
            repository.VerifyAll();
        }

        mail.VerifyNoOtherCalls();
    }

    [Fact]
    public void ActualSecureStartup_RejectsUnsafeCredentialsBeforeAnyServiceAccess()
    {
        // Never run this startup probe on a machine with mounted deployment
        // secrets: it must fail before SQL, Redis, or SMTP can be configured.
        Assert.False(Directory.Exists("/run/secrets") && Directory.EnumerateFileSystemEntries("/run/secrets").Any(),
            "Secure startup probe needs an isolated environment without mounted secrets.");
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Deployment:RequireSecureSettings", "true");
            builder.UseSetting("Jwt:Key", "short");
            builder.UseSetting("ApiKey:Key", "short");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Auth:AccountRecovery:Enabled", "false");
        });
        var create = () => factory.CreateClient();
        create.Should().Throw<InvalidOperationException>()
            .WithMessage("Production requires strong JWT and machine credentials.");
    }
}
