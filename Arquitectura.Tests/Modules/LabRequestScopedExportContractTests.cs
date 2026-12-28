using FluentAssertions;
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
        var status=new GetDataTableExportStatusQueryHandler(global.Object,scoped.Object);
        var download=new GetDataTableExportDownloadQueryHandler(global.Object,storage.Object,scoped.Object);
        (await status.Handle(new(id,13){OrganizationScope=demand},Token)).ShouldFail();
        (await download.Handle(new(id,13){OrganizationScope=demand},Token)).ShouldFail();
        scoped.Setup(x=>x.GetExportAsync(101,12,id,Token)).ReturnsAsync(Result<ExportRequestRecord>.Success(Record(id)));
        (await status.Handle(new(id,12){OrganizationScope=demand},Token)).ShouldSucceed().DownloadUrl.Should().BeNull();
        (await download.Handle(new(id,12){OrganizationScope=demand},Token)).ShouldFail();
        scoped.Setup(x=>x.GetExportAsync(101,12,id,Token)).ReturnsAsync(Result<ExportRequestRecord>.Success(Record(id,"Completed") with
            {FileName="wrong-file.csv",ExpiresAt=DateTime.UtcNow.AddHours(1)}));
        (await download.Handle(new(id,12){OrganizationScope=demand},Token)).ShouldFail();
        storage.VerifyNoOtherCalls();global.VerifyNoOtherCalls();
    }
}
