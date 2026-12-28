using System.Text.Json;
using FluentAssertions;
using Modules.DataTable.Contracts;
using Modules.DataTable.Features.DataTable.Validators;
using ResulTus.Contracts;
using ResulTus.Testing;
using ResulTus.Validation;
using Xunit;

namespace Arquitectura.Tests.Modules;

/// <summary>Public request-shape contracts for the fixed DataTable validator mutation shard.</summary>
public sealed class DataTableValidatorBoundaryTests
{
    private static JsonElement Json(string text) => JsonSerializer.Deserialize<JsonElement>(text);

    private static string[] Failures<T>(IContractValidator<T> validator, T request)
    {
        var result = validator.Validate(request);
        Assert.True(result.TryGetError(out ValidationErrors? errors));
        Assert.NotNull(errors);
        return errors.Issues.Select(issue => $"{issue.Field}|{issue.Code}|{issue.Message}").ToArray();
    }

    private static DataTableExportRequestDto ExportQuery(JsonElement filters, List<DataTableSortDto>? sorting = null) => new()
    {
        TableKey = "WeatherForecasts", Page = 1, PageSize = 20, Sorting = sorting ?? [], Filters = filters
    };

    [Fact]
    public void NullGridAndExportRequests_ReturnOnlyTheRequiredRequestIssue()
    {
        Failures(new GetDataTableGridDataQueryValidator(), new GetDataTableGridDataQuery("WeatherForecasts", null!))
            .Should().Equal("Request|Contract.NotNull|Request is required");
        Failures(new CreateDataTableExportCommandValidator(), new CreateDataTableExportCommand(7, null!))
            .Should().Equal("Request|Contract.NotNull|Request is required");
    }

    [Fact]
    public void Export_RejectsUnsupportedFormatAndObjectFiltersInQueryShape()
    {
        var validator = new CreateDataTableExportCommandValidator();
        Failures(validator, new CreateDataTableExportCommand(7, new DataTableExportRequestDto { Format = "pdf" }))
            .Should().Contain("Request.Format|Contract.Must|Export format must be csv or xlsx");
        Failures(validator, new CreateDataTableExportCommand(7, ExportQuery(Json("{\"Summary\":\"Warm\"}"))))
            .Should().Contain("Request.Filters|Contract.Must|Filters must be an array");
    }

