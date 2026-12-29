using Arquitectura.Tests.Persistence;
using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Abstractions.Errors;
using ResulTus;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.Documents.Infrastructure.Persistence;
using Modules.Documents.Persistence;
using Moq;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class DocumentRepositoryFailureTests
{
    [Fact]
    public async Task DatabaseOutageFailsClosedForEveryMetadataAndRecoveryOperation()
    {
        var connectionFactory = new Mock<IDbConnectionFactory>();
        var failure = new InvalidOperationException("Disposable failure fixture");
        connectionFactory.Setup(x => x.CreateConnection()).Throws(failure);
        var files = new Mock<IPrivateDocumentFileStore>();
        files.SetupGet(x => x.ScopeId).Returns(Result<Guid>.Success(Guid.NewGuid()));
        var logger = new RecordingLogger<DocumentRepository>();
        var repository = new DocumentRepository(connectionFactory.Object, files.Object, logger);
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
        Assert.Equal(7, logger.Entries.Count);
        Assert.All(logger.Entries, entry =>
        {
            Assert.Equal(LogLevel.Error, entry.Level);
            Assert.Same(failure, entry.Exception);
        });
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

    private const long Organization = 9007199254740993;
    private const int Owner = 27;

    [Fact]
    public async Task MetadataOperationsBindExactStoredProceduresAndStorageScope()
    {
        var token = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid();
        var hash = new byte[32];
        var expires = new DateTimeOffset(2040, 3, 1, 0, 0, 0, TimeSpan.Zero);

        using (var fixture = new DocumentSqlFixture([("Code", typeof(int))], [1]))
        {
            var result = await fixture.Documents.ReserveAsync(Organization, Owner, id, "fixture.pdf", DocumentFilePolicy.Pdf, token);
            Assert.True(result.TryGetValue(out var reservation));
            Assert.Equal(DocumentReservation.Reserved, reservation);
            fixture.CheckDocument("Reserve", true, ("OrganizationId", Organization), ("OwnerUserId", Owner),
                ("Id", id), ("FileName", "fixture.pdf"), ("ContentType", DocumentFilePolicy.Pdf));
        }

        using (var fixture = new DocumentSqlFixture(RecordColumns, [id, "fixture.pdf", DocumentFilePolicy.Pdf, 5L, hash, expires]))
        {
            var result = await fixture.Documents.CompleteAsync(Organization, Owner, id, new StoredDocumentFile(5, hash), token);
            Assert.True(result.TryGetValue(out var record));
            Assert.NotNull(record);
            Assert.Equal(id, record.Id);
            Assert.Equal(5L, record.SizeBytes);
            Assert.Equal(hash, record.Sha256);
            fixture.CheckDocument("Complete", true, ("OrganizationId", Organization), ("OwnerUserId", Owner),
                ("Id", id), ("SizeBytes", 5L), ("Sha256", hash));
        }

        using (var fixture = new DocumentSqlFixture([("Done", typeof(bool))], [true]))
        {
            var result = await fixture.Documents.MarkDeletedAsync(Organization, Owner, id, token);
            Assert.True(result.TryGetValue(out var done));
            Assert.True(done);
            fixture.CheckDocument("MarkDeleted", true, ("OrganizationId", Organization), ("OwnerUserId", Owner), ("Id", id));
        }

        using (var fixture = new DocumentSqlFixture([("Id", typeof(Guid))], [id]))
        {
            var result = await fixture.Documents.ClaimCleanupAsync(token);
            Assert.True(result.TryGetValue(out var ids));
            Assert.NotNull(ids);
            Assert.Equal(id, Assert.Single(ids));
            fixture.CheckDocument("ClaimCleanup", true);
        }

        using (var fixture = new DocumentSqlFixture([("Done", typeof(bool))], [true]))
        {
            var result = await fixture.Documents.ForgetAsync(id, token);
            Assert.True(result.TryGetValue(out var done));
            Assert.True(done);
            fixture.CheckDocument("Forget", true, ("Id", id));
        }

        using (var fixture = new DocumentSqlFixture([("Exists", typeof(bool))], [false]))
        {
            var result = await fixture.Documents.ExistsAsync(id, token);
            Assert.True(result.TryGetValue(out var exists));
            Assert.False(exists);
            fixture.CheckDocument("Exists", false, ("Id", id));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task FindAcceptsExactlyOneScopedMetadataRow(int count)
    {
        var id = Guid.NewGuid();
        var hash = new byte[32];
        var expires = new DateTimeOffset(2040, 3, 1, 0, 0, 0, TimeSpan.Zero);
        object[] row = [id, "fixture.pdf", DocumentFilePolicy.Pdf, 5L, hash, expires];
        using var fixture = new DocumentSqlFixture(RecordColumns, Enumerable.Repeat(row, count).ToArray());
        var result = await fixture.Documents.FindAsync(Organization, Owner, id, TestContext.Current.CancellationToken);

        fixture.CheckDocument("Find", true, ("OrganizationId", Organization), ("OwnerUserId", Owner), ("Id", id));
        if (count == 1)
        {
            Assert.True(result.TryGetValue(out var record));
            Assert.NotNull(record);
            Assert.Equal(id, record.Id);
            Assert.Equal("fixture.pdf", record.FileName);
            Assert.Equal(DocumentFilePolicy.Pdf, record.ContentType);
            Assert.Equal(5L, record.SizeBytes);
            Assert.Equal(hash, record.Sha256);
            Assert.Equal(expires, record.ExpiresAt);
        }
        else
        {
            Assert.True(result.TryGetError(out var error));
            Assert.Equal("DOCUMENT_NOT_AVAILABLE", error.Code);
        }
    }

    private static readonly (string Name, Type Type)[] RecordColumns =
        [("Id", typeof(Guid)), ("FileName", typeof(string)), ("ContentType", typeof(string)),
         ("SizeBytes", typeof(long)), ("Sha256", typeof(byte[])), ("ExpiresAt", typeof(DateTimeOffset))];
}
