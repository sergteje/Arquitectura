using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Modules.DataTable.Contracts;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Persistence;
using Modules.DataTable.Jobs;
using Modules.DataTable.Providers;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class GridAccessPolicyTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void SharedProjection_ExposesOnlyReviewedColumnsRegardlessOfCase()
    {
        string[] columns = ["Id", "Date", "TemperatureC", "Summary", "CreatedAt", "UpdatedAt", "CreatedBy", "UpdatedBy"];
        foreach (var column in columns)
        {
            GridAccessPolicy.IsSharedColumn("weatherforecasts", column).Should().BeTrue();
            GridAccessPolicy.IsSharedColumn("WeatherForecasts", column.ToUpperInvariant()).Should().BeTrue();
            GridAccessPolicy.IsSharedColumn("ProtectedDataset", column).Should().BeFalse();
        }

        GridAccessPolicy.IsSharedColumn("WeatherForecasts", "").Should().BeFalse();
        GridAccessPolicy.IsSharedTable(null).Should().BeFalse();
    }

    [Fact]
    public void GroupMetadata_RecognizesOnlyExactNonDataKeys()
    {
        GridAccessPolicy.IsGroupMetadata("__count").Should().BeTrue();
        GridAccessPolicy.IsGroupMetadata("__level").Should().BeTrue();
        GridAccessPolicy.IsGroupMetadata("").Should().BeFalse();
        GridAccessPolicy.IsGroupMetadata("__COUNT").Should().BeFalse();
        GridAccessPolicy.IsGroupMetadata("Count").Should().BeFalse();
        GridAccessPolicy.IsGroupMetadata("Id").Should().BeFalse();
    }

    [Fact]
    public void RegistrationAlone_DoesNotGrantAccess()
    {
        var registry = new GridDataProviderRegistry([
            new StubGridDataProvider(),
            new StubGridDataProvider("ProtectedDataset")
        ]);
        registry.IsRegistered("WeatherForecasts").Should().BeTrue();
        registry.IsRegistered("ProtectedDataset").Should().BeFalse();
        registry.Resolve("ProtectedDataset").Should().BeNull();
        GridAccessPolicy.IsSharedColumn("WeatherForecasts", "Summary").Should().BeTrue();
        GridAccessPolicy.IsSharedColumn("WeatherForecasts", "UnapprovedColumn").Should().BeFalse();
        GridAccessPolicy.IsSharedColumn("WeatherForecasts", "Version").Should().BeFalse();
        GridAccessPolicy.IsSharedColumn("WeatherForecasts", "__version").Should().BeFalse();
        GridAccessPolicy.IsSharedColumn("ProtectedDataset", "Id").Should().BeFalse();
    }

    [Fact]
    public async Task Discovery_HidesUnapprovedMetadataEvenWhenAProviderIsRegistered()
    {
        var registry = new GridDataProviderRegistry([
            new StubGridDataProvider(), new StubGridDataProvider("ProtectedDataset")
        ]);
        var repo = new Mock<IDataTableRepository>();
        repo.Setup(x => x.GetDefinitionsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<DataTableDefinitionSummaryDto>>.Success([
                new("WeatherForecasts", "Weather", null, 1),
                new("ProtectedDataset", "Protected", null, 1)
            ]));
        var result = await new GetDataTableDefinitionsQueryHandler(repo.Object, registry)
            .Handle(new GetDataTableDefinitionsQuery(), Token);
        result.ShouldSucceed().Select(x => x.TableKey).Should().Equal("WeatherForecasts");
    }

    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    public async Task UnapprovedDataset_IsDeniedForDefinitionsDataViewsAndExport(int userId)
    {
        const string key = "ProtectedDataset";
        var registry = new GridDataProviderRegistry([new StubGridDataProvider(key)]);
        var repo = new Mock<IDataTableRepository>();
        var status = await new GetDataTableDefinitionQueryHandler(repo.Object, registry)
            .Handle(new GetDataTableDefinitionQuery(key), Token);
        status.ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        var data = await new GetDataTableGridDataQueryHandler(repo.Object, registry)
            .Handle(new GetDataTableGridDataQuery(key, new DataTableQueryRequestDto()), Token);
        data.ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        var view = await new GetDataTableViewQueryHandler(repo.Object, registry)
            .Handle(new GetDataTableViewQuery(key, userId, 10), Token);
        view.ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        var export = await new CreateDataTableExportCommandHandler(repo.Object, registry, Mock.Of<IExportJobQueue>())
            .Handle(new CreateDataTableExportCommand(userId, new DataTableExportRequestDto { TableKey = key }), Token);
        export.ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        repo.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task LegacyUnapprovedExport_IsNotDownloadableEvenByOwner()
    {
        var id = Guid.NewGuid();
        var repo = new Mock<IDataTableRepository>();
        var storage = new Mock<IExportFileStorage>();
        repo.Setup(x => x.GetExportRequestAsync(7, id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(new ExportRequestRecord(
                id, "ProtectedDataset", "Completed", "[]", null, "[]", 1, 20, false,
                null, null, "protected.csv", "/tmp/protected.csv", null, null, null)));
        var clock = new FakeTimeProvider(new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero));
        var status = await new GetDataTableExportStatusQueryHandler(repo.Object, clock)
            .Handle(new GetDataTableExportStatusQuery(id, 7), Token);
        status.ShouldFail().Error.Code.Should().Be("EXPORT_NOT_FOUND");
        var file = await new GetDataTableExportDownloadQueryHandler(repo.Object, storage.Object, clock)
            .Handle(new GetDataTableExportDownloadQuery(id, 7), Token);
        file.ShouldFail().Error.Code.Should().Be("EXPORT_NOT_FOUND");
        storage.VerifyNoOtherCalls();
    }
}
