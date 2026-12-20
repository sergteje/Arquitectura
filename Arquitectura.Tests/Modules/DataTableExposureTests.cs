using FluentAssertions;
using Moq;
using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class DataTableExposureTests
{
    private static readonly IGridDataProviderRegistry Registry = TestGridRegistries.WithWeatherForecasts();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("WeatherForecasts")]
    [InlineData("weatherforecasts")]
    [InlineData("WEATHERFORECASTS")]
    public void Registry_ResolvesRegisteredTableKeyCaseInsensitively(string tableKey)
    {
        Registry.IsRegistered(tableKey).Should().BeTrue();
        Registry.Resolve(tableKey).Should().NotBeNull();
    }

    [Theory]
    [InlineData("Users")]
    [InlineData("users")]
    [InlineData("Employees")]
    [InlineData("")]
    [InlineData(" ")]
    public void Registry_DeniesUnregisteredTableKeys(string tableKey)
    {
        Registry.IsRegistered(tableKey).Should().BeFalse();
        Registry.Resolve(tableKey).Should().BeNull();
    }

    [Fact]
    public void Registry_DeniesNull()
    {
        Registry.IsRegistered(null).Should().BeFalse();
        Registry.Resolve(null).Should().BeNull();
    }

    [Fact]
    public async Task ConfigQuery_ForUnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var handler = new GetDataTableConfigQueryHandler(repository.Object, Registry);

        var result = await handler.Handle(new GetDataTableConfigQuery("Users", 7), Token);

        AssertTableNotFound(result);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SaveConfigCommand_ForUnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var handler = new SaveDataTableConfigCommandHandler(repository.Object, Registry);

        var result = await handler.Handle(
            new SaveDataTableConfigCommand("Users", 7, new SaveDataTableConfigRequestDto { PageSize = 20 }),
            Token);

        AssertTableNotFound(result);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ResetConfigCommand_ForUnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var handler = new ResetDataTableConfigCommandHandler(repository.Object, Registry);

        var result = await handler.Handle(new ResetDataTableConfigCommand("Users", 7), Token);

        AssertTableNotFound(result);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DataQuery_ForUnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var handler = new GetDataTableDataQueryHandler(repository.Object, Registry);

        var result = await handler.Handle(
            new GetDataTableDataQuery("Users", new DataTableRequestDto { Page = 1, PageSize = 20 }),
            Token);

        AssertTableNotFound(result);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GridDataQuery_ForUnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var handler = new GetDataTableGridDataQueryHandler(repository.Object, Registry);

        var result = await handler.Handle(
            new GetDataTableGridDataQuery("Users", new DataTableQueryRequestDto { Page = 1, PageSize = 20 }),
            Token);

        AssertTableNotFound(result);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExportCommand_ForUnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var handler = new CreateDataTableExportCommandHandler(
            repository.Object,
            Registry,
            new Mock<IExportJobQueue>().Object);

        var result = await handler.Handle(
            new CreateDataTableExportCommand(7, new DataTableExportRequestDto { TableKey = "Users" }),
            Token);

        AssertTableNotFound(result);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ConfigQuery_ForExposedTable_DelegatesToRepository()
    {
        var config = new DataTableConfigResponseDto { PageSize = 20 };
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetTableConfigAsync("WeatherForecasts", 7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableConfigResponseDto>.Success(config));
        var handler = new GetDataTableConfigQueryHandler(repository.Object, Registry);

        var result = await handler.Handle(new GetDataTableConfigQuery("WeatherForecasts", 7), Token);

        result.ShouldSucceed().PageSize.Should().Be(20);
        repository.Verify(x => x.GetTableConfigAsync("WeatherForecasts", 7, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveConfigCommand_ForExposedTable_DelegatesToRepository()
    {
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.SaveUserConfigAsync(
                "WeatherForecasts",
                7,
                It.IsAny<SaveDataTableConfigRequestDto>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        var handler = new SaveDataTableConfigCommandHandler(repository.Object, Registry);

        var result = await handler.Handle(
            new SaveDataTableConfigCommand("WeatherForecasts", 7, new SaveDataTableConfigRequestDto { PageSize = 20 }),
            Token);

        result.ShouldSucceed();
        repository.Verify(
            x => x.SaveUserConfigAsync(
                "WeatherForecasts",
                7,
                It.IsAny<SaveDataTableConfigRequestDto>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ResetConfigCommand_ForExposedTable_DelegatesToRepository()
    {
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.ResetUserConfigAsync("WeatherForecasts", 7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        var handler = new ResetDataTableConfigCommandHandler(repository.Object, Registry);

        var result = await handler.Handle(new ResetDataTableConfigCommand("WeatherForecasts", 7), Token);

        result.ShouldSucceed();
        repository.Verify(x => x.ResetUserConfigAsync("WeatherForecasts", 7, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task LegacyDataQuery_ForExposedTable_ExecutesThroughProviderPath()
    {
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(TestGridRegistries.MinimalWeatherDefinition()));
        var handler = new GetDataTableDataQueryHandler(repository.Object, Registry);

        var result = await handler.Handle(
            new GetDataTableDataQuery("WeatherForecasts", new DataTableRequestDto { Page = 1, PageSize = 20 }),
            Token);

        var response = result.ShouldSucceed();
        response.Total.Should().Be(0);
        response.Page.Should().Be(1);
        repository.Verify(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task ExportCommand_ForExposedTable_DelegatesToRepository()
    {
        var response = new DataTableExportResponseDto { RequestId = Guid.NewGuid(), Message = "Export started" };
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(TestGridRegistries.MinimalWeatherDefinition(export: true)));
        repository.Setup(x => x.CreateExportRequestAsync(
                7,
                "WeatherForecasts",
                It.IsAny<ExportRequestPayload>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableExportResponseDto>.Success(response));
        var queue = new Mock<IExportJobQueue>();
        var handler = new CreateDataTableExportCommandHandler(repository.Object, Registry, queue.Object);

        var result = await handler.Handle(
            new CreateDataTableExportCommand(7, new DataTableExportRequestDto { TableKey = "WeatherForecasts" }),
            Token);

        result.ShouldSucceed().Message.Should().Be("Export started");
        repository.Verify(
            x => x.CreateExportRequestAsync(
                7,
                "WeatherForecasts",
                It.IsAny<ExportRequestPayload>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
        queue.Verify(x => x.Enqueue(response.RequestId, 7), Times.Once);
    }

    private static void AssertTableNotFound<TSuccess>(Result<TSuccess, RequestError> result)
    {
        var error = result.ShouldFail();
        error.Error.Code.Should().Be("TABLE_NOT_FOUND");
        error.Error.Type.Should().Be(ErrorType.NotFound);
    }
}
