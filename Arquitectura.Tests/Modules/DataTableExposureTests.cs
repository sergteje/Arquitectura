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
