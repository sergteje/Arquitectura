using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Requests;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.Documents.Infrastructure.Jobs;
using Modules.Documents.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class PdfReportJobTests
{
    static PdfReportJobTests() => QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly Mock<IPdfReportJobRepository> _repository = new(MockBehavior.Strict);
    private readonly Mock<IAuthorizedLabRequestReportReader> _reader = new(MockBehavior.Strict);
    private readonly Mock<IPrivateDocumentFileStore> _files = new(MockBehavior.Strict);
    private readonly Guid _jobId = Guid.NewGuid();
    private readonly byte[] _version = [1, 2, 3, 4, 5, 6, 7, 8];
    private Guid _executionId;
    private Guid _documentId;
    private PdfReportJob Job => new(_repository.Object, _reader.Object, _files.Object, NullLogger<PdfReportJob>.Instance);

    [Fact]
    public async Task ValidExecutionPublishesRealMultipagePdfAndCompletesFencedJob()
    {
        Claim();
        Source(Snapshot());
        byte[]? rendered = null;
        _files.Setup(x => x.PublishAsync(It.IsAny<Guid>(), DocumentFilePolicy.Pdf, It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .Returns(async (Guid id, string _, Stream stream, CancellationToken token) =>
            {
                Assert.Equal(_documentId, id);
                Assert.True(stream.CanSeek);
                var intermediate = Assert.IsType<FileStream>(stream);
                if (!OperatingSystem.IsWindows())
                    Assert.False(File.Exists(intermediate.Name)); // actual PDF bytes have no named temporary file
                Assert.Equal(0, stream.Position);
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, token);
                rendered = buffer.ToArray();
                var pdf = Encoding.Latin1.GetString(rendered);
                Assert.StartsWith("%PDF-", pdf);
                Assert.Contains("/Title (Request report)", pdf);
                Assert.True(Regex.Matches(pdf, @"/Type\s*/Page\b").Count > 1);
                return Result<StoredDocumentFile>.Success(new(rendered.Length, SHA256.HashData(rendered)));
            });
        _repository.Setup(x => x.CompleteAsync(_jobId, It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<StoredDocumentFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid execution, Guid document, StoredDocumentFile file, CancellationToken _) =>
            {
                Assert.Equal(_executionId, execution);
                Assert.Equal(_documentId, document);
                Assert.NotNull(rendered);
                Assert.Equal(rendered.Length, file.Length);
                Assert.Equal(SHA256.HashData(rendered), file.Sha256);
                return Result.Success();
            });

        Assert.True((await Job.ExecuteOnceAsync(_jobId, Token)).IsSuccess);
        _repository.Verify(x => x.ResolveFailureAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<bool>(),
            It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DuplicateClaimProducesNoReadOrFile()
    {
        _repository.Setup(x => x.ClaimAsync(_jobId, It.IsAny<Guid>(), It.IsAny<Guid>(), Token))
            .ReturnsAsync(Result<List<PdfReportExecution>>.Success([]));
        Assert.True((await Job.ExecuteOnceAsync(_jobId, Token)).IsSuccess);
        Assert.Empty(_reader.Invocations);
        Assert.Empty(_files.Invocations);
    }

    [Fact]
    public async Task SourceVersionChangedNeverStartsPublication()
    {
        Claim();
        Source(Snapshot() with { Version = "0000000000000000" });
        Failure("PDF_SOURCE_CHANGED");
        AssertFailure(await Job.ExecuteOnceAsync(_jobId, Token), "PDF_SOURCE_CHANGED");
        Assert.Empty(_files.Invocations);
    }

    [Fact]
    public async Task RevokedSourcePermissionProducesTypedJobFailure()
    {
        Claim();
        _reader.Setup(x => x.ReadAsync(7, 1, 9, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestReportSnapshot>.Failure(CommonErrors.AuthRequired()));
        var failure = CommonErrors.AuthRequired();
        Failure(failure.Code);
        AssertFailure(await Job.ExecuteOnceAsync(_jobId, Token), failure.Code);
        Assert.Empty(_files.Invocations);
    }

    [Fact]
    public async Task InvalidReportContentNeverStartsPublication()
    {
        Claim();
        Source(Snapshot() with { Subject = "\0" });
        Failure("PDF_REPORT_INVALID");
        AssertFailure(await Job.ExecuteOnceAsync(_jobId, Token), "PDF_REPORT_INVALID");
        Assert.Empty(_files.Invocations);
    }

    [Fact]
    public async Task FileResultFailureNeverCompletesJob()
    {
        Claim();
        Source(Snapshot());
        _files.Setup(x => x.PublishAsync(It.IsAny<Guid>(), DocumentFilePolicy.Pdf, It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StoredDocumentFile>.Failure(DocumentFileErrors.StorageFailed()));
        Failure("DOCUMENT_STORAGE_FAILED");
        AssertFailure(await Job.ExecuteOnceAsync(_jobId, Token), "DOCUMENT_STORAGE_FAILED");
        _repository.Verify(x => x.CompleteAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<StoredDocumentFile>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AmbiguousCompletionDoesNotOverwritePossibleReadyJob()
    {
        Claim();
        Source(Snapshot());
        _files.Setup(x => x.PublishAsync(It.IsAny<Guid>(), DocumentFilePolicy.Pdf, It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StoredDocumentFile>.Success(new(10, new byte[32])));
        _repository.Setup(x => x.CompleteAsync(_jobId, It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<StoredDocumentFile>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure(CommonErrors.DatabaseUnavailable()));
        AssertFailure(await Job.ExecuteOnceAsync(_jobId, Token), "DATABASE_UNAVAILABLE");
        _repository.Verify(x => x.ResolveFailureAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<bool>(),
            It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WorkerShutdownIsExceptionalAndReleasesLeaseForRetry()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        Claim(cancellation.Token);
        _reader.Setup(x => x.ReadAsync(7, 1, 9, It.IsAny<CancellationToken>()))
            .Returns((int _, long _, long _, CancellationToken token) =>
            {
                cancellation.Cancel();
                return Task.FromCanceled<Result<LabRequestReportSnapshot>>(token);
            });
        _repository.Setup(x => x.ResolveFailureAsync(_jobId, It.IsAny<Guid>(), true, "PDF_JOB_FAILED", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Job.ExecuteOnceAsync(_jobId, cancellation.Token));
        _repository.Verify(x => x.ResolveFailureAsync(_jobId, It.IsAny<Guid>(), true, "PDF_JOB_FAILED", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Empty(_files.Invocations);
    }

    [Fact]
    public async Task ClaimDatabaseFailureIsTypedAndWrapperDoesNotInvokeSource()
    {
        _repository.Setup(x => x.ClaimAsync(_jobId, It.IsAny<Guid>(), It.IsAny<Guid>(), Token))
            .ReturnsAsync(Result<List<PdfReportExecution>>.Failure(CommonErrors.DatabaseUnavailable()));
        AssertFailure(await Job.ExecuteOnceAsync(_jobId, Token), "DATABASE_UNAVAILABLE");
        await Job.ExecuteAsync(_jobId, Token);
        Assert.Empty(_reader.Invocations);
        Assert.Empty(_files.Invocations);
    }

    [Fact]
    public async Task InconsistentClaimCannotReadOrPublishAndRetainsRecoveryWhenStateWriteFails()
    {
        _repository.Setup(x => x.ClaimAsync(_jobId, It.IsAny<Guid>(), It.IsAny<Guid>(), Token))
            .ReturnsAsync(Result<List<PdfReportExecution>>.Success([new(1,7,9,_version,"en-US",Guid.NewGuid())]));
        _repository.Setup(x => x.ResolveFailureAsync(_jobId, It.IsAny<Guid>(), false, "PDF_JOB_FAILED", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure(CommonErrors.DatabaseUnavailable()));
        AssertFailure(await Job.ExecuteOnceAsync(_jobId, Token), "PDF_JOB_FAILED");
        Assert.Empty(_reader.Invocations);
        Assert.Empty(_files.Invocations);
    }

    [Fact]
    public async Task InvalidSnapshotShapeFailsBeforeRendering()
    {
        Claim();
        Source(Snapshot() with { Lines = [] });
        Failure("PDF_JOB_INVALID");
        AssertFailure(await Job.ExecuteOnceAsync(_jobId, Token), "PDF_JOB_INVALID");
        Assert.Empty(_files.Invocations);
    }

    [Fact]
    public async Task KnownFileIOExceptionIsTypedAndDoesNotComplete()
    {
        Claim();
        Source(Snapshot());
        _files.Setup(x => x.PublishAsync(It.IsAny<Guid>(), DocumentFilePolicy.Pdf, It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("Disposable storage fixture"));
        Failure("DOCUMENT_STORAGE_FAILED");
        AssertFailure(await Job.ExecuteOnceAsync(_jobId, Token), "DOCUMENT_STORAGE_FAILED");
        _repository.Verify(x => x.CompleteAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<StoredDocumentFile>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PreCancelledJobDoesNotClaimOrRead()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Job.ExecuteOnceAsync(_jobId, cancellation.Token));
        Assert.Empty(_repository.Invocations);
        Assert.Empty(_reader.Invocations);
        Assert.Empty(_files.Invocations);
    }

    [Fact]
    public async Task AmbiguousMultipleClaimsDoNotReadPublishOrResolveEitherLease()
    {
        _repository.Setup(x => x.ClaimAsync(_jobId, It.IsAny<Guid>(), It.IsAny<Guid>(), Token))
            .ReturnsAsync((Guid _, Guid _, Guid document, CancellationToken _) =>
                Result<List<PdfReportExecution>>.Success([new(1, 7, 9, _version, "en-US", document),
                    new(1, 7, 10, _version, "en-US", document)]));

        AssertFailure(await Job.ExecuteOnceAsync(_jobId, Token), "PDF_JOB_FAILED");
        Assert.Empty(_reader.Invocations);
        Assert.Empty(_files.Invocations);
        _repository.Verify(x => x.ClaimAsync(_jobId, It.IsAny<Guid>(), It.IsAny<Guid>(), Token), Times.Once);
        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CancellationDuringPublicationDisposesIntermediateAndReleasesLeaseIndependently()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        Claim(cancellation.Token);
        Source(Snapshot() with { Lines = ["One row"] });
        Stream? intermediate = null;
        string? intermediatePath = null;
        _files.Setup(x => x.PublishAsync(It.IsAny<Guid>(), DocumentFilePolicy.Pdf, It.IsAny<Stream>(),
                It.IsAny<CancellationToken>()))
            .Returns((Guid document, string _, Stream stream, CancellationToken token) =>
            {
                Assert.Equal(_documentId, document);
                Assert.True(stream.CanRead);
                Assert.Equal(0, stream.Position);
                intermediate = stream;
                intermediatePath = Assert.IsType<FileStream>(stream).Name;
                cancellation.Cancel();
                Assert.True(token.IsCancellationRequested);
                return Task.FromCanceled<Result<StoredDocumentFile>>(token);
            });
        _repository.Setup(x => x.ResolveFailureAsync(_jobId, It.IsAny<Guid>(), true, "PDF_JOB_FAILED", It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid execution, bool _, string _, CancellationToken token) =>
            {
                Assert.Equal(_executionId, execution);
                Assert.True(token.CanBeCanceled);
                Assert.False(token.IsCancellationRequested);
                return Result.Success();
            });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Job.ExecuteOnceAsync(_jobId, cancellation.Token));
        Assert.NotNull(intermediate);
        Assert.False(intermediate.CanRead);
        Assert.NotNull(intermediatePath);
        Assert.False(File.Exists(intermediatePath));
        _repository.Verify(x => x.ResolveFailureAsync(_jobId, _executionId, true, "PDF_JOB_FAILED", It.IsAny<CancellationToken>()), Times.Once);
        _repository.Verify(x => x.CompleteAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<StoredDocumentFile>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void Claim(CancellationToken? cancellationToken = null)
    {
        _repository.Setup(x => x.ClaimAsync(_jobId, It.IsAny<Guid>(), It.IsAny<Guid>(), cancellationToken ?? Token))
            .ReturnsAsync((Guid _, Guid execution, Guid document, CancellationToken _) =>
            {
                _executionId = execution;
                _documentId = document;
                return Result<List<PdfReportExecution>>.Success([new(1, 7, 9, _version, "en-US", document)]);
            });
    }

    private LabRequestReportSnapshot Snapshot() => new("Fictional subject", new DateOnly(2026, 12, 26),
        Convert.ToHexString(_version), Enumerable.Range(1, 50).Select(index => $"Line {index} " + new string('x', 175)).ToArray());

    private void Source(LabRequestReportSnapshot snapshot) =>
        _reader.Setup(x => x.ReadAsync(7, 1, 9, It.IsAny<CancellationToken>())).ReturnsAsync(Result<LabRequestReportSnapshot>.Success(snapshot));

    private void Failure(string code) =>
        _repository.Setup(x => x.ResolveFailureAsync(_jobId, It.IsAny<Guid>(), false, code, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());

    private static void AssertFailure(Result result, string code)
    {
        Assert.True(result.TryGetError(out var error));
        Assert.Equal(code, error.Code);
    }
}
