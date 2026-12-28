using System.Text.Json;
using FluentAssertions;
using Modules.DataTable.Contracts;
using Modules.DataTable.Providers;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class GridAggregatePlanTests
{
    private static DataTableColumnDefinitionDto Column(
        string key,
        string dataType,
        string? metadataJson) =>
        new(
            Key: key,
            Title: key,
            Description: null,
            DataType: dataType,
            Renderer: null,
            Format: null,
            DefaultVisible: true,
            Order: 1,
            Width: null,
            MinWidth: null,
            MaxWidth: null,
            Alignment: null,
            Sortable: true,
            Filterable: true,
            Searchable: true,
            Resizable: true,
            Reorderable: true,
            Pinnable: true,
            AlwaysVisible: false,
            FilterType: null,
            AllowedOperators: [],
            DefaultValue: null,
            Metadata: metadataJson is null
                ? null
                : JsonDocument.Parse(metadataJson).RootElement.Clone());

    private static DataTableDefinitionDto Definition(params DataTableColumnDefinitionDto[] columns) =>
        new(
            TableKey: "WeatherForecasts",
            Title: "Weather",
            Description: null,
            DefinitionVersion: 1,
            DefaultPageSize: 20,
            MaxPageSize: 100,
            DefaultDensity: "comfortable",
            Capabilities: new DataTableCapabilitiesDto(true, true, true, true, true, true, false),
            Columns: [.. columns]);

    [Fact]
    public void Build_MapsConfiguredNumericAggregates()
    {
        var plan = GridAggregatePlan.Build(Definition(
            Column("TemperatureC", "number", "{\"aggregate\":\"avg\"}"),
            Column("Id", "integer", "{\"aggregate\":\"sum\"}")));

        plan.Should().Be(
            "[{\"column\":\"TemperatureC\",\"function\":\"avg\"},{\"column\":\"Id\",\"function\":\"sum\"}]");
    }

    [Fact]
    public void Build_IgnoresUnsupportedAndNonNumericEntries()
    {
        var plan = GridAggregatePlan.Build(Definition(
            Column("Summary", "string", "{\"aggregate\":\"avg\"}"),
            Column("TemperatureC", "number", "{\"aggregate\":\"median\"}"),
            Column("Id", "integer", null),
            Column("Date", "date", "{\"options\":[]}")));

        plan.Should().Be("[]");
    }

    [Fact]
    public void Build_IsCaseInsensitiveForFunctionAndMetadataKey()
    {
        var plan = GridAggregatePlan.Build(Definition(
            Column("TemperatureC", "decimal", "{\"Aggregate\":\"MAX\"}")));

        plan.Should().Be("[{\"column\":\"TemperatureC\",\"function\":\"max\"}]");
    }

    [Fact]
    public void Build_ThrowsForNullDefinition()
    {
        var act = () => GridAggregatePlan.Build(null!);

        act.Should().Throw<ArgumentNullException>();
    }
    [Fact]
    public void Build_SupportsNumericAliasesAndIgnoresMalformedMetadata()
    {
        var plan = GridAggregatePlan.Build(Definition(
            Column("MinPrice", "CURRENCY", "{\"aggregate\":\" MIN \"}"),
            Column("Share", "percentage", "{\"other\":\"max\",\"aggregate\":\"sum\"}"),
            Column("Quantity", "INTEGER", "{\"aggregate\":\"MAX\"}"),
            Column("Score", "NUMBER", "{\"aggregate\":\"sum\"}"),
            Column("NonObject", "number", "[]"),
            Column("WrongType", "number", "{\"aggregate\":42}"),
            Column("WrongKey", "number", "{\"other\":\"avg\"}"),
            Column("NullValue", "number", "{\"aggregate\":null}")));

        plan.Should().Be("[{\"column\":\"MinPrice\",\"function\":\"min\"},{\"column\":\"Share\",\"function\":\"sum\"},{\"column\":\"Quantity\",\"function\":\"max\"},{\"column\":\"Score\",\"function\":\"sum\"}]");
    }
}
