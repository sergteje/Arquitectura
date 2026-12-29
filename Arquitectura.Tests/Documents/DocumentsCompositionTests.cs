using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Infrastructure.Documents;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Modules.Documents.Contracts;
using Modules.Documents.Features;
using Modules.Documents.Infrastructure.DependencyInjection;
using Modules.Documents.Infrastructure.Jobs;
using Modules.Documents.Infrastructure.Persistence;
using Modules.Documents.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class DocumentsCompositionTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void RegistrationDescriptors_ExposeOnlyConfiguredReportAndRecoveryServices(bool reportsEnabled, bool hasConnection)
    {
        // A nonempty marker exercises the existing registration predicate. It is not a connection string,
        // and no database, file store, renderer or hosted service is ever resolved in this test.
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Documents:Storage:RootDirectory"] = "synthetic-root-label",
            ["ConnectionStrings:DefaultConnection"] = hasConnection ? "synthetic-nonconnection-marker" : " "
        }).Build();
        var services = new ServiceCollection();

        Assert.Same(services, services.AddDocumentsModule(configuration, reportsEnabled));

        AssertDescriptor<IPrivateDocumentFileStore, PrivateDocumentFileStore>(services, ServiceLifetime.Singleton);
        AssertDescriptor<IDocumentRepository, DocumentRepository>(services, ServiceLifetime.Scoped);
        AssertDescriptor<IDocumentTraceScope, DocumentTraceScope>(services, ServiceLifetime.Scoped);
        AssertDescriptor<IDocumentService, DocumentService>(services, ServiceLifetime.Scoped);
        var reader = Assert.Single(services.Where(service => service.ServiceType == typeof(IAuthorizedDocumentReader)));
        Assert.Equal(ServiceLifetime.Scoped, reader.Lifetime);
        Assert.NotNull(reader.ImplementationFactory);
        var clock = Assert.Single(services.Where(service => service.ServiceType == typeof(TimeProvider)));
        Assert.Equal(ServiceLifetime.Singleton, clock.Lifetime);
        Assert.Same(TimeProvider.System, clock.ImplementationInstance);

        var expectedHosted = new List<Type>();
        if (hasConnection) expectedHosted.Add(typeof(DocumentRecoveryService));
        if (reportsEnabled && hasConnection) expectedHosted.Add(typeof(PdfReportDispatchService));
        var hosted = services.Where(service => service.ServiceType == typeof(IHostedService)).ToArray();
        Assert.Equal(expectedHosted, hosted.Select(service => Assert.IsAssignableFrom<Type>(service.ImplementationType)));
        Assert.All(hosted, descriptor => Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime));
        if (reportsEnabled)
        {
            var scope = Assert.Single(services.Where(service => service.ServiceType == typeof(IPdfReportJobScope)));
            Assert.Equal(ServiceLifetime.Scoped, scope.Lifetime);
            Assert.Equal("PdfReportJobScope", scope.ImplementationType?.Name);
            AssertDescriptor<IPdfReportJobRepository, PdfReportJobRepository>(services, ServiceLifetime.Scoped);
            AssertDescriptor<IPdfReportJobService, PdfReportJobService>(services, ServiceLifetime.Scoped);
            AssertDescriptor<PdfReportJob, PdfReportJob>(services, ServiceLifetime.Scoped);
        }
        else
        {
            Assert.DoesNotContain(services, service => service.ServiceType == typeof(IPdfReportJobScope));
            Assert.DoesNotContain(services, service => service.ServiceType == typeof(IPdfReportJobRepository));
            Assert.DoesNotContain(services, service => service.ServiceType == typeof(IPdfReportJobService));
            Assert.DoesNotContain(services, service => service.ServiceType == typeof(PdfReportJob));
        }
        using var provider = services.BuildServiceProvider();
        // Options and the clock are purely in-memory; intentionally resolve nothing else here.
        Assert.Equal("synthetic-root-label", provider.GetRequiredService<IOptions<PrivateDocumentStorageOptions>>().Value.RootDirectory);
        Assert.Same(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public void SuppliedClockAndReaderAlias_PreserveExplicitInstanceWithoutConstructingStore()
    {
        var configuration = new ConfigurationBuilder().Build();
        var supplied = new FakeTimeProvider(new DateTimeOffset(2026, 3, 5, 6, 7, 8, TimeSpan.Zero));
        var fake = new Mock<IDocumentService>(MockBehavior.Strict);
        var services = new ServiceCollection().AddSingleton<TimeProvider>(supplied);
        services.AddDocumentsModule(configuration);
        AssertDescriptor<IDocumentService, DocumentService>(services, ServiceLifetime.Scoped);
        // Only the alias is under test; the real service must not be constructed.
        services.RemoveAll<IDocumentService>();
        services.AddScoped<IDocumentService>(_ => fake.Object);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.Same(supplied, Assert.Single(provider.GetServices<TimeProvider>()));
        Assert.Null(provider.GetRequiredService<IOptions<PrivateDocumentStorageOptions>>().Value.RootDirectory);
        Assert.Same(fake.Object, scope.ServiceProvider.GetRequiredService<IDocumentService>());
        Assert.Same(fake.Object, scope.ServiceProvider.GetRequiredService<IAuthorizedDocumentReader>());
        fake.VerifyNoOtherCalls();
    }

    [Fact]
    public void OpaqueScopeAdapters_ForwardExactSuccessfulAndFailedResultsFromExplicitFake()
    {
        var configuration = new ConfigurationBuilder().Build();
        var id = Guid.NewGuid();
        var expected = DocumentFileErrors.StorageFailed();
        var fake = new Mock<IPrivateDocumentFileStore>(MockBehavior.Strict);
        fake.SetupSequence(store => store.ScopeId)
            .Returns(Result<Guid>.Success(id)).Returns(Result<Guid>.Success(id))
            .Returns(Result<Guid>.Failure(expected)).Returns(Result<Guid>.Failure(expected));
        var services = new ServiceCollection().AddDocumentsModule(configuration, reportsEnabled: true);
        AssertDescriptor<IPrivateDocumentFileStore, PrivateDocumentFileStore>(services, ServiceLifetime.Singleton);
        // Verify the exact original descriptor first, then replace it. No concrete store can be resolved.
        services.RemoveAll<IPrivateDocumentFileStore>();
        services.AddSingleton<IPrivateDocumentFileStore>(fake.Object);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var traceScope = scope.ServiceProvider.GetRequiredService<IDocumentTraceScope>();
        var reportScope = scope.ServiceProvider.GetRequiredService<IPdfReportJobScope>();

        Assert.True(traceScope.ScopeId.TryGetValue(out var traceId));
        Assert.Equal(id, traceId);
        Assert.True(reportScope.ScopeId.TryGetValue(out var reportId));
        Assert.Equal(id, reportId);
        Assert.True(traceScope.ScopeId.TryGetError(out var traceError));
        Assert.Equal(expected, traceError);
        Assert.True(reportScope.ScopeId.TryGetError(out var reportError));
        Assert.Equal(expected, reportError);
        fake.VerifyGet(store => store.ScopeId, Times.Exactly(4));
        fake.VerifyNoOtherCalls();
    }

    private static void AssertDescriptor<TService, TImplementation>(IServiceCollection services, ServiceLifetime lifetime)
        where TImplementation : TService
    {
        var descriptor = Assert.Single(services.Where(service => service.ServiceType == typeof(TService)));
        Assert.Equal(lifetime, descriptor.Lifetime);
        Assert.Equal(typeof(TImplementation), descriptor.ImplementationType);
    }
}
