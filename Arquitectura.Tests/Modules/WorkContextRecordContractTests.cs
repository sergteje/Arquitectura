using System.Text.Json;
using Modules.Organizations.Contracts;
using Modules.Organizations.Persistence;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class WorkContextRecordContractTests
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);
    private static readonly DateOnly Start = new(2026, 1, 1);
    private static readonly DateOnly End = new(2026, 12, 31);

    [Fact]
    public void ContextWireRecords_PreserveDateOnlyTextIdentifiersAndCollectionOrder()
    {
        const string branchId = "9007199254740993";
        const string yearId = "9223372036854775807";
        var context = new WorkContextDto(
            [new(branchId, "North", false)],
            [new(branchId, "8", "First center"), new(branchId, "7", "Second center")],
            [new(yearId, "2026", Start, End)],
            [new(yearId, "15", "January", Start, new DateOnly(2026, 1, 31), false)],
            [new("9007199254740994", "draft", "opaque-version")],
            [new("9007199254740994", branchId, "8", yearId, "15", Start)]);

        using var wire = JsonSerializer.SerializeToDocument(context, WireOptions);
        var root = wire.RootElement;
        var branch = Assert.Single(root.GetProperty("branches").EnumerateArray());
        Assert.Equal(branchId, branch.GetProperty("branchId").GetString());
        Assert.Equal("North", branch.GetProperty("name").GetString());
        Assert.Collection(root.GetProperty("centers").EnumerateArray(),
            center =>
            {
                Assert.Equal(branchId, center.GetProperty("branchId").GetString());
                Assert.Equal("8", center.GetProperty("workCenterId").GetString());
                Assert.Equal("First center", center.GetProperty("name").GetString());
            },
            center => Assert.Equal("7", center.GetProperty("workCenterId").GetString()));

        var year = Assert.Single(root.GetProperty("years").EnumerateArray());
        Assert.Equal(yearId, year.GetProperty("fiscalYearId").GetString());
        Assert.Equal("2026", year.GetProperty("name").GetString());
        Assert.Equal("2026-01-01", year.GetProperty("startsOn").GetString());
        Assert.Equal("2026-12-31", year.GetProperty("endsOn").GetString());

        var period = Assert.Single(root.GetProperty("periods").EnumerateArray());
        Assert.Equal(yearId, period.GetProperty("fiscalYearId").GetString());
        Assert.Equal("15", period.GetProperty("periodId").GetString());
        Assert.Equal("January", period.GetProperty("name").GetString());
        Assert.Equal("2026-01-31", period.GetProperty("endsOn").GetString());

        var draft = Assert.Single(root.GetProperty("drafts").EnumerateArray());
        Assert.Equal("9007199254740994", draft.GetProperty("requestId").GetString());
        Assert.Equal("draft", draft.GetProperty("subject").GetString());
        Assert.Equal("opaque-version", draft.GetProperty("version").GetString());

        var assignment = Assert.Single(root.GetProperty("assignments").EnumerateArray());
        Assert.Equal("9007199254740994", assignment.GetProperty("requestId").GetString());
        Assert.Equal(branchId, assignment.GetProperty("branchId").GetString());
        Assert.Equal("8", assignment.GetProperty("workCenterId").GetString());
        Assert.Equal(yearId, assignment.GetProperty("fiscalYearId").GetString());
        Assert.Equal("15", assignment.GetProperty("periodId").GetString());
        Assert.Equal("2026-01-01", assignment.GetProperty("documentDate").GetString());
    }

    [Fact]
    public void MutationRecord_PreservesOptionalDateAndTextValues()
    {
        var original = new WorkContextMutation("synthetic-label");
        Assert.Null(original.Name);
        Assert.Null(original.BranchId);
        Assert.Null(original.WorkCenterId);
        Assert.Null(original.FiscalYearId);
        Assert.Null(original.PeriodId);
        Assert.Null(original.StartsOn);
        Assert.Null(original.EndsOn);
        Assert.Null(original.RequestId);
        Assert.Null(original.DocumentDate);
        Assert.Null(original.ExpectedVersion);

        var populated = original with
        {
            Name = "example",
            BranchId = "9007199254740993",
            WorkCenterId = "8",
            FiscalYearId = "9223372036854775807",
            PeriodId = "15",
            StartsOn = Start,
            EndsOn = End,
            RequestId = "9007199254740994",
            DocumentDate = new DateOnly(2026, 2, 28),
            ExpectedVersion = "opaque-version"
        };

        using var wire = JsonSerializer.SerializeToDocument(populated, WireOptions);
        var root = wire.RootElement;
        Assert.Equal("example", root.GetProperty("name").GetString());
        Assert.Equal("9007199254740993", root.GetProperty("branchId").GetString());
        Assert.Equal("8", root.GetProperty("workCenterId").GetString());
        Assert.Equal("9223372036854775807", root.GetProperty("fiscalYearId").GetString());
        Assert.Equal("15", root.GetProperty("periodId").GetString());
        Assert.Equal("2026-01-01", root.GetProperty("startsOn").GetString());
        Assert.Equal("2026-12-31", root.GetProperty("endsOn").GetString());
        Assert.Equal("9007199254740994", root.GetProperty("requestId").GetString());
        Assert.Equal("2026-02-28", root.GetProperty("documentDate").GetString());
        Assert.Equal("opaque-version", root.GetProperty("expectedVersion").GetString());
        Assert.Null(original.DocumentDate);
    }

    [Fact]
    public void OperationRecord_PreservesTypedIdentifiersDatesAndOpaqueBytes()
    {
        byte[] version = [1, 2, 3];
        var operation = new WorkContextOperation("synthetic-label", "example", 9007199254740993L, 8,
            long.MaxValue, 15, Start, End, null, 9007199254740994L, new DateOnly(2026, 2, 28), version);

        Assert.Equal("example", operation.Name);
        Assert.Equal(9007199254740993L, operation.BranchId);
        Assert.Equal(8L, operation.WorkCenterId);
        Assert.Equal(long.MaxValue, operation.FiscalYearId);
        Assert.Equal(15L, operation.PeriodId);
        Assert.Equal(Start, operation.StartsOn);
        Assert.Equal(End, operation.EndsOn);
        Assert.Equal(9007199254740994L, operation.RequestId);
        Assert.Equal(new DateOnly(2026, 2, 28), operation.DocumentDate);
        Assert.Equal(version, operation.ExpectedVersion);
        Assert.Null((operation with { ExpectedVersion = null }).ExpectedVersion);
    }
}
