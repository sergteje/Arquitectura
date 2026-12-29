using System.Text.Json;
using Modules.LabRequests.Contracts;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabRequestRecordContractTests
{
    private static readonly JsonSerializerOptions WireOptions = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset Stamp = new(2026, 3, 5, 6, 7, 8, TimeSpan.Zero);

    [Fact]
    public void SummaryPageWireContract_PreservesLargeTextIdentifiersAndRowOrder()
    {
        const string organization = "9223372036854775807";
        var first = new LabRequestSummaryDto(organization, "9007199254740993", "first", "Draft", "0000000000000001", Stamp, Stamp.AddMinutes(1));
        var second = first with { RequestId = "9007199254740994", Subject = "second" };
        using var wire = JsonSerializer.SerializeToDocument(new LabRequestPage([first, second], 25, 2, 10), WireOptions);
        var page = wire.RootElement;

        Assert.Equal(25L, page.GetProperty("totalCount").GetInt64());
        Assert.Equal(2, page.GetProperty("page").GetInt32());
        Assert.Equal(10, page.GetProperty("pageSize").GetInt32());
        Assert.Collection(page.GetProperty("items").EnumerateArray(),
            row =>
            {
                Assert.Equal(organization, row.GetProperty("organizationId").GetString());
                Assert.Equal("9007199254740993", row.GetProperty("requestId").GetString());
                Assert.Equal("first", row.GetProperty("subject").GetString());
                Assert.Equal("Draft", row.GetProperty("state").GetString());
                Assert.Equal("0000000000000001", row.GetProperty("version").GetString());
                Assert.Equal(Stamp, row.GetProperty("createdAtUtc").GetDateTimeOffset());
                Assert.Equal(Stamp.AddMinutes(1), row.GetProperty("updatedAtUtc").GetDateTimeOffset());
            },
            row => Assert.Equal("9007199254740994", row.GetProperty("requestId").GetString()));
    }

    [Fact]
    public void RequestWireContract_PreservesOrderedLinesAndExactPricingStrings()
    {
        var request = new LabRequestDto("11", "29", "example", null, "Draft", "v1", Stamp, Stamp,
            [new(2, "second"), new(1, "first")])
        {
            Pricing = new("EUR", "9007199254740993",
                [new("1000", "9007199254740993", "9007199254740993"), new("0005", "0", "0")]),
            DocumentNumber = "SER-0009"
        };
        using var wire = JsonSerializer.SerializeToDocument(request, WireOptions);
        var root = wire.RootElement;
        Assert.Equal("SER-0009", root.GetProperty("documentNumber").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("notes").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("customFields").ValueKind);
        Assert.Collection(root.GetProperty("lines").EnumerateArray(),
            line => { Assert.Equal(2, line.GetProperty("lineNumber").GetInt32()); Assert.Equal("second", line.GetProperty("text").GetString()); },
            line => { Assert.Equal(1, line.GetProperty("lineNumber").GetInt32()); Assert.Equal("first", line.GetProperty("text").GetString()); });
        var pricing = root.GetProperty("pricing");
        Assert.Equal("EUR", pricing.GetProperty("currency").GetString());
        Assert.Equal("9007199254740993", pricing.GetProperty("totalMinor").GetString());
        Assert.Collection(pricing.GetProperty("lines").EnumerateArray(),
            line =>
            {
                Assert.Equal("1000", line.GetProperty("quantityMilli").GetString());
                Assert.Equal("9007199254740993", line.GetProperty("unitPriceMinor").GetString());
                Assert.Equal("9007199254740993", line.GetProperty("lineTotalMinor").GetString());
            },
            line => Assert.Equal("0005", line.GetProperty("quantityMilli").GetString()));
    }

    [Fact]
    public void SaveBody_PreservesOptionalDefaultsAndExplicitBodyValues()
    {
        var original = new SaveLabRequestBody("example", null, ["first", null, "third"]);
        Assert.Null(original.Version);
        Assert.Null(original.CustomFields);
        Assert.Null(original.Pricing);
        var pricing = new SaveLabRequestPricing("EUR", [new("1000", "9007199254740993"), null]);
        var updated = original with { Version = "v2", Pricing = pricing };
        Assert.Null(original.Version);
        Assert.Null(original.Pricing);

        using var wire = JsonSerializer.SerializeToDocument(updated, WireOptions);
        var root = wire.RootElement;
        Assert.Equal("example", root.GetProperty("subject").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("notes").ValueKind);
        Assert.Equal("v2", root.GetProperty("version").GetString());
        Assert.Collection(root.GetProperty("lines").EnumerateArray(),
            line => Assert.Equal("first", line.GetString()),
            line => Assert.Equal(JsonValueKind.Null, line.ValueKind),
            line => Assert.Equal("third", line.GetString()));
        Assert.Collection(root.GetProperty("pricing").GetProperty("lines").EnumerateArray(),
            line =>
            {
                Assert.Equal("1000", line.GetProperty("quantityMilli").GetString());
                Assert.Equal("9007199254740993", line.GetProperty("unitPriceMinor").GetString());
            },
            line => Assert.Equal(JsonValueKind.Null, line.ValueKind));
    }

    [Fact]
    public void TraceWireContract_PreservesLinkedVersionsAttachmentsAndChronology()
    {
        var document = Guid.Parse("632c7757-4e8d-4c79-bf12-393e2d4d370a");
        var trace = new LabRequestTraceDto("v3", false, false,
            [new("9007199254740993", "earlier", "Draft", "Related", true, "v1", "other1", "v3", Stamp)],
            [new(document, "sample.txt", "text/plain", 123, "v2", Stamp.AddHours(1))],
            [new("v1", "Draft", 2, Stamp), new("v2", "Draft", 1, Stamp.AddMinutes(1))]);

        using var wire = JsonSerializer.SerializeToDocument(trace, WireOptions);
        var root = wire.RootElement;
        Assert.Equal("v3", root.GetProperty("version").GetString());
        var link = Assert.Single(root.GetProperty("links").EnumerateArray());
        Assert.Equal("9007199254740993", link.GetProperty("requestId").GetString());
        Assert.Equal("earlier", link.GetProperty("subject").GetString());
        Assert.Equal("Related", link.GetProperty("kind").GetString());
        Assert.True(link.GetProperty("isEarlier").GetBoolean());
        Assert.Equal("v1", link.GetProperty("linkedVersion").GetString());
        Assert.Equal("other1", link.GetProperty("otherLinkedVersion").GetString());
        Assert.Equal("v3", link.GetProperty("currentVersion").GetString());
        Assert.Equal(Stamp, link.GetProperty("linkedAtUtc").GetDateTimeOffset());
        var attachment = Assert.Single(root.GetProperty("attachments").EnumerateArray());
        Assert.Equal(document, attachment.GetProperty("id").GetGuid());
        Assert.Equal("sample.txt", attachment.GetProperty("fileName").GetString());
        Assert.Equal("text/plain", attachment.GetProperty("contentType").GetString());
        Assert.Equal(123L, attachment.GetProperty("sizeBytes").GetInt64());
        Assert.Equal("v2", attachment.GetProperty("sourceVersion").GetString());
        Assert.Equal(Stamp.AddHours(1), attachment.GetProperty("expiresAt").GetDateTimeOffset());
        Assert.Collection(root.GetProperty("versions").EnumerateArray(),
            version =>
            {
                Assert.Equal("v1", version.GetProperty("version").GetString());
                Assert.Equal(2, version.GetProperty("lineCount").GetInt32());
                Assert.Equal(Stamp, version.GetProperty("occurredAtUtc").GetDateTimeOffset());
            },
            version =>
            {
                Assert.Equal("v2", version.GetProperty("version").GetString());
                Assert.Equal(1, version.GetProperty("lineCount").GetInt32());
                Assert.Equal(Stamp.AddMinutes(1), version.GetProperty("occurredAtUtc").GetDateTimeOffset());
            });
    }

    [Fact]
    public void TraceBodies_PreserveIndependentOpaqueVersionFields()
    {
        var link = new LinkLabRequestBody("Related", "v1", "other-version");
        using var linkWire = JsonSerializer.SerializeToDocument(link, WireOptions);
        Assert.Equal("Related", linkWire.RootElement.GetProperty("kind").GetString());
        Assert.Equal("v1", linkWire.RootElement.GetProperty("version").GetString());
        Assert.Equal("other-version", linkWire.RootElement.GetProperty("otherVersion").GetString());
        using var attachmentWire = JsonSerializer.SerializeToDocument(new AttachLabRequestBody(null), WireOptions);
        Assert.Equal(JsonValueKind.Null, attachmentWire.RootElement.GetProperty("version").ValueKind);
    }
}
