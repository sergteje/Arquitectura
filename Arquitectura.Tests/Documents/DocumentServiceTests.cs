using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Documents.Contracts;
using Modules.Documents.Features;
using Modules.Documents.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class DocumentServiceTests
{
    private readonly Mock<ICurrentUser> _current = new();
    private readonly Mock<IOrganizationPermissionAccess> _permissions = new(MockBehavior.Strict);
    private readonly Mock<IDocumentRepository> _repository = new(MockBehavior.Strict);
    private readonly Mock<IPrivateDocumentFileStore> _files = new(MockBehavior.Strict);
    private readonly Guid _id = Guid.NewGuid();
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private DocumentService Service => new(_current.Object, _permissions.Object, _repository.Object, _files.Object);

    public DocumentServiceTests()
    {
        _current.SetupGet(x => x.IsAuthenticated).Returns(true);
        _current.SetupGet(x => x.UserId).Returns(7);
    }

    [Fact]
    public async Task Upload_RejectsInvalidMetadataWithoutTouchingPersistence()
    {
        using var content = new MemoryStream([1]);
        var result = await Service.UploadAsync(1, "../abc.pdf", DocumentFilePolicy.Pdf, 1, content, Token);
        Assert.True(result.IsFailure);
        result = await Service.UploadAsync(1, "abc.pdf", DocumentFilePolicy.Pdf, DocumentFilePolicy.MaxBytes + 1, content, Token);
        Assert.True(result.IsFailure);
        _repository.VerifyNoOtherCalls();
        _files.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Upload_ZeroDeclaredLengthFailsBeforePermissionOrReservation()
    {
        using var content = new MemoryStream([1]);
        var result = await Service.UploadAsync(1, "abc.pdf", DocumentFilePolicy.Pdf, 0, content, Token);

        Assert.True(result.TryGetError(out var error));
        Assert.Equal("DOCUMENT_INVALID", error.Code);
        Assert.Empty(_permissions.Invocations);
        Assert.Empty(_repository.Invocations);
        Assert.Empty(_files.Invocations);
        Assert.Equal(0, content.Position);
    }

    [Fact]
    public async Task Upload_MaxDeclaredLengthReachesReservationWithoutOpeningStorage()
    {
        Allow(OrganizationPermissionCodes.WriteDocuments);
        using var content = new MemoryStream([1]);
        _repository.Setup(x => x.ReserveAsync(1, 7, It.IsAny<Guid>(), "abc.pdf", DocumentFilePolicy.Pdf, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DocumentReservation>.Success(DocumentReservation.NotAvailable));

        var result = await Service.UploadAsync(1, "abc.pdf", DocumentFilePolicy.Pdf, DocumentFilePolicy.MaxBytes, content, Token);

        Assert.True(result.TryGetError(out var error));
        Assert.Equal("DOCUMENT_NOT_AVAILABLE", error.Code);
        _permissions.Verify(x => x.RequireAsync(1, OrganizationPermissionCodes.WriteDocuments, Token), Times.Once);
        _repository.Verify(x => x.ReserveAsync(1, 7, It.IsAny<Guid>(), "abc.pdf", DocumentFilePolicy.Pdf, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Empty(_files.Invocations);
        Assert.Equal(0, content.Position);
    }

    [Fact]
    public async Task Upload_RequiresCurrentActorAndPermissionBeforeReservation()
    {
        using var content = new MemoryStream([1]);
        _current.SetupGet(x => x.IsAuthenticated).Returns(false);
        var anonymous = await Service.UploadAsync(1, "abc.pdf", DocumentFilePolicy.Pdf, 1, content, Token);
        Assert.True(anonymous.IsFailure);

        _current.SetupGet(x => x.IsAuthenticated).Returns(true);
        _permissions.Setup(x => x.RequireAsync(1, OrganizationPermissionCodes.WriteDocuments, Token))
            .ReturnsAsync(Result<long>.Failure(CommonErrors.AuthRequired()));
        var denied = await Service.UploadAsync(1, "abc.pdf", DocumentFilePolicy.Pdf, 1, content, Token);
        Assert.True(denied.IsFailure);
        Assert.Empty(_repository.Invocations);
        Assert.Empty(_files.Invocations);
    }

    [Theory]
    [InlineData(DocumentReservation.NotAvailable, "DOCUMENT_NOT_AVAILABLE")]
    [InlineData(DocumentReservation.QuotaExceeded, "DOCUMENT_QUOTA")]
    public async Task Upload_FailedReservationDoesNotTouchDisk(DocumentReservation reservation, string expectedCode)
    {
        Allow(OrganizationPermissionCodes.WriteDocuments);
        using var content = new MemoryStream([1]);
        _repository.Setup(x => x.ReserveAsync(1, 7, It.IsAny<Guid>(), "abc.pdf", DocumentFilePolicy.Pdf, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DocumentReservation>.Success(reservation));

        var result = await Service.UploadAsync(1, "abc.pdf", DocumentFilePolicy.Pdf, 1, content, Token);
        Assert.True(result.IsFailure);
        Assert.True(result.TryGetError(out var error));
        Assert.Equal(expectedCode, error.Code);
        Assert.Empty(_files.Invocations);
    }

    [Fact]
    public async Task Upload_PublishesOnlyAfterReservationAndReturnsReadyMetadata()
    {
        Allow(OrganizationPermissionCodes.WriteDocuments);
        using var content = new MemoryStream([1]);
        var hash = new byte[32];
        var order = new List<string>();
        Guid generated = default;

        _repository.Setup(x => x.ReserveAsync(1, 7, It.IsAny<Guid>(), "abc.pdf", DocumentFilePolicy.Pdf, It.IsAny<CancellationToken>()))
            .Callback<long, int, Guid, string, string, CancellationToken>((_, _, id, _, _, _) =>
            { generated = id; order.Add("reserve"); })
            .ReturnsAsync(Result<DocumentReservation>.Success(DocumentReservation.Reserved));
        _files.Setup(x => x.PublishAsync(It.IsAny<Guid>(), DocumentFilePolicy.Pdf, content, It.IsAny<CancellationToken>()))
            .Callback<Guid, string, Stream, CancellationToken>((id, _, _, _) =>
            { Assert.Equal(generated, id); order.Add("publish"); })
            .ReturnsAsync(Result<StoredDocumentFile>.Success(new(1, hash)));
        _repository.Setup(x => x.CompleteAsync(1, 7, It.IsAny<Guid>(), It.IsAny<StoredDocumentFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((long _, int _, Guid id, StoredDocumentFile file, CancellationToken _) =>
            {
                Assert.Equal(generated, id);
                Assert.Equal(hash, file.Sha256);
                order.Add("complete");
                return Result<DocumentRecord>.Success(Record(id));
            });

        var result = await Service.UploadAsync(1, "abc.pdf", DocumentFilePolicy.Pdf, 1, content, Token);
        Assert.True(result.TryGetValue(out var dto));
        Assert.NotNull(dto);
        Assert.Equal(generated, dto.Id);
        Assert.NotEqual(Guid.Empty, generated);
        Assert.Equal(new[] { "reserve", "publish", "complete" }, order);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Upload_FileFailureCannotCompletePendingReservation(bool invalidContent)
    {
        Allow(OrganizationPermissionCodes.WriteDocuments);
        using var content = new MemoryStream([1]);
        _repository.Setup(x => x.ReserveAsync(1, 7, It.IsAny<Guid>(), "abc.pdf", DocumentFilePolicy.Pdf, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DocumentReservation>.Success(DocumentReservation.Reserved));
        _files.Setup(x => x.PublishAsync(It.IsAny<Guid>(), DocumentFilePolicy.Pdf, content, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StoredDocumentFile>.Failure(invalidContent ? DocumentFileErrors.Invalid() : DocumentFileErrors.StorageFailed()));
        Assert.True((await Service.UploadAsync(1, "abc.pdf", DocumentFilePolicy.Pdf, 1, content, Token)).IsFailure);
        _repository.Verify(x => x.CompleteAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<Guid>(), It.IsAny<StoredDocumentFile>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Upload_AmbiguousCompletionDoesNotDeletePossiblyCommittedFile()
    {
        Allow(OrganizationPermissionCodes.WriteDocuments);
        using var content = new MemoryStream([1]);
        _repository.Setup(x => x.ReserveAsync(1, 7, It.IsAny<Guid>(), "abc.pdf", DocumentFilePolicy.Pdf, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DocumentReservation>.Success(DocumentReservation.Reserved));
        _files.Setup(x => x.PublishAsync(It.IsAny<Guid>(), DocumentFilePolicy.Pdf, content, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StoredDocumentFile>.Success(new(1, new byte[32])));
        _repository.Setup(x => x.CompleteAsync(1, 7, It.IsAny<Guid>(), It.IsAny<StoredDocumentFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DocumentRecord>.Failure(CommonErrors.DatabaseUnavailable()));

        Assert.True((await Service.UploadAsync(1, "abc.pdf", DocumentFilePolicy.Pdf, 1, content, Token)).IsFailure);
        _files.Verify(x => x.Delete(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task StatusAndDownload_RequireScopedRecordBeforeOpeningFiles()
    {
        Allow(OrganizationPermissionCodes.ReadDocuments);
        _repository.Setup(x => x.FindAsync(1, 7, _id, Token)).ReturnsAsync(Result<DocumentRecord>.Failure(DocumentFileErrors.NotAvailable()));
        Assert.True((await Service.StatusAsync(1, _id, Token)).IsFailure);
        Assert.True((await Service.OpenAsync(1, _id, Token)).IsFailure);
        Assert.Empty(_files.Invocations);

        var stored = Record(_id);
        _repository.Setup(x => x.FindAsync(1, 7, _id, Token)).ReturnsAsync(Result<DocumentRecord>.Success(stored));
        _files.Setup(x => x.OpenVerifiedAsync(_id, 1, stored.Sha256, Token)).ReturnsAsync(Result<Stream>.Success(new MemoryStream([1])));
        Assert.True((await Service.StatusAsync(1, _id, Token)).TryGetValue(out var status));
        Assert.NotNull(status);
        Assert.Equal(_id, status.Id);
        Assert.True((await Service.OpenAsync(1, _id, Token)).TryGetValue(out var download));
        Assert.NotNull(download);
        await using var opened = download.Content;
        Assert.Equal("abc.pdf", download.FileName);
        Assert.Equal(1, download.SizeBytes);
        Assert.Equal(Convert.ToHexString(stored.Sha256), download.Sha256Hex);
        Assert.Equal(stored.ExpiresAt, download.ExpiresAt);

        _files.Setup(x => x.OpenVerifiedAsync(_id, 1, stored.Sha256, Token)).ReturnsAsync(Result<Stream>.Failure(DocumentFileErrors.NotAvailable()));
        Assert.True((await Service.OpenAsync(1, _id, Token)).IsFailure);
    }

    [Fact]
    public async Task Delete_RequiresSeparatePermissionAndOnlyMarksLogicalDeletion()
    {
        _permissions.Setup(x => x.RequireAsync(1, OrganizationPermissionCodes.DeleteDocuments, Token))
            .ReturnsAsync(Result<long>.Failure(CommonErrors.AuthRequired()));
        Assert.True((await Service.DeleteAsync(1, _id, Token)).IsFailure);
        Assert.Empty(_repository.Invocations);

        Allow(OrganizationPermissionCodes.DeleteDocuments);
        _repository.Setup(x => x.MarkDeletedAsync(1, 7, _id, Token)).ReturnsAsync(Result<bool>.Success(false));
        Assert.True((await Service.DeleteAsync(1, _id, Token)).IsFailure);
        _repository.Setup(x => x.MarkDeletedAsync(1, 7, _id, Token)).ReturnsAsync(Result<bool>.Success(true));
        Assert.True((await Service.DeleteAsync(1, _id, Token)).IsSuccess);
        Assert.Empty(_files.Invocations);
    }

    private void Allow(string permission) =>
        _permissions.Setup(x => x.RequireAsync(1, permission, Token)).ReturnsAsync(Result<long>.Success(1));

    private static DocumentRecord Record(Guid id) =>
        new(id, "abc.pdf", DocumentFilePolicy.Pdf, 1, new byte[32], DateTimeOffset.UtcNow.AddDays(1));
}
