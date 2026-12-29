using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.DataTable.Errors;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using Moq;
using ResulTus;
using Xunit;
using static Arquitectura.Tests.Modules.LabRequestScopedExportTests;

namespace Arquitectura.Tests.Modules;

public sealed class LabRequestScopedExportWorkerContractTests
{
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

}
