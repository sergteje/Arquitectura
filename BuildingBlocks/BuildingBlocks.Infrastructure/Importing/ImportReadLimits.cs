using BuildingBlocks.Abstractions.Errors;
using ResulTus;

namespace BuildingBlocks.Infrastructure.Importing;

/// <summary>Resource budget for one untrusted import. Values may be reduced by a caller.</summary>
public sealed record ImportReadLimits
{
    public long MaxInputBytes { get; init; } = 16 * 1024 * 1024;
    public int MaxRows { get; init; } = 100_000;
    public int MaxColumns { get; init; } = 256;
    public long MaxCells { get; init; } = 1_000_000;
    public int MaxCellChars { get; init; } = 32_767;
    public int MaxRecordChars { get; init; } = 1024 * 1024;
    public long MaxExpandedBytes { get; init; } = 64 * 1024 * 1024;
    public int MaxArchiveEntries { get; init; } = 256;
    public long MaxArchiveEntryBytes { get; init; } = 16 * 1024 * 1024;
    public long MaxMetadataEntryBytes { get; init; } = 2 * 1024 * 1024;

    private static readonly ImportReadLimits Ceilings = new();

    internal Result Validate()
    {
        if (MaxInputBytes <= 0 || MaxRows <= 0 || MaxColumns <= 0 || MaxCells <= 0 ||
            MaxCellChars <= 0 || MaxRecordChars < 128 || MaxExpandedBytes <= 0 ||
            MaxArchiveEntries <= 0 || MaxArchiveEntryBytes <= 0 || MaxMetadataEntryBytes <= 0 ||
            MaxInputBytes > Ceilings.MaxInputBytes || MaxRows > Ceilings.MaxRows ||
            MaxColumns > Ceilings.MaxColumns || MaxCells > Ceilings.MaxCells ||
            MaxCellChars > Ceilings.MaxCellChars || MaxRecordChars > Ceilings.MaxRecordChars ||
            MaxExpandedBytes > Ceilings.MaxExpandedBytes || MaxArchiveEntries > Ceilings.MaxArchiveEntries ||
            MaxArchiveEntryBytes > Ceilings.MaxArchiveEntryBytes || MaxMetadataEntryBytes > Ceilings.MaxMetadataEntryBytes)
            return Result.Failure(ImportErrors.InvalidLimits());
        return Result.Success();
    }
}

/// <summary>One logical CSV record or worksheet row. Cell values are not mapped to business types.</summary>
public sealed record ImportedRow(string? Worksheet, long RowNumber, IReadOnlyList<object?> Cells);
