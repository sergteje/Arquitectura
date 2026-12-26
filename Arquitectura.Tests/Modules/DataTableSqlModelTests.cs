using FluentAssertions;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class DataTableSqlModelTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "Arquitectura.Database", "Arquitectura.Database.sqlproj")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public void AllDatabaseSqlFilesAreRegisteredInSqlproj()
    {
        var databaseRoot = Path.Combine(RepoRoot(), "Arquitectura.Database");
        var project = File.ReadAllText(Path.Combine(databaseRoot, "Arquitectura.Database.sqlproj"));

        var missing = Directory.EnumerateFiles(databaseRoot, "*.sql", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(databaseRoot, path).Replace('/', '\\'))
            .Where(relative => !project.Contains($"Include=\"{relative}\"", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        missing.Should().BeEmpty();
    }

    [Fact]
    public void LegacyGetTableDataProcedureIsRemoved()
    {
        var databaseRoot = Path.Combine(RepoRoot(), "Arquitectura.Database");
        var legacyProc = Path.Combine(databaseRoot, "dbo", "Stored Procedures", "sp_GetTableData.sql");
        var project = File.ReadAllText(Path.Combine(databaseRoot, "Arquitectura.Database.sqlproj"));

        File.Exists(legacyProc).Should().BeFalse();
        project.Should().NotContain("sp_GetTableData.sql");
    }

    [Fact]
    public void UserTableViewsHasUserIdTableIdOrganizationAccessIndex()
    {
        var sql = File.ReadAllText(Path.Combine(
            RepoRoot(),
            "Arquitectura.Database",
            "dbo",
            "Tables",
            "UserTableViews.sql"));

        sql.Should().MatchRegex(
            @"INDEX\s+\[?\w+\]?\s+ON\s+\[?dbo\]?\.\[?UserTableViews\]?\s*\(\s*\[?UserId\]?(?:\s+ASC)?\s*,\s*\[?TableId\]?(?:\s+ASC)?\s*,\s*\[?OrganizationId\]?(?:\s+ASC)?\s*,\s*\[?AccessMask\]?(?:\s+ASC)?\s*\)");
    }

    [Fact]
    public void ViewProceduresSupportSharedVisibilityAndOwnership()
    {
        var folder = Path.Combine(RepoRoot(), "Arquitectura.Database", "dbo", "Stored Procedures");
        string Read(string name) => File.ReadAllText(Path.Combine(folder, name));

        Read("sp_GetUserTableViews.sql").Should()
            .Contain("v.OrganizationId IS NULL AND v.AccessMask=0")
            .And.Contain("v.UserId = @UserId OR v.IsShared = 1")
            .And.Contain("AS IsOwner")
            .And.Contain("THEN v.IsDefault ELSE 0");
        Read("sp_GetUserTableViewById.sql").Should()
            .Contain("v.OrganizationId IS NULL AND v.AccessMask=0")
            .And.Contain("v.UserId = @UserId OR v.IsShared = 1")
            .And.Contain("CASE WHEN v.UserId = @UserId THEN v.IsDefault ELSE 0 END")
            .And.Contain("AS IsOwner");
        Read("sp_SetDefaultUserTableView.sql").Should().Contain("WHERE OrganizationId IS NULL AND AccessMask=0 AND Id = @Id AND UserId = @UserId");
        Read("sp_CreateUserTableView.sql").Should()
            .Contain("@IsShared BIT = 0")
            .And.Contain("@IsShared, @Now");
        Read("sp_UpdateUserTableView.sql").Should()
            .Contain("@IsShared BIT = 0")
            .And.Contain("IsShared = @IsShared");
        Read("sp_DeleteUserTableView.sql").Should().Contain("WHERE OrganizationId IS NULL AND AccessMask=0 AND Id = @Id AND UserId = @UserId");
    }

    [Fact]
    public void WeatherForecastGridDataProcedureSupportsGroupingAndAggregation()
    {
        var sql = File.ReadAllText(Path.Combine(
            RepoRoot(),
            "Arquitectura.Database",
            "dbo",
            "Stored Procedures",
            "sp_WeatherForecast_GridData.sql"));

        sql.Should().Contain("@GroupBy NVARCHAR(100) = NULL")
            .And.Contain("@GroupByJson NVARCHAR(MAX) = NULL")
            .And.Contain("@AggregatesJson NVARCHAR(MAX) = NULL")
            .And.Contain("GROUP BY")
            .And.Contain("AS [__count]")
            .And.Contain("AS [__level]")
            .And.Contain("WHEN N'sum' THEN N'CAST(SUM(CAST('")
            .And.Contain("WHEN N'avg' THEN N'CAST(AVG(CAST('")
            .And.Contain("AVG(CAST(TemperatureC AS DECIMAL(18,2)))")
            .And.Contain("OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY");
    }

    [Fact]
    public void SeedDefinesWeatherForecastsWithoutUsers()
    {
        var seed = File.ReadAllText(Path.Combine(
            RepoRoot(),
            "Arquitectura.Database",
            "dbo",
            "Seed",
            "DataTable_Metadata_Seed.sql"));

        seed.Should().Contain("'WeatherForecasts'");
        seed.Should().Contain("'comfortable'");
        seed.Should().Contain("\"options\"");
        seed.Should().Contain("\"aggregate\":\"avg\"");
        seed.Should().NotContain("'Users'");
        seed.Should().NotContain("FilterOptionsSource");
    }
}
