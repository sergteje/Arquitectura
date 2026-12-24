using BuildingBlocks.Abstractions.Pagination;
using Modules.DataTable.Contracts;
using Modules.DataTable.Providers;
using ResulTus;

namespace Arquitectura.Tests.Modules;

internal sealed class StubGridDataProvider(string tableKey = "WeatherForecasts") : IGridDataProvider
{
    public string TableKey { get; } = tableKey;

    public Task<Result<PaginatedResponse<Dictionary<string, object>>>> ExecuteAsync(
        DataTableQueryRequestDto request,
        DataTableDefinitionDto definition,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result<PaginatedResponse<Dictionary<string, object>>>.Success(
            PaginatedResponse<Dictionary<string, object>>.Create([], request.Page, request.PageSize, 0)));
}

internal static class TestGridRegistries
{
    public static IGridDataProviderRegistry WithWeatherForecasts() =>
        new GridDataProviderRegistry([new StubGridDataProvider()]);

    public static DataTableDefinitionDto MinimalWeatherDefinition(bool globalSearch = true, bool export = false) =>
        new(
            TableKey: "WeatherForecasts",
            Title: "PronÃ³sticos del tiempo",
            Description: null,
            DefinitionVersion: 1,
            DefaultPageSize: 20,
            MaxPageSize: 100,
            DefaultDensity: "comfortable",
            Capabilities: new DataTableCapabilitiesDto(globalSearch, true, true, true, true, true, export),
            Columns:
            [
                new DataTableColumnDefinitionDto(
                    Key: "Id",
                    Title: "ID",
                    Description: null,
                    DataType: "integer",
                    Renderer: "number",
                    Format: null,
                    DefaultVisible: false,
                    Order: 1,
                    Width: 80,
                    MinWidth: 60,
                    MaxWidth: 120,
                    Alignment: "right",
                    Sortable: true,
                    Filterable: false,
                    Searchable: false,
                    Resizable: true,
                    Reorderable: true,
                    Pinnable: true,
                    AlwaysVisible: true,
                    FilterType: null,
                    AllowedOperators: ["equals"],
                    DefaultValue: null,
                    Metadata: null)
            ]);
}

