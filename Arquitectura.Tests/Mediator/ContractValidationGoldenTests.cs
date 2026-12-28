using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Modules.Auth.Contracts;
using Modules.Auth.Features.Auth.Validators;
using Modules.DataTable.Contracts;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.Weather.Contracts;
using Modules.Weather.Features.Weather.Validators;
using ResulTus.Contracts;
using ResulTus.Validation;
using Xunit;

namespace Arquitectura.Tests.Mediator;

public sealed class ContractValidationGoldenTests
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static string Capture<T>(string name, IContractValidator<T> validator, T instance)
    {
        var result = validator.Validate(instance);
        var issues = result.TryGetError(out ValidationErrors? errors) && errors is not null
            ? errors.Issues.Select(issue => new { field = issue.Field, message = issue.Message, code = issue.Code })
            : [];
        return $"{name}={JsonSerializer.Serialize(issues)}";
    }

    private static readonly string[] Expected =
    [
        """Weather.CreateWeatherForecastCommand=[{"field":"Request.Date","message":"Date cannot be in the past","code":"Contract.Must"},{"field":"Request.TemperatureC","message":"Temperature must be between -100 and 100 C","code":"Contract.InclusiveBetween"},{"field":"Request.Summary","message":"Summary is required","code":"Contract.NotEmpty"}]""",
        """Weather.UpdateWeatherForecastCommand=[{"field":"Id","message":"Id must be greater than 0","code":"Contract.GreaterThan"},{"field":"Request.Date","message":"Date is required","code":"Contract.NotEmpty"},{"field":"Request.TemperatureC","message":"Temperature must be between -100 and 100 C","code":"Contract.InclusiveBetween"},{"field":"Request.Summary","message":"Summary is required","code":"Contract.NotEmpty"}]""",
        """Weather.GetWeatherForecastQuery=[{"field":"Pagination.Page","message":"Page must be greater than 0","code":"Contract.GreaterThan"},{"field":"Pagination.PageSize","message":"PageSize must be between 1 and 100","code":"Contract.InclusiveBetween"}]""",
        """Auth.LoginCommand=[{"field":"Request.Email","message":"Email must be a valid address","code":"Contract.EmailAddress"},{"field":"Request.Password","message":"Password is required","code":"Contract.NotEmpty"}]""",
        """Auth.RegisterCommand=[{"field":"Request.Email","message":"Email must be a valid address","code":"Contract.EmailAddress"},{"field":"Request.Password","message":"Password must be at least 8 characters","code":"Contract.MinimumLength"},{"field":"Request.FirstName","message":"First name is required","code":"Contract.NotEmpty"}]""",
        """Auth.RefreshTokenCommand=[{"field":"Request.RefreshToken","message":"Refresh token is required","code":"Contract.NotEmpty"}]""",
        """DataTable.GetDataTableGridDataQuery=[{"field":"TableKey","message":"TableKey is required","code":"Contract.NotEmpty"},{"field":"Request.Page","message":"Page must be greater than 0","code":"Contract.GreaterThan"},{"field":"Request.PageSize","message":"PageSize must be greater than 0","code":"Contract.GreaterThan"},{"field":"Request.Search","message":"Search must be at most 200 characters","code":"Contract.MaximumLength"},{"field":"Request.GroupBy","message":"At most 3 group columns are allowed","code":"Contract.Must"},{"field":"Request.GroupBy[0]","message":"GroupBy column is required","code":"Contract.NotEmpty"},{"field":"Request.GroupBy[1]","message":"GroupBy column must be at most 100 characters","code":"Contract.MaximumLength"},{"field":"Request.Sorting[0].Id","message":"Sorting id is required","code":"Contract.NotEmpty"},{"field":"Request.Filters[0].Id","message":"Filter id is required","code":"Contract.NotEmpty"},{"field":"Request.Filters[0].Operator","message":"Filter operator is required","code":"Contract.NotEmpty"}]""",
        """DataTable.CreateDataTableExportCommand=[{"field":"Request.Search","message":"Search must be at most 200 characters","code":"Contract.MaximumLength"},{"field":"Request.Page","message":"Page must be greater than 0","code":"Contract.GreaterThan"},{"field":"Request.PageSize","message":"PageSize must be greater than 0","code":"Contract.GreaterThan"},{"field":"Request.Sorting","message":"At most 5 sort entries are allowed","code":"Contract.Must"},{"field":"Request.Sorting[0].Id","message":"Sorting id is required","code":"Contract.NotEmpty"}]""",
        """DataTable.GetDataTableDefinitionQuery=[{"field":"TableKey","message":"TableKey is required","code":"Contract.NotEmpty"}]""",
        """DataTable.GetDataTablePreferencesQuery=[{"field":"TableKey","message":"TableKey is required","code":"Contract.NotEmpty"}]""",
        """DataTable.DeleteDataTablePreferencesCommand=[{"field":"TableKey","message":"TableKey is required","code":"Contract.NotEmpty"}]""",
        """DataTable.SaveDataTablePreferencesCommand=[{"field":"TableKey","message":"TableKey is required","code":"Contract.NotEmpty"},{"field":"Request.SchemaVersion","message":"SchemaVersion must be 1","code":"Contract.Equal"},{"field":"Request.ExpectedRevision","message":"ExpectedRevision must be zero or greater","code":"Contract.GreaterThanOrEqualTo"},{"field":"Request.Preferences.Density","message":"Density is required","code":"Contract.NotEmpty"},{"field":"Request.Preferences.PageSize","message":"PageSize must be greater than 0","code":"Contract.GreaterThan"},{"field":"Request.Preferences.Columns[0].Key","message":"Column key is required","code":"Contract.NotEmpty"},{"field":"Request.Preferences.Columns[0].Order","message":"Column order must be zero or greater","code":"Contract.GreaterThanOrEqualTo"},{"field":"Request.Preferences.Columns[0].Width","message":"Column width must be greater than 0","code":"Contract.GreaterThan"},{"field":"Request.Preferences.Sorting[0].Id","message":"Sorting id is required","code":"Contract.NotEmpty"}]""",
        """DataTable.DataTableViewRequestShapeValidator=[{"field":"Name","message":"Name is required","code":"Contract.NotEmpty"},{"field":"Description","message":"Description must be at most 500 characters","code":"Contract.MaximumLength"},{"field":"Configuration.SchemaVersion","message":"SchemaVersion must be 1","code":"Contract.Equal"},{"field":"Configuration.PageSize","message":"PageSize must be greater than 0","code":"Contract.GreaterThan"},{"field":"Configuration.Search","message":"Search must be at most 200 characters","code":"Contract.MaximumLength"},{"field":"Configuration.GroupBy","message":"At most 3 group columns are allowed","code":"Contract.Must"},{"field":"Configuration.GroupBy[0]","message":"GroupBy column is required","code":"Contract.NotEmpty"},{"field":"Configuration.GroupBy[1]","message":"GroupBy column must be at most 100 characters","code":"Contract.MaximumLength"},{"field":"Configuration.Filters[0].Id","message":"Filter id is required","code":"Contract.NotEmpty"},{"field":"Configuration.Filters[0].Operator","message":"Filter operator is required","code":"Contract.NotEmpty"},{"field":"Configuration.Sorting[0].Id","message":"Sorting id is required","code":"Contract.NotEmpty"},{"field":"Configuration.Columns[0].Key","message":"Column key is required","code":"Contract.NotEmpty"},{"field":"Configuration.Columns[0].Order","message":"Column order must be zero or greater","code":"Contract.GreaterThanOrEqualTo"},{"field":"Configuration.Columns[0].Width","message":"Column width must be greater than 0","code":"Contract.GreaterThan"}]""",
        """DataTable.GetDataTableViewsQuery=[{"field":"TableKey","message":"TableKey is required","code":"Contract.NotEmpty"}]""",
        """DataTable.GetDataTableViewQuery=[{"field":"TableKey","message":"TableKey is required","code":"Contract.NotEmpty"},{"field":"Id","message":"Id must be greater than 0","code":"Contract.GreaterThan"}]""",
        """DataTable.CreateDataTableViewCommand=[{"field":"TableKey","message":"TableKey is required","code":"Contract.NotEmpty"},{"field":"Request","message":"Request is required","code":"Contract.NotNull"}]""",
        """DataTable.UpdateDataTableViewCommand=[{"field":"TableKey","message":"TableKey is required","code":"Contract.NotEmpty"},{"field":"Id","message":"Id must be greater than 0","code":"Contract.GreaterThan"},{"field":"Request","message":"Request is required","code":"Contract.NotNull"}]""",
        """DataTable.DeleteDataTableViewCommand=[{"field":"TableKey","message":"TableKey is required","code":"Contract.NotEmpty"},{"field":"Id","message":"Id must be greater than 0","code":"Contract.GreaterThan"}]""",
        """DataTable.GetDataTableExportStatusQuery=[{"field":"RequestId","message":"RequestId is required","code":"Contract.NotEmpty"}]""",
        """DataTable.GetDataTableExportDownloadQuery=[{"field":"RequestId","message":"RequestId is required","code":"Contract.NotEmpty"}]""",
        """DataTable.SetDefaultDataTableViewCommand=[{"field":"TableKey","message":"TableKey is required","code":"Contract.NotEmpty"},{"field":"Id","message":"Id must be greater than 0","code":"Contract.GreaterThan"}]""",
    ];

    [Fact]
    public void GoldenComparisons()
    {
        var lines = new List<string>();
        var clock = new FakeTimeProvider(new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero));
        lines.Add(Capture(
            "Weather.CreateWeatherForecastCommand",
            new CreateWeatherForecastCommandValidator(clock),
            new CreateWeatherForecastCommand(new CreateWeatherForecastRequest
            {
                Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-1),
                TemperatureC = 200,
                Summary = string.Empty,
            })));
        lines.Add(Capture(
            "Weather.UpdateWeatherForecastCommand",
            new UpdateWeatherForecastCommandValidator(),
            new UpdateWeatherForecastCommand(0, new CreateWeatherForecastRequest
            {
                Date = default,
                TemperatureC = 200,
                Summary = string.Empty,
            }, "0000000000000001")));
        lines.Add(Capture(
            "Weather.GetWeatherForecastQuery",
            new GetWeatherForecastQueryValidator(),
            new GetWeatherForecastQuery(new BuildingBlocks.Abstractions.Pagination.PaginationRequest { Page = 0, PageSize = 200 })));
        lines.Add(Capture(
            "Auth.LoginCommand",
            new LoginCommandValidator(),
            new LoginCommand(new LoginRequest("bad", string.Empty))));
        lines.Add(Capture(
            "Auth.RegisterCommand",
            new RegisterCommandValidator(),
            new RegisterCommand(new RegisterRequest("bad", "short", string.Empty, "ok"))));
        lines.Add(Capture(
            "Auth.RefreshTokenCommand",
            new RefreshTokenCommandValidator(),
            new RefreshTokenCommand(new RefreshTokenRequest(string.Empty))));

        var grid = new GetDataTableGridDataQuery(string.Empty, new DataTableQueryRequestDto
        {
            Page = 0,
            PageSize = 0,
            Search = new string('s', DataTableLimits.MaxSearchLength + 1),
            GroupBy = ["", new string('g', 101), "a", "b"],
            Sorting = [new DataTableSortDto { Id = string.Empty }],
            Filters = [new DataTableFilterDto { Id = string.Empty, Operator = string.Empty }],
        });
        lines.Add(Capture("DataTable.GetDataTableGridDataQuery",
            new GetDataTableGridDataQueryValidator(), grid));

        var export = new CreateDataTableExportCommand(7, new DataTableExportRequestDto
        {
            Page = 0,
            PageSize = 0,
            Search = new string('s', DataTableLimits.MaxSearchLength + 1),
            Sorting = [.. Enumerable.Range(0, DataTableLimits.MaxSorting + 1)
                .Select(index => new DataTableSortDto { Id = index == 0 ? string.Empty : "Date" })],
            Filters = Json("[]"),
        });
        lines.Add(Capture("DataTable.CreateDataTableExportCommand",
            new CreateDataTableExportCommandValidator(), export));

        lines.Add(Capture("DataTable.GetDataTableDefinitionQuery",
            new GetDataTableDefinitionQueryValidator(), new GetDataTableDefinitionQuery(string.Empty)));
        lines.Add(Capture("DataTable.GetDataTablePreferencesQuery",
            new GetDataTablePreferencesQueryValidator(), new GetDataTablePreferencesQuery(string.Empty, 0)));
        lines.Add(Capture("DataTable.DeleteDataTablePreferencesCommand",
            new DeleteDataTablePreferencesCommandValidator(), new DeleteDataTablePreferencesCommand(string.Empty, 0)));

        var savePreferences = new SaveDataTablePreferencesCommand(string.Empty, 0, new SaveDataTablePreferencesRequestDto
        {
            SchemaVersion = 2,
            ExpectedRevision = -1,
            Preferences = new DataTablePreferencesDto
            {
                Columns = [new DataTableColumnPreferenceDto { Key = string.Empty, Order = -1, Width = 0 }],
                Sorting = [new DataTableSortDto { Id = string.Empty }],
                Density = string.Empty,
                PageSize = 0,
            },
        });
        lines.Add(Capture("DataTable.SaveDataTablePreferencesCommand",
            new SaveDataTablePreferencesCommandValidator(), savePreferences));

        var viewShape = new SaveDataTableViewRequestDto
        {
            Name = string.Empty,
            Description = new string('d', 501),
            Configuration = new DataTableViewConfigurationDto
            {
                SchemaVersion = 2,
                PageSize = 0,
                Search = new string('s', DataTableLimits.MaxSearchLength + 1),
                GroupBy = ["", new string('g', 101), "a", "b"],
                Filters = [new DataTableFilterDto { Id = string.Empty, Operator = string.Empty }],
                Sorting = [new DataTableSortDto { Id = string.Empty }],
                Columns = [new DataTableColumnPreferenceDto { Key = string.Empty, Order = -1, Width = 0 }],
            },
        };
        lines.Add(Capture("DataTable.DataTableViewRequestShapeValidator",
            new DataTableViewRequestShapeValidator(), viewShape));
        lines.Add(Capture("DataTable.GetDataTableViewsQuery",
            new GetDataTableViewsQueryValidator(), new GetDataTableViewsQuery(string.Empty, 0)));
        lines.Add(Capture("DataTable.GetDataTableViewQuery",
            new GetDataTableViewQueryValidator(), new GetDataTableViewQuery(string.Empty, 0, 0)));
        lines.Add(Capture("DataTable.CreateDataTableViewCommand",
            new CreateDataTableViewCommandValidator(), new CreateDataTableViewCommand(string.Empty, 0, null!)));
        lines.Add(Capture("DataTable.UpdateDataTableViewCommand",
            new UpdateDataTableViewCommandValidator(), new UpdateDataTableViewCommand(string.Empty, 0, 0, null!)));
        lines.Add(Capture("DataTable.DeleteDataTableViewCommand",
            new DeleteDataTableViewCommandValidator(), new DeleteDataTableViewCommand(string.Empty, 0, 0)));
        lines.Add(Capture("DataTable.GetDataTableExportStatusQuery",
            new GetDataTableExportStatusQueryValidator(), new GetDataTableExportStatusQuery(Guid.Empty, 0)));
        lines.Add(Capture("DataTable.GetDataTableExportDownloadQuery",
            new GetDataTableExportDownloadQueryValidator(), new GetDataTableExportDownloadQuery(Guid.Empty, 0)));
        lines.Add(Capture("DataTable.SetDefaultDataTableViewCommand",
            new SetDefaultDataTableViewCommandValidator(), new SetDefaultDataTableViewCommand(string.Empty, 0, 0)));

        lines.Should().Equal(Expected);
    }
}

