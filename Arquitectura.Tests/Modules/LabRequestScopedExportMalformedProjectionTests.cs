using BuildingBlocks.AspNetCore;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Modules.DataTable.Contracts;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Persistence;
using Modules.DataTable.Scoped;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabRequestScopedExportMalformedProjectionTests
{
    [Theory]
    [InlineData("bad")]
    [InlineData("csv ")]
    public async Task UnsupportedFormatAndMissingFileNameNeverAdvertiseDownload(string format)
    {
        var token = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid();
        var clock = new FakeTimeProvider(new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero));
        var now = clock.GetUtcNow().UtcDateTime;
        var demand = new OrganizationGridDemand(101, 12);
        var record = new ExportRequestRecord(
            RequestId: id, TableKey: "LabRequests", Status: "Completed", FiltersJson: "[]",
            Search: null, SortingJson: "[]", Page: 1, PageSize: 1, AllFiltered: true,
            SortColumn: null, SortDirection: null, FileName: null, FilePath: null,
            ErrorMessage: null, CreatedAt: now.AddMinutes(-1), CompletedAt: now,
            ExpiresAt: now.AddHours(1), Format: format, OrganizationId: 101,
            AccessMask: 1, ActorUserId: 12);
        var global = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var scoped = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var storage = new Mock<IExportFileStorage>(MockBehavior.Strict);
        scoped.Setup(x => x.GetExportAsync(101, 12, id, token))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(record));

        var status = new GetDataTableExportStatusQueryHandler(global.Object, clock, scoped.Object);
        var dto = (await status.Handle(new(id, 12) { OrganizationScope = demand }, token)).ShouldSucceed();
        dto.RequestId.Should().Be(id);
        dto.Status.Should().Be("Completed");
        dto.FileName.Should().BeNull();
        dto.Error.Should().BeNull();
        dto.DownloadUrl.Should().BeNull();

        var download = new GetDataTableExportDownloadQueryHandler(global.Object, storage.Object, clock, scoped.Object);
        var result = await download.Handle(new(id, 12) { OrganizationScope = demand }, token);
        var error = result.ShouldFail().Error;
        error.Code.Should().Be("EXPORT_NOT_FOUND");
        ResultStatus.Map(error).Should().Be(404);

        scoped.Verify(x => x.GetExportAsync(101, 12, id, token), Times.Exactly(2));
        scoped.VerifyNoOtherCalls();
        global.VerifyNoOtherCalls();
        storage.VerifyNoOtherCalls();
    }
}
