using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Abstractions.Errors;
using ResulTus;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.Documents.Infrastructure.Persistence;
using Moq;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class DocumentRepositoryFailureTests
{
    [Fact]
    public async Task DatabaseOutageFailsClosedForEveryMetadataAndRecoveryOperation()
    {
        var connectionFactory = new Mock<IDbConnectionFactory>();
        connectionFactory.Setup(x => x.CreateConnection()).Throws(new InvalidOperationException("Disposable failure fixture"));
        var files = new Mock<IPrivateDocumentFileStore>();
        files.SetupGet(x => x.ScopeId).Returns(Result<Guid>.Success(Guid.NewGuid()));
        var repository = new DocumentRepository(connectionFactory.Object, files.Object, NullLogger<DocumentRepository>.Instance);
        var token = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid();

        Assert.True((await repository.ReserveAsync(1, 2, id, "fixture.pdf", DocumentFilePolicy.Pdf, token)).IsFailure);
        Assert.True((await repository.CompleteAsync(1, 2, id, new StoredDocumentFile(5, new byte[32]), token)).IsFailure);
        Assert.True((await repository.FindAsync(1, 2, id, token)).IsFailure);
        Assert.True((await repository.MarkDeletedAsync(1, 2, id, token)).IsFailure);
        Assert.True((await repository.ClaimCleanupAsync(token)).IsFailure);
        Assert.True((await repository.ForgetAsync(id, token)).IsFailure);
        Assert.True((await repository.ExistsAsync(id, token)).IsFailure);
        connectionFactory.Verify(x => x.CreateConnection(), Times.Exactly(7));
    }

    [Fact]
    public async Task InvalidStorageRootDoesNotIssueScopedDatabaseOperation()
    {
        var connectionFactory = new Mock<IDbConnectionFactory>(MockBehavior.Strict);
        var files = new Mock<IPrivateDocumentFileStore>();
        files.SetupGet(x => x.ScopeId).Returns(Result<Guid>.Failure(DocumentFileErrors.StorageFailed()));
        var repository = new DocumentRepository(connectionFactory.Object, files.Object, NullLogger<DocumentRepository>.Instance);
        Assert.True((await repository.ClaimCleanupAsync(TestContext.Current.CancellationToken)).IsFailure);
        Assert.Empty(connectionFactory.Invocations);
    }
}
