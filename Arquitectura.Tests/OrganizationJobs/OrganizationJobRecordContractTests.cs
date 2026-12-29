using System.Text.Json;
using Modules.Organizations.Contracts;
using Xunit;

namespace Arquitectura.Tests.OrganizationJobs;

public sealed class OrganizationJobRecordContractTests
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void PageWireContract_PreservesPaginationMetadataAndSuppliedOrder()
    {
        var stamp = new DateTimeOffset(2026, 3, 5, 6, 7, 8, TimeSpan.Zero);
        var firstId = Guid.Parse("632c7757-4e8d-4c79-bf12-393e2d4d370a");
        var secondId = Guid.Parse("aaaf29e4-63ce-45da-8d81-94fd17b0b414");
        var first = new OrganizationJobItem(firstId, "pdf-report", "completed", "pdf",
            stamp, stamp.AddDays(1), false, false, false, null);
        var second = new OrganizationJobItem(secondId, "export", "pending", "csv",
            stamp.AddMinutes(1), null, false, false, false, null);

        using var wire = JsonSerializer.SerializeToDocument(new OrganizationJobPage([first, second], 3, 10, 25), WireOptions);
        var root = wire.RootElement;
        Assert.Equal(3, root.GetProperty("page").GetInt32());
        Assert.Equal(10, root.GetProperty("pageSize").GetInt32());
        Assert.Equal(25L, root.GetProperty("totalCount").GetInt64());
        Assert.Collection(root.GetProperty("items").EnumerateArray(),
            item =>
            {
                Assert.Equal(firstId, item.GetProperty("id").GetGuid());
                Assert.Equal("pdf-report", item.GetProperty("kind").GetString());
                Assert.Equal("completed", item.GetProperty("state").GetString());
                Assert.Equal("pdf", item.GetProperty("format").GetString());
                Assert.Equal(stamp, item.GetProperty("createdAt").GetDateTimeOffset());
                Assert.Equal(stamp.AddDays(1), item.GetProperty("expiresAt").GetDateTimeOffset());
            },
            item =>
            {
                Assert.Equal(secondId, item.GetProperty("id").GetGuid());
                Assert.Equal("export", item.GetProperty("kind").GetString());
                Assert.Equal("pending", item.GetProperty("state").GetString());
                Assert.Equal("csv", item.GetProperty("format").GetString());
                Assert.Equal(stamp.AddMinutes(1), item.GetProperty("createdAt").GetDateTimeOffset());
                Assert.Equal(JsonValueKind.Null, item.GetProperty("expiresAt").ValueKind);
            });
    }

    [Fact]
    public void EmptyPageAndNullableExpiry_RoundTripWithoutInventingValues()
    {
        var empty = new OrganizationJobPage([], 4, 20, 45);
        var restoredPage = Assert.IsType<OrganizationJobPage>(
            JsonSerializer.Deserialize<OrganizationJobPage>(JsonSerializer.Serialize(empty, WireOptions), WireOptions));
        Assert.Empty(restoredPage.Items);
        Assert.Equal(4, restoredPage.Page);
        Assert.Equal(20, restoredPage.PageSize);
        Assert.Equal(45L, restoredPage.TotalCount);

        var stamp = new DateTimeOffset(2026, 3, 5, 6, 7, 8, TimeSpan.Zero);
        var id = Guid.Parse("aaaf29e4-63ce-45da-8d81-94fd17b0b414");
        var item = new OrganizationJobItem(id, "export", "pending", "xlsx", stamp, null, false, false, false, null);
        var restoredItem = Assert.IsType<OrganizationJobItem>(
            JsonSerializer.Deserialize<OrganizationJobItem>(JsonSerializer.Serialize(item, WireOptions), WireOptions));
        Assert.Equal(id, restoredItem.Id);
        Assert.Equal("export", restoredItem.Kind);
        Assert.Equal("pending", restoredItem.State);
        Assert.Equal("xlsx", restoredItem.Format);
        Assert.Equal(stamp, restoredItem.CreatedAt);
        Assert.Null(restoredItem.ExpiresAt);
    }
}
