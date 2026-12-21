namespace Modules.DataTable.Infrastructure.Jobs;

/// <summary>Options for the CSV export background job.</summary>
public sealed class DataTableExportOptions
{
    /// <summary>The configuration section name.</summary>
    public const string SectionName = "DataTable:Export";

    /// <summary>Gets or sets the directory where CSV files are written.</summary>
    public string OutputDirectory { get; set; } = Path.Combine(Path.GetTempPath(), "arquitectura-exports");
}
