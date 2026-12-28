using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Modules.DataTable.Contracts;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;
using static Arquitectura.Tests.Modules.LabRequestScopedExportTests;

namespace Arquitectura.Tests.Modules;

/// <summary>In-process export contract tests separated from file/job I/O for the fixed mutation shard.</summary>
public sealed class LabRequestScopedExportContractTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero));

    [Fact]
    public async Task ScopedExportHandlerGuardsDemandAndReadyFileName()
    {
        var id=Guid.NewGuid();var global=new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry=new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var queue=new Mock<IExportJobQueue>(MockBehavior.Strict);
        var scoped=new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var storage=new Mock<IExportFileStorage>(MockBehavior.Strict);
        var demand=new OrganizationGridDemand(101,12);
        var request=new DataTableExportRequestDto{TableKey="LabRequests",AllFiltered=true,Page=1,PageSize=1,Filters=System.Text.Json.JsonSerializer.SerializeToElement(Array.Empty<object>()),Sorting=[]};
        var create=new CreateDataTableExportCommandHandler(global.Object,registry.Object,queue.Object,scoped.Object);
        (await create.Handle(new(13,request){OrganizationScope=demand},Token)).ShouldFail();
        scoped.Setup(x=>x.GetDefinitionAsync(101,12,null,Token)).ReturnsAsync(Result<LabRequestGridDefinition>.Success(new(Scope,Definition)));
        scoped.Setup(x=>x.CreateExportAsync(Scope,It.IsAny<ExportRequestPayload>(),Token)).ReturnsAsync(Result<DataTableExportResponseDto>.Success(new(){RequestId=id}));
        queue.Setup(x=>x.Enqueue(id,12)).Throws(new InvalidOperationException("ambiguous enqueue"));
        (await create.Handle(new(12,request){OrganizationScope=demand},Token)).ShouldSucceed();
        (await create.Handle(new(12,new DataTableExportRequestDto{TableKey="LabRequests",Format="bad"}){OrganizationScope=demand},Token)).ShouldFail();
        var status=new GetDataTableExportStatusQueryHandler(global.Object, _clock, scoped.Object);
        var download=new GetDataTableExportDownloadQueryHandler(global.Object, storage.Object, _clock, scoped.Object);
        (await status.Handle(new(id,13){OrganizationScope=demand},Token)).ShouldFail();
        (await download.Handle(new(id,13){OrganizationScope=demand},Token)).ShouldFail();
        scoped.Setup(x=>x.GetExportAsync(101,12,id,Token)).ReturnsAsync(Result<ExportRequestRecord>.Success(Record(id)));
        (await status.Handle(new(id,12){OrganizationScope=demand},Token)).ShouldSucceed().DownloadUrl.Should().BeNull();
        (await download.Handle(new(id,12){OrganizationScope=demand},Token)).ShouldFail();
        scoped.Setup(x=>x.GetExportAsync(101,12,id,Token)).ReturnsAsync(Result<ExportRequestRecord>.Success(Record(id,"Completed") with
            {FileName="wrong-file.csv",ExpiresAt=_clock.GetUtcNow().UtcDateTime.AddHours(1)}));
        (await download.Handle(new(id,12){OrganizationScope=demand},Token)).ShouldFail();
        storage.VerifyNoOtherCalls();global.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false, 101L, 12, 12)]
    [InlineData(true, 0L, 12, 12)]
    [InlineData(true, -1L, 12, 12)]
    [InlineData(true, 101L, 12, 13)]
    public async Task ScopedExport_InvalidDemandOrMissingRepositoryFailsClosed(bool repositoryConfigured, long organizationId, int actor, int user)
    {
        var id = Guid.NewGuid();
        var global = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var queue = new Mock<IExportJobQueue>(MockBehavior.Strict);
        var scoped = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var storage = new Mock<IExportFileStorage>(MockBehavior.Strict);
        var repository = repositoryConfigured ? scoped.Object : null;
        var demand = new OrganizationGridDemand(organizationId, actor);
        var request = new DataTableExportRequestDto { TableKey = "LabRequests", Page = 1, PageSize = 1, Sorting = [],
            Filters = System.Text.Json.JsonSerializer.SerializeToElement(Array.Empty<object>()) };
        var create = new CreateDataTableExportCommandHandler(global.Object, registry.Object, queue.Object, repository);
        var status = new GetDataTableExportStatusQueryHandler(global.Object, _clock, repository);
        var download = new GetDataTableExportDownloadQueryHandler(global.Object, storage.Object, _clock, repository);
        (await create.Handle(new(user, request) { OrganizationScope = demand }, Token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await status.Handle(new(id, user) { OrganizationScope = demand }, Token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await download.Handle(new(id, user) { OrganizationScope = demand }, Token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        global.VerifyNoOtherCalls(); registry.VerifyNoOtherCalls(); queue.VerifyNoOtherCalls(); scoped.VerifyNoOtherCalls(); storage.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("csv", "text/csv")]
    [InlineData("xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task ScopedExport_ReadyStatusAndDownloadUseExactScopeNameAndToken(string format, string mediaType)
    {
        var id = Guid.NewGuid();
        var fileName = $"LabRequests-{id:N}.{format}";
        var demand = new OrganizationGridDemand(101, 12);
        var global = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var scoped = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var storage = new Mock<IExportFileStorage>(MockBehavior.Strict);
        var record = Record(id, "Completed") with { Format = format, FileName = fileName, ExpiresAt = _clock.GetUtcNow().UtcDateTime.AddHours(1) };
        scoped.Setup(x => x.GetExportAsync(101, 12, id, Token)).ReturnsAsync(Result<ExportRequestRecord>.Success(record));
        await using var content = new MemoryStream("fixture"u8.ToArray());
        storage.Setup(x => x.OpenScopedReadAsync(fileName, Token)).ReturnsAsync(Result<DataTableExportDownload>.Success(new(content, fileName, mediaType)));
        var status = (await new GetDataTableExportStatusQueryHandler(global.Object, _clock, scoped.Object)
            .Handle(new(id, 12) { OrganizationScope = demand }, Token)).ShouldSucceed();
        status.RequestId.Should().Be(id);
        status.Status.Should().Be("Completed");
        status.FileName.Should().Be(fileName);
        status.Error.Should().BeNull();
        status.DownloadUrl.Should().Be($"/api/organizations/101/datatable/exports/{id}/download");
        var download = (await new GetDataTableExportDownloadQueryHandler(global.Object, storage.Object, _clock, scoped.Object)
            .Handle(new(id, 12) { OrganizationScope = demand }, Token)).ShouldSucceed();
        download.FileName.Should().Be(fileName);
        download.ContentType.Should().Be(mediaType);
        download.Content.Should().BeSameAs(content);
        scoped.Verify(x => x.GetExportAsync(101, 12, id, Token), Times.Exactly(2));
        storage.Verify(x => x.OpenScopedReadAsync(fileName, Token), Times.Once);
        scoped.VerifyNoOtherCalls(); storage.VerifyNoOtherCalls(); global.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("pending", "EXPORT_NOT_READY")]
    [InlineData("failed", "EXPORT_NOT_READY")]
    [InlineData("expired", "EXPORT_NOT_FOUND")]
    [InlineData("no-expiry", "EXPORT_NOT_FOUND")]
    [InlineData("no-filename", "EXPORT_NOT_FOUND")]
    [InlineData("wrong-filename", "EXPORT_NOT_FOUND")]
    [InlineData("unsupported-format", "EXPORT_NOT_FOUND")]
    [InlineData("wrong-case", "EXPORT_NOT_FOUND")]
    public async Task ScopedExport_UnreadyExpiredOrWrongNameNeverOpensStorage(string scenario, string expectedError)
    {
        var id = Guid.NewGuid();
        var demand = new OrganizationGridDemand(101, 12);
        var global = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var scoped = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var storage = new Mock<IExportFileStorage>(MockBehavior.Strict);
        var format = scenario == "unsupported-format" ? "pdf" : "csv";
        var state = scenario switch { "pending" => "Pending", "failed" => "Failed", _ => "Completed" };
        string? fileName = scenario switch
        {
            "no-filename" => null,
            "wrong-filename" => $"LabRequests-{Guid.NewGuid():N}.{format}",
            "wrong-case" => $"LabRequests-{id:N}.CSV",
            _ => $"LabRequests-{id:N}.{format}"
        };
        DateTime? expiry = scenario switch { "expired" => _clock.GetUtcNow().UtcDateTime.AddHours(-1), "no-expiry" => null, _ => _clock.GetUtcNow().UtcDateTime.AddHours(1) };
        var record = Record(id, state) with { Format = format, FileName = fileName, ExpiresAt = expiry,
            ErrorMessage = state == "Failed" ? "fixture export failed" : null };
        scoped.Setup(x => x.GetExportAsync(101, 12, id, Token)).ReturnsAsync(Result<ExportRequestRecord>.Success(record));
        var status = (await new GetDataTableExportStatusQueryHandler(global.Object, _clock, scoped.Object)
            .Handle(new(id, 12) { OrganizationScope = demand }, Token)).ShouldSucceed();
        status.RequestId.Should().Be(id);
        status.Status.Should().Be(state);
        status.FileName.Should().Be(fileName);
        status.Error.Should().Be(record.ErrorMessage);
        status.DownloadUrl.Should().BeNull();
        (await new GetDataTableExportDownloadQueryHandler(global.Object, storage.Object, _clock, scoped.Object)
            .Handle(new(id, 12) { OrganizationScope = demand }, Token)).ShouldFail().Error.Code.Should().Be(expectedError);
        scoped.Verify(x => x.GetExportAsync(101, 12, id, Token), Times.Exactly(2));
        scoped.VerifyNoOtherCalls(); storage.VerifyNoOtherCalls(); global.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ScopedExport_RepositoryForbiddenIsPreservedWithoutGlobalFallback()
    {
        var id = Guid.NewGuid();
        var demand = new OrganizationGridDemand(101, 12);
        var global = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var scoped = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var storage = new Mock<IExportFileStorage>(MockBehavior.Strict);
        scoped.Setup(x => x.GetExportAsync(101, 12, id, Token)).ReturnsAsync(Result<ExportRequestRecord>.Failure(LabRequestGridErrors.Forbidden()));
        (await new GetDataTableExportStatusQueryHandler(global.Object, _clock, scoped.Object)
            .Handle(new(id, 12) { OrganizationScope = demand }, Token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await new GetDataTableExportDownloadQueryHandler(global.Object, storage.Object, _clock, scoped.Object)
            .Handle(new(id, 12) { OrganizationScope = demand }, Token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        scoped.Verify(x => x.GetExportAsync(101, 12, id, Token), Times.Exactly(2));
        scoped.VerifyNoOtherCalls(); storage.VerifyNoOtherCalls(); global.VerifyNoOtherCalls();
    }
}
