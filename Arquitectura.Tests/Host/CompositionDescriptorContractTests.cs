using Arquitectura.Host.Web.Notifications;
using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.DependencyInjection;
using BuildingBlocks.Infrastructure.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Modules.Notifications.Features;
using Modules.Notifications.Infrastructure.DependencyInjection;
using Modules.Notifications.Infrastructure.Jobs;
using Modules.Notifications.Persistence;
using Modules.Organizations.Contracts;
using Modules.Organizations.Features;
using Modules.Organizations.Infrastructure.DependencyInjection;
using Modules.Organizations.Persistence;
using Moq;
using StackExchange.Redis;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class CompositionDescriptorContractTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SharedInfrastructure_RegistersOptionsAndFallbackDescriptorsWithoutResolvingThem(bool configured)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configured
            ? new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "synthetic-database-option",
                ["Redis:Connection"] = "synthetic-redis-option"
            }
            : new Dictionary<string, string?>()).Build();
        var services = new ServiceCollection();
        var clock = new FakeTimeProvider();
        if (configured)
            services.AddSingleton<TimeProvider>(clock);

        Assert.Same(services, services.AddBuildingBlocksInfrastructure(configuration));

        Assert.Same(configured ? clock : TimeProvider.System,
            Descriptor<TimeProvider>(services).ImplementationInstance);
        Assert.Equal(configured ? "synthetic-database-option" : string.Empty,
            Configured<DatabaseOptions>(services).ConnectionString);
        Assert.Equal(configured ? "synthetic-redis-option" : "localhost:6379",
            Configured<RedisOptions>(services).Connection);
        AssertRegistration<IDbConnectionFactory>(services, "DbConnectionFactory", ServiceLifetime.Scoped);
        AssertRegistration<IUnitOfWorkFactory>(services, "UnitOfWorkFactory", ServiceLifetime.Scoped);
        AssertRegistration<IDistributedCacheService>(services, "RedisCacheService", ServiceLifetime.Scoped);
        var connection = Descriptor<IConnectionMultiplexer>(services);
        Assert.Equal(ServiceLifetime.Singleton, connection.Lifetime);
        Assert.NotNull(connection.ImplementationFactory);
        AssertRegistration<IFailureAlertQueue>(services, "NullFailureAlertQueue", ServiceLifetime.Singleton);
        AssertRegistration<IJobLifecycleEventQueue>(services, "NullJobLifecycleEventQueue", ServiceLifetime.Singleton);
        AssertRegistration<IBackgroundJobQueue>(services, "UnavailableBackgroundJobQueue", ServiceLifetime.Singleton);
        AssertRegistration<IRecurringJobScheduler>(services, "UnavailableRecurringJobScheduler", ServiceLifetime.Singleton);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AlertEmailRegistration_PreservesOverridesAndSelectsDescriptorWithoutResolvingTransport(bool shared)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Notifications:Email:DeduplicationWindowMinutes"] = "23",
            ["Notifications:Email:JobEventWindowMinutes"] = "45",
            ["Notifications:Email:UseSharedDeduplication"] = shared ? "true" : "false"
        }).Build();
        var clock = new FakeTimeProvider();
        var sender = new Mock<IEmailSender>(MockBehavior.Strict);
        var services = new ServiceCollection()
            .AddSingleton<IFailureAlertQueue, NullFailureAlertQueue>()
            .AddSingleton<IJobLifecycleEventQueue, NullJobLifecycleEventQueue>();
        if (shared)
            services.AddSingleton<TimeProvider>(clock).AddSingleton<IEmailSender>(sender.Object);

        Assert.Same(services, services.AddFailureAlertEmails(configuration));

        if (shared)
        {
            Assert.Same(clock, Descriptor<TimeProvider>(services).ImplementationInstance);
            Assert.Same(sender.Object, Descriptor<IEmailSender>(services).ImplementationInstance);
        }
        else
        {
            Assert.Same(TimeProvider.System, Descriptor<TimeProvider>(services).ImplementationInstance);
            AssertRegistration<IEmailSender>(services, nameof(SmtpEmailSender), ServiceLifetime.Singleton);
        }
        var options = Configured<EmailNotificationOptions>(services);
        Assert.Equal(23, options.DeduplicationWindowMinutes);
        Assert.Equal(45, options.JobEventWindowMinutes);
        Assert.Equal(shared, options.UseSharedDeduplication);
        AssertRegistration<EmailTemplateRenderer>(services, nameof(EmailTemplateRenderer), ServiceLifetime.Singleton);
        AssertRegistration<SendFailureAlertJob>(services, nameof(SendFailureAlertJob), ServiceLifetime.Scoped);
        AssertRegistration<SendJobLifecycleEventJob>(services, nameof(SendJobLifecycleEventJob), ServiceLifetime.Scoped);
        AssertRegistration<IFailureAlertQueue>(services, "BackgroundJobFailureAlertQueue", ServiceLifetime.Singleton);
        AssertRegistration<IJobLifecycleEventQueue>(services, "BackgroundJobJobLifecycleEventQueue", ServiceLifetime.Singleton);
        var deduplicator = Descriptor<IFailureAlertDeduplicator>(services);
        Assert.Equal(ServiceLifetime.Singleton, deduplicator.Lifetime);
        if (shared)
            Assert.NotNull(deduplicator.ImplementationFactory);
        else
            Assert.Equal(typeof(FailureAlertDeduplicator), deduplicator.ImplementationType);
        sender.VerifyNoOtherCalls();
    }

    [Fact]
    public void NotificationsRegistration_DeclaresRequiredConsumerAndOrdinaryScopedServices()
    {
        var services = new ServiceCollection();

        Assert.Same(services, services.AddOrganizationNotifications());

        AssertRegistration<IOrganizationNotificationRepository>(services, "OrganizationNotificationRepository", ServiceLifetime.Scoped);
        AssertRegistration<OrganizationInbox>(services, nameof(OrganizationInbox), ServiceLifetime.Scoped);
        AssertRegistration<ILabRequestOutboxConsumer>(services, nameof(LabNotificationOutboxConsumer), ServiceLifetime.Scoped);
        var requirement = Descriptor<LabRequestOutboxConsumerRequirement>(services);
        Assert.Equal(ServiceLifetime.Singleton, requirement.Lifetime);
        Assert.Equal(LabNotificationOutboxConsumer.ReceiverName,
            Assert.IsType<LabRequestOutboxConsumerRequirement>(requirement.ImplementationInstance).Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrganizationJobPanelRegistration_PreservesExplicitReportOption(bool includeReports)
    {
        var services = new ServiceCollection();

        Assert.Same(services, services.AddOrganizationJobPanel(includeReports));

        var descriptor = Descriptor<OrganizationJobPanelOptions>(services);
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        Assert.Equal(includeReports, Assert.IsType<OrganizationJobPanelOptions>(descriptor.ImplementationInstance).IncludeReports);
        AssertRegistration<IOrganizationJobPanelRepository>(services, "OrganizationJobPanelRepository", ServiceLifetime.Scoped);
        AssertRegistration<IOrganizationJobPanel>(services, "OrganizationJobPanel", ServiceLifetime.Scoped);
    }

    [Fact]
    public void OrganizationsRegistration_DeclaresSettingsAndDocumentSeriesScopedServices()
    {
        var services = new ServiceCollection();

        Assert.Same(services, services.AddOrganizationsModule());

        AssertRegistration<IOrganizationSettingsRepository>(services, "OrganizationSettingsRepository", ServiceLifetime.Scoped);
        AssertRegistration<OrganizationSettingsService>(services, nameof(OrganizationSettingsService), ServiceLifetime.Scoped);
        AssertRegistration<IDocumentSeriesRepository>(services, "DocumentSeriesRepository", ServiceLifetime.Scoped);
        AssertRegistration<DocumentSeriesService>(services, nameof(DocumentSeriesService), ServiceLifetime.Scoped);
    }

    [Fact]
    public async Task DefaultHealthRegistration_RegistersLocalHealthyLivenessCheck()
    {
        var builder = new HostApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        Assert.Same(builder, builder.AddDefaultHealthChecks());

        var options = Configured<HealthCheckServiceOptions>(builder.Services);
        var registration = Assert.Single(options.Registrations);
        Assert.Equal("self", registration.Name);
        Assert.Contains("live", registration.Tags);
        // The delegate check is local and needs no resolved service or running host.
        var provider = new Mock<IServiceProvider>(MockBehavior.Strict);
        var check = registration.Factory(provider.Object);
        var result = await check.CheckHealthAsync(new HealthCheckContext { Registration = registration },
            TestContext.Current.CancellationToken);
        Assert.Equal(HealthStatus.Healthy, result.Status);
        provider.VerifyNoOtherCalls();
    }

    private static ServiceDescriptor Descriptor<TService>(IServiceCollection services) =>
        Assert.Single(services, descriptor => descriptor.ServiceType == typeof(TService));

    private static void AssertRegistration<TService>(IServiceCollection services, string implementation, ServiceLifetime lifetime)
    {
        var descriptor = Descriptor<TService>(services);
        Assert.Equal(lifetime, descriptor.Lifetime);
        Assert.Equal(implementation, descriptor.ImplementationType?.Name);
    }

    private static TOptions Configured<TOptions>(IServiceCollection services) where TOptions : class, new()
    {
        var options = new TOptions();
        var descriptor = Descriptor<IConfigureOptions<TOptions>>(services);
        // Configure a fresh options object directly from the registration; never build a provider.
        Assert.IsAssignableFrom<IConfigureOptions<TOptions>>(descriptor.ImplementationInstance).Configure(options);
        return options;
    }
}
