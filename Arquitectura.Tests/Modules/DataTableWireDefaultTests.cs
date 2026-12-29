using System.Text.Json;
using Modules.DataTable.Contracts;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class DataTableWireDefaultTests
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    private static T Read<T>(string json) where T : class =>
        Assert.IsType<T>(JsonSerializer.Deserialize<T>(json, WireOptions));

    [Fact]
    public void QueryOmissionsHaveStableDefaultsAndExplicitValuesSurvive()
    {
        var omitted = Read<DataTableQueryRequestDto>("{}");
        var another = Read<DataTableQueryRequestDto>("{}");
        Assert.Equal(1, omitted.Page);
        Assert.Equal(20, omitted.PageSize);
        Assert.Null(omitted.Search);
        Assert.Null(omitted.GroupBy);
        Assert.Null(omitted.GroupPath);
        Assert.Null(omitted.FilterGroup);
        Assert.Empty(omitted.Sorting);
        Assert.Empty(omitted.Filters);
        Assert.NotSame(omitted.Sorting, another.Sorting);
        Assert.NotSame(omitted.Filters, another.Filters);

        var nested = Read<DataTableQueryRequestDto>("""
            {"groupPath":[{"value":null}],"sorting":[{}],"filters":[{}],"filterGroup":{}}
            """);
        var groupKey = Assert.Single(Assert.IsType<List<DataTableGroupValueDto>>(nested.GroupPath));
        Assert.Empty(groupKey.Id);
        Assert.Equal(JsonValueKind.Null, groupKey.Value.ValueKind);
        var sort = Assert.Single(nested.Sorting);
        Assert.Empty(sort.Id);
        Assert.False(sort.Desc);
        var filter = Assert.Single(nested.Filters);
        Assert.Empty(filter.Id);
        Assert.Empty(filter.Operator);
        Assert.Null(filter.Value);
        var group = Assert.IsType<DataTableFilterGroupDto>(nested.FilterGroup);
        Assert.Empty(group.Operator);
        Assert.Empty(group.Filters);
        Assert.Empty(group.Groups);
        var secondGroup = Read<DataTableFilterGroupDto>("{}");
        Assert.NotSame(group.Filters, secondGroup.Filters);
        Assert.NotSame(group.Groups, secondGroup.Groups);

        var explicitQuery = Read<DataTableQueryRequestDto>("""
            {"page":3,"pageSize":7,"search":"fixture","sorting":[{"id":"Date","desc":true}],
             "filters":[{"id":"Summary","operator":"contains","value":"demo"}],
             "filterGroup":{"operator":"or"},"groupBy":["Date"],"groupPath":[{"id":"Date","value":null}]}
            """);
        Assert.Equal(3, explicitQuery.Page);
        Assert.Equal(7, explicitQuery.PageSize);
        Assert.Equal("fixture", explicitQuery.Search);
        var explicitSort = Assert.Single(explicitQuery.Sorting);
        Assert.Equal("Date", explicitSort.Id);
        Assert.True(explicitSort.Desc);
        var explicitFilter = Assert.Single(explicitQuery.Filters);
        Assert.Equal("Summary", explicitFilter.Id);
        Assert.Equal("contains", explicitFilter.Operator);
        Assert.Equal("demo", explicitFilter.Value?.GetString());
        Assert.Equal("or", Assert.IsType<DataTableFilterGroupDto>(explicitQuery.FilterGroup).Operator);
        Assert.Equal("Date", Assert.Single(Assert.IsType<List<string>>(explicitQuery.GroupBy)));
        var explicitGroup = Assert.Single(Assert.IsType<List<DataTableGroupValueDto>>(explicitQuery.GroupPath));
        Assert.Equal("Date", explicitGroup.Id);
        Assert.Equal(JsonValueKind.Null, explicitGroup.Value.ValueKind);
    }

    [Fact]
    public void PreferencesOmissionsHaveStableSchemaDensityAndVisibilityDefaults()
    {
        var empty = Read<SaveDataTablePreferencesRequestDto>("{}");
        Assert.Equal(1, empty.SchemaVersion);
        Assert.Equal(0, empty.ExpectedRevision);
        Assert.Null(empty.Preferences);

        var saved = Read<SaveDataTablePreferencesRequestDto>("""{"preferences":{"columns":[{}]}}""");
        var defaults = Assert.IsType<DataTablePreferencesDto>(saved.Preferences);
        Assert.Equal("comfortable", defaults.Density);
        Assert.Equal(20, defaults.PageSize);
        Assert.Empty(defaults.Sorting);
        var column = Assert.Single(defaults.Columns);
        Assert.Empty(column.Key);
        Assert.True(column.Visible);
        Assert.Equal(0, column.Order);
        Assert.Null(column.Width);
        Assert.Null(column.Pinned);
        var another = Read<DataTablePreferencesDto>("{}");
        Assert.Empty(another.Columns);
        Assert.Empty(another.Sorting);
        Assert.NotSame(defaults.Columns, another.Columns);
        Assert.NotSame(defaults.Sorting, another.Sorting);

        var explicitRequest = Read<SaveDataTablePreferencesRequestDto>("""
            {"schemaVersion":1,"expectedRevision":4,"preferences":{"density":"compact","pageSize":7,
            "columns":[{"key":"Id","visible":false,"order":2,"width":120,"pinned":"left"}]}}
            """);
        Assert.Equal(4, explicitRequest.ExpectedRevision);
        var preferences = Assert.IsType<DataTablePreferencesDto>(explicitRequest.Preferences);
        Assert.Equal("compact", preferences.Density);
        Assert.Equal(7, preferences.PageSize);
        var explicitColumn = Assert.Single(preferences.Columns);
        Assert.Equal("Id", explicitColumn.Key);
        Assert.False(explicitColumn.Visible);
        Assert.Equal(2, explicitColumn.Order);
        Assert.Equal(120, explicitColumn.Width);
        Assert.Equal("left", explicitColumn.Pinned);

        var response = Read<DataTablePreferencesResponseDto>("{}");
        Assert.Equal(1, response.SchemaVersion);
        Assert.Equal(0, response.Revision);
        Assert.Null(response.UpdatedAt);
        Assert.Null(response.Preferences);
    }

    [Fact]
    public void ViewOmissionsInheritPreferencesAndExplicitConfigurationSurvives()
    {
        var empty = Read<SaveDataTableViewRequestDto>("{}");
        Assert.Empty(empty.Name);
        Assert.Null(empty.Description);
        Assert.Null(empty.Configuration);
        Assert.False(empty.IsShared);

        var saved = Read<SaveDataTableViewRequestDto>("""{"configuration":{}}""");
        var defaults = Assert.IsType<DataTableViewConfigurationDto>(saved.Configuration);
        Assert.Equal(1, defaults.SchemaVersion);
        Assert.Null(defaults.Filters);
        Assert.Null(defaults.FilterGroup);
        Assert.Null(defaults.Search);
        Assert.Null(defaults.Sorting);
        Assert.Null(defaults.GroupBy);
        Assert.Null(defaults.Columns);
        Assert.Null(defaults.Density);
        Assert.Null(defaults.PageSize);

        var explicitRequest = Read<SaveDataTableViewRequestDto>("""
            {"name":"Fixture","description":"example","isShared":true,"configuration":
            {"schemaVersion":1,"search":"demo","groupBy":["Date"],"pageSize":10,"density":"compact"}}
            """);
        Assert.Equal("Fixture", explicitRequest.Name);
        Assert.Equal("example", explicitRequest.Description);
        Assert.True(explicitRequest.IsShared);
        var configuration = Assert.IsType<DataTableViewConfigurationDto>(explicitRequest.Configuration);
        Assert.Equal("demo", configuration.Search);
        Assert.Equal("Date", Assert.Single(Assert.IsType<List<string>>(configuration.GroupBy)));
        Assert.Equal(10, configuration.PageSize);
        Assert.Equal("compact", configuration.Density);
    }
}
