using Arquitectura.Tests.Persistence;
using FluentAssertions;
using Moq;
using Modules.DataTable.Errors;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using Xunit;
using static Arquitectura.Tests.Modules.DataTableExportTests;

namespace Arquitectura.Tests.Modules;

public sealed class DataTableExportWorkerContractTests
{
    [Fact]
    public async Task ExportJob_RepositoryLookupFailure_IsObservable()
    {
        var requestId = Guid.NewGuid();
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Failure(DataTableErrors.ExportError()));
        var job = new DataTableExportJob(repository.Object, Mock.Of<IGridDataProviderRegistry>(),
            Mock.Of<IExportFileStorage>(), new RecordingLogger<DataTableExportJob>());
        await FluentActions.Awaiting(() => job.ExecuteAsync(requestId, 7, Token))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task ExportJob_DuplicateDispatch_DoesNotOpenStorageOrProvider()
    {
        var requestId = Guid.NewGuid();
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId, status: "Processing")));
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(false));
        var registry = new Mock<IGridDataProviderRegistry>();
        var storage = new Mock<IExportFileStorage>();
        var job = new DataTableExportJob(repository.Object, registry.Object, storage.Object,
            new RecordingLogger<DataTableExportJob>());

        await job.ExecuteAsync(requestId, 7, Token);

        registry.VerifyNoOtherCalls();
        storage.VerifyNoOtherCalls();
    }
}
