using FluentAssertions;
using Moq;
using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Persistence;
using Modules.DataTable.Policies;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class DataTableExposureTests
{
    private static readonly TableExposurePolicy Policy = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("WeatherForecasts")]
    [InlineData("weatherforecasts")]
    public void Policy_ExposesRegisteredTableKey(string tableKey)
    {
        Policy.IsExposed(tableKey).Should().BeTrue();
    }

    [Theory]
    [InlineData("Users")]
    [InlineData("users")]
    [InlineData("Employees")]
    [InlineData("")]
    [InlineData(" ")]
    public void Policy_DeniesUnregisteredTableKeys(string tableKey)
    {
        Policy.IsExposed(tableKey).Should().BeFalse();
    }

    [Fact]
    public async Task ConfigQuery_ForUnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var handler = new GetDataTableConfigQueryHandler(repository.Object, Policy);

        var result = await handler.Handle(new GetDataTableConfigQuery("Users", 7), Token);

        AssertTableNotFound(result);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SaveConfigCommand_ForUnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var handler = new SaveDataTableConfigCommandHandler(repository.Object, Policy);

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
        var handler = new ResetDataTableConfigCommandHandler(repository.Object, Policy);

        var result = await handler.Handle(new ResetDataTableConfigCommand("Users", 7), Token);

        AssertTableNotFound(result);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DataQuery_ForUnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var handler = new GetDataTableDataQueryHandler(repository.Object, Policy);

        var result = await handler.Handle(
            new GetDataTableDataQuery("Users", new DataTableRequestDto { Page = 1, PageSize = 20 }),
            Token);

        AssertTableNotFound(result);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExportCommand_ForUnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var handler = new CreateDataTableExportCommandHandler(repository.Object, Policy);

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
        var handler = new GetDataTableConfigQueryHandler(repository.Object, Policy);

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
        var handler = new SaveDataTableConfigCommandHandler(repository.Object, Policy);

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
        var handler = new ResetDataTableConfigCommandHandler(repository.Object, Policy);

        var result = await handler.Handle(new ResetDataTableConfigCommand("WeatherForecasts", 7), Token);

        result.ShouldSucceed();
        repository.Verify(x => x.ResetUserConfigAsync("WeatherForecasts", 7, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DataQuery_ForExposedTable_DelegatesToRepository()
    {
        var payload = new DataResponseDto<Dictionary<string, object>>
        {
            Data = [],
            Total = 0,
            Page = 1,
            PageSize = 20
        };
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetTableDataAsync(
                "WeatherForecasts",
                It.IsAny<DataTableRequestDto>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataResponseDto<Dictionary<string, object>>>.Success(payload));
        var handler = new GetDataTableDataQueryHandler(repository.Object, Policy);

        var result = await handler.Handle(
            new GetDataTableDataQuery("WeatherForecasts", new DataTableRequestDto { Page = 1, PageSize = 20 }),
            Token);

        result.ShouldSucceed().Total.Should().Be(0);
        repository.Verify(
            x => x.GetTableDataAsync(
                "WeatherForecasts",
                It.IsAny<DataTableRequestDto>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ExportCommand_ForExposedTable_DelegatesToRepository()
    {
        var response = new DataTableExportResponseDto { Message = "Export started" };
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.CreateExportRequestAsync(
                7,
                It.IsAny<DataTableExportRequestDto>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableExportResponseDto>.Success(response));
        var handler = new CreateDataTableExportCommandHandler(repository.Object, Policy);

        var result = await handler.Handle(
            new CreateDataTableExportCommand(7, new DataTableExportRequestDto { TableKey = "WeatherForecasts" }),
            Token);

        result.ShouldSucceed().Message.Should().Be("Export started");
        repository.Verify(
            x => x.CreateExportRequestAsync(
                7,
                It.IsAny<DataTableExportRequestDto>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private static void AssertTableNotFound<TSuccess>(Result<TSuccess, RequestError> result)
    {
        var error = result.ShouldFail();
        error.Error.Code.Should().Be("TABLE_NOT_FOUND");
        error.Error.Type.Should().Be(ErrorType.NotFound);
    }
}
