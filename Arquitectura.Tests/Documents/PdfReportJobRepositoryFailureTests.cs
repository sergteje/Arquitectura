using Arquitectura.Tests.Persistence;
using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Persistence;
using Microsoft.Extensions.Logging;
using Modules.Documents.Infrastructure.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class PdfReportJobRepositoryFailureTests
{
    [Fact]
    public async Task DatabaseOutageFailsClosedForEveryReportJobOperation()
    {
        var connectionFactory = new Mock<IDbConnectionFactory>();
        var failure = new InvalidOperationException("Disposable database outage");
        connectionFactory.Setup(x => x.CreateConnection()).Throws(failure);
        var files = new Mock<IPrivateDocumentFileStore>();
        files.SetupGet(x => x.ScopeId).Returns(Result<Guid>.Success(Guid.NewGuid()));
        var logger = new RecordingLogger<PdfReportJobRepository>();
        var repository = new PdfReportJobRepository(connectionFactory.Object, files.Object, logger);
        var token = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid();
        Assert.True((await repository.CreateAsync(1, 7, 9, id, "es-ES", token)).IsFailure);
        Assert.True((await repository.FindAsync(1, 7, id, token)).IsFailure);
        Assert.True((await repository.CancelAsync(1, 7, id, token)).IsFailure);
        Assert.True((await repository.ClaimDispatchAsync(token)).IsFailure);
        Assert.True((await repository.ClaimAsync(id, Guid.NewGuid(), Guid.NewGuid(), token)).IsFailure);
        Assert.True((await repository.CompleteAsync(id, Guid.NewGuid(), Guid.NewGuid(), new(10, new byte[32]), token)).IsFailure);
        Assert.True((await repository.ResolveFailureAsync(id, Guid.NewGuid(), false, "PDF_JOB_FAILED", token)).IsFailure);
        connectionFactory.Verify(x => x.CreateConnection(), Times.Exactly(7));
        Assert.Equal(7, logger.Entries.Count);
        Assert.All(logger.Entries, entry =>
        {
            Assert.Equal(LogLevel.Error, entry.Level);
            Assert.Same(failure, entry.Exception);
        });
    }
}
