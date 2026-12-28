using System.Text.Json;
using FluentAssertions;
using Moq;
using Modules.DataTable.Contracts;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using ResulTus.Testing;
using Xunit;
using static Arquitectura.Tests.Modules.VerifierNestedFilterProbes;

namespace Arquitectura.Tests.Modules;

/// <summary>In-process export contract tests separated from file/job I/O for the fixed mutation shard.</summary>
public sealed class DataTableExportPayloadTests
{
    [Fact]
    public void ExportPayload_RoundTripsLegacyArrayByteIdenticalAndGroupedTree()
    {
        var flat = new List<DataTableFilterDto>
        {
            Rule("Summary", "contains", Value("\"rain\"")),
            Rule("TemperatureC", "greaterThan", Value("20"))
        };
        var legacyJson = ExportFilterPayload.Write(new DataTableQueryRequestDto { Filters = flat });
        legacyJson.Should().Be(JsonSerializer.Serialize(flat, Web), "flat exports keep the persisted array shape");
        using (var doc = JsonDocument.Parse(legacyJson))
        {
            doc.RootElement.ValueKind.Should().Be(JsonValueKind.Array);
        }
        var (legacyRead, legacyGroup) = ExportFilterPayload.Read(legacyJson);
        JsonSerializer.Serialize(legacyRead, Web).Should().Be(JsonSerializer.Serialize(flat, Web));
        legacyGroup.Should().BeNull();

        var group = Group("or",
            [Rule("Summary", "contains", Value("\"sun\""))],
            [Group("and",
                [Rule("TemperatureC", "lessThan", Value("10")), Rule("Summary", "equals", Value("\"Cold\""))])]);
        var groupedRequest = new DataTableQueryRequestDto { Filters = flat, FilterGroup = group };
        var groupedJson = ExportFilterPayload.Write(groupedRequest);
        using (var doc = JsonDocument.Parse(groupedJson))
        {
            doc.RootElement.ValueKind.Should().Be(JsonValueKind.Object);
            doc.RootElement.TryGetProperty("filters", out _).Should().BeTrue();
            doc.RootElement.TryGetProperty("filterGroup", out var nested).Should().BeTrue();
            nested.GetProperty("operator").GetString().Should().Be("or");
            nested.GetProperty("groups")[0].GetProperty("operator").GetString().Should().Be("and");
        }
        var (groupedFilters, groupedGroup) = ExportFilterPayload.Read(groupedJson);
        JsonSerializer.Serialize(groupedFilters, Web).Should().Be(JsonSerializer.Serialize(flat, Web));
        JsonSerializer.Serialize(groupedGroup, Web).Should().Be(JsonSerializer.Serialize(group, Web));
        var replayed = ExportFilterPayload.Write(new DataTableQueryRequestDto { Filters = groupedFilters, FilterGroup = groupedGroup });
        replayed.Should().Be(groupedJson, "persisted grouped export payload must replay to the same shape");
    }

    [Theory]
    [InlineData("""{"filters":[]}""")]
    [InlineData("""{"filters":[],"filterGroup":null}""")]
    [InlineData("""{"filters":null,"filterGroup":{"operator":"and","filters":[],"groups":[]}}""")]
    public void ExportPayload_MalformedGroupedEnvelope_IsRejected(string json)
    {
        FluentActions.Invoking(() => ExportFilterPayload.Read(json))
            .Should().Throw<JsonException>();
    }

    [Fact]
    public async Task ExportHandler_MalformedGroupIsRejectedBeforePersisting()
    {
        var (repository, registry) = ViewMocks();
        var queue = new Mock<IExportJobQueue>();
        var handler = new CreateDataTableExportCommandHandler(repository.Object, registry.Object, queue.Object);
        var request = new DataTableExportRequestDto
        {
            TableKey = "WeatherForecasts",
            Page = 1,
            PageSize = 20,
            Sorting = [],
            Filters = Value("[]"),
            FilterGroup = Group("and")
        };
        var result = await handler.Handle(new CreateDataTableExportCommand(7, request), Token);
        result.ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");
        repository.Verify(
            x => x.CreateExportRequestAsync(
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<ExportRequestPayload>(), It.IsAny<CancellationToken>()),
            Times.Never);
        queue.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\r\n")]
    [InlineData("null")]
    public void ExportPayload_EmptyAndJsonNullRestoreEmptyFlatFilters(string? json)
    {
        var (filters, group) = ExportFilterPayload.Read(json);
        filters.Should().BeEmpty();
        group.Should().BeNull();
    }

    [Theory]
    [InlineData("""{"filters":[],"filterGroup":null}""")]
    [InlineData("""{"filters":null,"filterGroup":{"operator":"and","filters":[],"groups":[]}}""")]
    public void ExportPayload_InvalidGroupedMembersPreserveDiagnostic(string json)
    {
        FluentActions.Invoking(() => ExportFilterPayload.Read(json)).Should().Throw<JsonException>()
            .WithMessage("The stored grouped export filter payload is invalid.");
    }
}
