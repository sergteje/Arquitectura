using BuildingBlocks.Abstractions.Pagination;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabRequestScopedExportTests
{
    private static CancellationToken Token=>TestContext.Current.CancellationToken;
    private static readonly LabRequestGridAccess Scope=new(101,12,LabRequestGridAccessMask.OwnRows);
    private static readonly DataTableDefinitionDto Definition=new("LabRequests","Requests",null,1,1,100,"comfortable",
        new(true,true,true,true,true,true,true),[new("Id","ID",null,"string",null,null,true,1,null,null,null,null,true,true,false,true,true,true,true,null,["equals","in"],null,null)]);

    private static ExportRequestRecord Record(Guid id,string status="Pending") =>
        new(id,"LabRequests",status,"[]",null,"[]",1,1,true,null,null,null,null,null,DateTime.UtcNow,null,null,"csv",101,1,12);

    [Fact]
    public async Task PrivateStorageUsesDeterministicNameAndNoGlobalReadOrUnsafePath()
    {
        var path=Path.Combine(Path.GetTempPath(),"scoped-export-"+Guid.NewGuid().ToString("N"));
        var storage=Storage(path);
        var name=$"LabRequests-{Guid.NewGuid():N}.csv";
        try
        {
            storage.FindPublished(name).Should().BeNull();
            (await storage.OpenScopedReadAsync("../"+name,Token)).ShouldFail();
            (await storage.OpenScopedReadAsync(name,Token)).ShouldFail();
            var write=(await storage.OpenWriteAsync(name,Token)).ShouldSucceed();
            string reference;
            await using(write)
            {
                await write.Content.WriteAsync("private"u8.ToArray(),Token);
                reference=(await write.CompleteAsync(Token)).ShouldSucceed();
            }
            Path.GetDirectoryName(reference).Should().Be(Path.Combine(path,"scoped"));
            if(!OperatingSystem.IsWindows())
            {
                File.GetUnixFileMode(Path.GetDirectoryName(reference)!).Should().Be(UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
                File.GetUnixFileMode(reference).Should().Be(UnixFileMode.UserRead|UnixFileMode.UserWrite);
            }
            storage.FindPublished(name).Should().Be(reference);
            (await storage.OpenReadAsync(reference,name,Token)).ShouldFail();
            var download=(await storage.OpenScopedReadAsync(name,Token)).ShouldSucceed();
            await using(download.Content)
            using(var reader=new StreamReader(download.Content)) (await reader.ReadToEndAsync(Token)).Should().Be("private");
            File.SetLastWriteTimeUtc(reference,DateTime.UtcNow.AddDays(-2));
            storage.CleanupExpiredFiles(DateTime.UtcNow);
            File.Exists(reference).Should().BeFalse();
            (await storage.DiscardScopedPublishedAsync(name,Token)).IsSuccess.Should().BeTrue();
            (await storage.DiscardScopedPublishedAsync("../"+name,Token)).ShouldFail();
            if(!OperatingSystem.IsWindows())
            {
                // Refuse incorrectly shared directory permissions rather than silently writing sensitive bytes there.
                File.SetUnixFileMode(Path.Combine(path,"scoped"),UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute|UnixFileMode.GroupRead);
                (await storage.OpenWriteAsync(name,Token)).ShouldFail();
                storage.FindPublished(name).Should().BeNull();
                (await storage.OpenScopedReadAsync(name,Token)).ShouldFail();
            }
        }
        finally{if(Directory.Exists(path))Directory.Delete(path,true);}
    }

    [Theory]
    [InlineData(false,false,false)]
    [InlineData(true,false,false)]
    [InlineData(false,true,false)]
    [InlineData(false,false,true)]
    public async Task DurableScopedWorkerChecksRequiredMaskBeforeEveryPageAndCompletion(bool revokedAtStart,bool revokedBeforeCommit,bool atomicRevocation)
    {
        var id=Guid.NewGuid();var record=Record(id);
        var global=new Mock<IDataTableRepository>(MockBehavior.Strict);
        global.Setup(x=>x.GetExportRequestAsync(12,id,It.IsAny<CancellationToken>())).ReturnsAsync(Result<ExportRequestRecord>.Failure(DataTableErrors.ExportNotFound()));
        global.Setup(x=>x.ClaimExportRequestAsync(12,id,It.IsAny<Guid>(),It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Success(true));
        global.Setup(x=>x.CompleteExportRequestAsync(id,It.IsAny<Guid>(),It.IsAny<string>(),It.IsAny<string?>(),It.IsAny<string?>(),It.IsAny<string?>(),It.IsAny<CancellationToken>())).ReturnsAsync(atomicRevocation?Result.Failure(LabRequestGridErrors.Forbidden()):Result.Success());
        var scoped=new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        scoped.Setup(x=>x.ResolveWorkerExportAsync(12,id,It.IsAny<CancellationToken>())).ReturnsAsync(Result<ExportRequestRecord>.Success(record));
        var reads=0;
        scoped.Setup(x=>x.GetDefinitionAsync(101,12,Scope.Required,It.IsAny<CancellationToken>())).ReturnsAsync(() =>
            ++reads==1&&revokedAtStart || reads==2&&revokedBeforeCommit
                ? Result<LabRequestGridDefinition>.Failure(LabRequestGridErrors.Forbidden())
                : Result<LabRequestGridDefinition>.Success(new(Scope,Definition)));
        var provider=new Mock<ILabRequestGridProvider>(MockBehavior.Strict);
        provider.Setup(x=>x.ExecuteAsync(Scope,It.IsAny<DataTableQueryRequestDto>(),Definition,It.IsAny<CancellationToken>()))
            .ReturnsAsync((LabRequestGridAccess _,DataTableQueryRequestDto page,DataTableDefinitionDto _,CancellationToken _) =>
                Result<PaginatedResponse<Dictionary<string,object>>>.Success(PaginatedResponse<Dictionary<string,object>>.Create([new(){["Id"]="9007199254740993"}],page.Page,page.PageSize,1)));
        var path=Path.Combine(Path.GetTempPath(),"scoped-worker-"+Guid.NewGuid().ToString("N"));
        var storage=Storage(path);
        var registry=new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var job=new DataTableExportJob(global.Object,registry.Object,storage,NullLogger<DataTableExportJob>.Instance,scoped.Object,provider.Object);
        try
        {
            await job.ExecuteAsync(id,12,Token);
            var expected=revokedAtStart||revokedBeforeCommit?"Failed":"Completed";
            global.Verify(x=>x.CompleteExportRequestAsync(id,It.IsAny<Guid>(),expected,It.IsAny<string?>(),It.IsAny<string?>(),It.IsAny<string?>(),It.IsAny<CancellationToken>()),Times.Once);
            provider.Verify(x=>x.ExecuteAsync(Scope,It.IsAny<DataTableQueryRequestDto>(),Definition,It.IsAny<CancellationToken>()),revokedAtStart?Times.Never():Times.Once());
            registry.VerifyNoOtherCalls();
            var published=storage.FindPublished($"LabRequests-{id:N}.csv");
            (published is not null).Should().Be(expected=="Completed"&&!atomicRevocation);
        }
        finally{if(Directory.Exists(path))Directory.Delete(path,true);}
    }

    [Theory]
    [InlineData("global-success", false, false)]
    [InlineData("global-error", false, true)]
    [InlineData("scoped-success", true, false)]
    [InlineData("scoped-missing", true, false)]
    [InlineData("scoped-error", true, true)]
    public async Task WorkerLookupRecoveryPreservesEligibilityAndTerminalOutcome(string scenario, bool shouldResolve, bool shouldThrow)
    {
        var id = Guid.NewGuid();
        var global = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var scoped = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var storage = new Mock<IExportFileStorage>(MockBehavior.Strict);
        var primary = scenario switch
        {
            "global-success" => Result<ExportRequestRecord>.Success(Record(id, "Completed") with { OrganizationId = null }),
            "global-error" => Result<ExportRequestRecord>.Failure(DataTableErrors.DataError()),
            _ => Result<ExportRequestRecord>.Failure(DataTableErrors.ExportNotFound())
        };
        global.Setup(x => x.GetExportRequestAsync(12, id, Token)).ReturnsAsync(primary);
        if (shouldResolve)
        {
            var alternative = scenario switch
            {
                "scoped-success" => Result<ExportRequestRecord>.Success(Record(id, "Completed")),
                "scoped-missing" => Result<ExportRequestRecord>.Failure(DataTableErrors.ExportNotFound()),
                _ => Result<ExportRequestRecord>.Failure(DataTableErrors.DataError())
            };
            scoped.Setup(x => x.ResolveWorkerExportAsync(12, id, Token)).ReturnsAsync(alternative);
        }

        var job = new DataTableExportJob(global.Object, registry.Object, storage.Object,
            NullLogger<DataTableExportJob>.Instance, scoped.Object);
        Func<Task> execute = () => job.ExecuteAsync(id, 12, Token);
        if (shouldThrow)
            await execute.Should().ThrowAsync<InvalidOperationException>().WithMessage("Export request lookup failed.");
        else
            await execute();

        global.Verify(x => x.GetExportRequestAsync(12, id, Token), Times.Once);
        scoped.Verify(x => x.ResolveWorkerExportAsync(12, id, Token), shouldResolve ? Times.Once() : Times.Never());
        global.VerifyNoOtherCalls();
        scoped.VerifyNoOtherCalls();
        registry.VerifyNoOtherCalls();
        storage.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WorkerLookupObservesOriginalTokenWithoutAddingCancellationBeforeRecovery(bool missing)
    {
        var id = Guid.NewGuid();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var global = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var scoped = new Mock<ILabRequestGridRepository>(MockBehavior.Strict);
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var storage = new Mock<IExportFileStorage>(MockBehavior.Strict);
        global.Setup(x => x.GetExportRequestAsync(12, id, caller.Token)).Returns(() =>
        {
            caller.Cancel();
            return Task.FromResult(missing
                ? Result<ExportRequestRecord>.Failure(DataTableErrors.ExportNotFound())
                : Result<ExportRequestRecord>.Success(Record(id, "Completed") with { OrganizationId = null }));
        });
        if (missing)
            scoped.Setup(x => x.ResolveWorkerExportAsync(12, id, caller.Token))
                .ThrowsAsync(new OperationCanceledException(caller.Token));

        var job = new DataTableExportJob(global.Object, registry.Object, storage.Object,
            NullLogger<DataTableExportJob>.Instance, scoped.Object);
        if (missing)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => job.ExecuteAsync(id, 12, caller.Token));
        else
            await job.ExecuteAsync(id, 12, caller.Token);

        global.Verify(x => x.GetExportRequestAsync(12, id, caller.Token), Times.Once);
        scoped.Verify(x => x.ResolveWorkerExportAsync(12, id, caller.Token), missing ? Times.Once() : Times.Never());
        global.VerifyNoOtherCalls();
        scoped.VerifyNoOtherCalls();
        registry.VerifyNoOtherCalls();
        storage.VerifyNoOtherCalls();
    }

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

    private static ExportFileStorage Storage(string directory)=>new(Options.Create(new DataTableExportOptions{OutputDirectory=directory}),NullLogger<ExportFileStorage>.Instance);
}