    [Fact]
    public void ExportQuery_AcceptsInclusiveCountsAndFilterKeyWidths()
    {
        var sorting = Enumerable.Range(0, DataTableLimits.MaxSorting).Select(index => new DataTableSortDto { Id = "Column" + index }).ToList();
        var filters = JsonSerializer.SerializeToElement(Enumerable.Range(0, DataTableLimits.MaxFilters)
            .Select(_ => new { id = new string('i', 100), @operator = new string('o', 50) }).ToArray());
        new CreateDataTableExportCommandValidator().TestValidate(new CreateDataTableExportCommand(7, ExportQuery(filters, sorting)))
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public void ExportQuery_RejectsMixedNullSortAndFilterEntriesOrMalformedFilterArray()
    {
        var validator = new CreateDataTableExportCommandValidator();
        Failures(validator, new CreateDataTableExportCommand(7, ExportQuery(Json("[]"), [new() { Id = "Date" }, null!])))
            .Should().Contain("Request.Sorting|Contract.Must|Sorting entries must not be null");
        foreach (var filters in new[] { Json("[{\"id\":\"Date\",\"operator\":\"equals\"},null]"), Json("[1]") })
        {
            var issues = Failures(validator, new CreateDataTableExportCommand(7, ExportQuery(filters)));
            issues.Should().Contain("Request.Filters|Contract.Must|Filter entries must not be null");
            issues.Should().Contain("Request.Filters|Contract.Must|Filter entries must have a valid id and operator");
        }
    }

    [Fact]
    public void ExportQuery_RejectsNullEmptyWhitespaceAndOverlongKeysIndependently()
    {
        var validator = new CreateDataTableExportCommandValidator();
        (string? Id, string? Operator)[] invalid =
        [
            (null, "equals"), ("", "equals"), ("  ", "equals"), (new string('i', 101), "equals"),
            ("Date", null), ("Date", ""), ("Date", "  "), ("Date", new string('o', 51))
        ];
        foreach (var pair in invalid)
        {
            var filters = JsonSerializer.SerializeToElement(new[] { new { id = pair.Id, @operator = pair.Operator } });
            Failures(validator, new CreateDataTableExportCommand(7, ExportQuery(filters)))
                .Should().Contain("Request.Filters|Contract.Must|Filter entries must have a valid id and operator");
        }
    }

    [Fact]
    public void LegacyExport_AllowsAbsentNullAndUndefinedFiltersButRejectsScalar()
    {
        var validator = new CreateDataTableExportCommandValidator();
        foreach (JsonElement? filters in new JsonElement?[] { null, Json("null"), default(JsonElement) })
            validator.TestValidate(new CreateDataTableExportCommand(7, new DataTableExportRequestDto { Filters = filters }))
                .IsValid.Should().BeTrue();
        Failures(validator, new CreateDataTableExportCommand(7, new DataTableExportRequestDto { Filters = Json("42") }))
            .Should().Contain("Request.Filters|Contract.Must|Filters must be an object or array");
    }

    [Fact]
    public void SavePreferences_RejectsMixedNullColumnAndSortEntries()
    {
        var request = new SaveDataTablePreferencesCommand("WeatherForecasts", 7, new()
        {
            Preferences = new() { Columns = [new() { Key = "Date" }, null!], Sorting = [new() { Id = "Date" }, null!] }
        });
        var issues = Failures(new SaveDataTablePreferencesCommandValidator(), request);
        issues.Should().Contain("Request.Preferences.Columns|Contract.Must|Column entries must not be null");
        issues.Should().Contain("Request.Preferences.Sorting|Contract.Must|Sorting entries must not be null");
    }

    [Fact]
    public void ViewShape_AcceptsOptionalGroupingAndInclusiveGroupCount()
    {
        var validator = new DataTableViewRequestShapeValidator();
        validator.TestValidate(new SaveDataTableViewRequestDto { Name = "Default", Configuration = new() })
            .IsValid.Should().BeTrue();
        validator.TestValidate(new SaveDataTableViewRequestDto { Name = "Grouped", Configuration = new()
        {
            GroupBy = Enumerable.Range(0, DataTableLimits.MaxGroupBy).Select(index => "Column" + index).ToList()
        } }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void ViewShape_RejectsMixedNullFilterSortAndColumnEntries()
    {
        var request = new SaveDataTableViewRequestDto { Name = "Invalid", Configuration = new()
        {
            Filters = [new() { Id = "Date", Operator = "equals" }, null!],
            Sorting = [new() { Id = "Date" }, null!], Columns = [new() { Key = "Date" }, null!]
        } };
        var issues = Failures(new DataTableViewRequestShapeValidator(), request);
        issues.Should().Contain("Configuration.Filters|Contract.Must|Filter entries must not be null");
        issues.Should().Contain("Configuration.Sorting|Contract.Must|Sorting entries must not be null");
        issues.Should().Contain("Configuration.Columns|Contract.Must|Column entries must not be null");
    }

    [Fact]
    public void CreateAndUpdateViewCommands_ApplyChildShapeValidationToValidIdentities()
    {
        var invalid = new SaveDataTableViewRequestDto { Name = "", Configuration = new() };
        var create = new CreateDataTableViewCommandValidator();
        var update = new UpdateDataTableViewCommandValidator();
        Failures(create, new CreateDataTableViewCommand("WeatherForecasts", 7, invalid))
            .Should().Contain("Request.Name|Contract.NotEmpty|Name is required");
        Failures(update, new UpdateDataTableViewCommand("WeatherForecasts", 7, 1, invalid))
            .Should().Contain("Request.Name|Contract.NotEmpty|Name is required");
        var valid = new SaveDataTableViewRequestDto { Name = "Valid", Configuration = new() };
        create.TestValidate(new CreateDataTableViewCommand("WeatherForecasts", 7, valid)).IsValid.Should().BeTrue();
        update.TestValidate(new UpdateDataTableViewCommand("WeatherForecasts", 7, 1, valid)).IsValid.Should().BeTrue();
    }
}
