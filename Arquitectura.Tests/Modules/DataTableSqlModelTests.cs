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
    public void UserTableViewsHasUserIdTableIdIndex()
    {
        var sql = File.ReadAllText(Path.Combine(
            RepoRoot(),
            "Arquitectura.Database",
            "dbo",
            "Tables",
            "UserTableViews.sql"));

        sql.Should().MatchRegex(
            @"INDEX\s+\[?\w+\]?\s+ON\s+\[?dbo\]?\.\[?UserTableViews\]?\s*\(\s*\[?UserId\]?(?:\s+ASC)?\s*,\s*\[?TableId\]?(?:\s+ASC)?\s*\)");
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
        seed.Should().NotContain("'Users'");
        seed.Should().NotContain("FilterOptionsSource");
    }
}
