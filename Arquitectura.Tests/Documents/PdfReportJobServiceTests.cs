using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Documents.Contracts;
using Modules.Documents.Errors;
using Modules.Documents.Features;
using Modules.Documents.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class PdfReportJobServiceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly Mock<ICurrentUser> _current = new();
    private readonly Mock<IOrganizationPermissionAccess> _permissions = new(MockBehavior.Strict);
    private readonly Mock<IPdfReportJobRepository> _repository = new(MockBehavior.Strict);
    private readonly Guid _jobId = Guid.NewGuid();
    private PdfReportJobService Service => new(_current.Object, _permissions.Object, _repository.Object);

    public PdfReportJobServiceTests()
    {
        _current.SetupGet(x => x.IsAuthenticated).Returns(true);
        _current.SetupGet(x => x.UserId).Returns(7);
    }

    [Theory]
    [InlineData(0, "es-ES")]
    [InlineData(7, "unsupported")]
    public async Task InvalidInputCannotCreateJob(long requestId, string locale)
    {
        var result = await Service.CreateAsync(1, requestId, new(locale), Token);
        Assert.True(result.TryGetError(out var error));
        Assert.Equal("PDF_JOB_INVALID", error.Code);
        Assert.Empty(_repository.Invocations);
    }

    [Fact]
    public async Task AnonymousOrMissingBroadRequestPermissionCannotCreateOrReadJobs()
    {
        _current.SetupGet(x => x.IsAuthenticated).Returns(false);
        Assert.True((await Service.CreateAsync(1, 9, null, Token)).IsFailure);

        _current.SetupGet(x => x.IsAuthenticated).Returns(true);
        _permissions.Setup(x => x.RequireAsync(1, OrganizationPermissionCodes.ReadRequests, Token))
            .ReturnsAsync(Result<long>.Failure(CommonErrors.AuthRequired()));
        Assert.True((await Service.CreateAsync(1, 9, null, Token)).IsFailure);
        Assert.True((await Service.StatusAsync(1, _jobId, Token)).IsFailure);
        Assert.True((await Service.CancelAsync(1, _jobId, Token)).IsFailure);
        Assert.Empty(_repository.Invocations);
    }

    [Theory]
    [InlineData(null, "es-ES")]
    [InlineData("en-US", "en-US")]
    public async Task CreateUsesAuthenticatedActorAndCanonicalLocale(string? requested, string expected)
    {
        AllowRequest();
        AllowDocument(OrganizationPermissionCodes.WriteDocuments);
        _repository.Setup(x => x.CreateAsync(1, 7, 9, It.IsAny<Guid>(), expected, Token))
            .ReturnsAsync((long _, int _, long _, Guid id, string locale, CancellationToken _) =>
                Result<PdfReportJobDto>.Success(Row(id, locale)));

        var result = await Service.CreateAsync(1, 9, requested is null ? null : new(requested), Token);
        Assert.True(result.TryGetValue(out var job));
        Assert.NotNull(job);
        Assert.NotEqual(Guid.Empty, job.Id);
        Assert.Equal(expected, job.Locale);
        Assert.Equal("Pending", job.State);
    }

    [Fact]
    public async Task StatusAndCancelRequireSeparateDocumentsPermissionsAndFreshSql()
    {
        AllowRequest();
        _permissions.Setup(x => x.RequireAsync(1, OrganizationPermissionCodes.ReadDocuments, Token))
            .ReturnsAsync(Result<long>.Failure(CommonErrors.AuthRequired()));
        Assert.True((await Service.StatusAsync(1, _jobId, Token)).IsFailure);
        AllowDocument(OrganizationPermissionCodes.ReadDocuments);
        _repository.Setup(x => x.FindAsync(1, 7, _jobId, Token)).ReturnsAsync(Result<PdfReportJobDto>.Failure(PdfReportJobErrors.NotAvailable()));
        Assert.True((await Service.StatusAsync(1, _jobId, Token)).IsFailure);
        _repository.Setup(x => x.FindAsync(1, 7, _jobId, Token)).ReturnsAsync(Result<PdfReportJobDto>.Success(Row(_jobId, "es-ES")));
        Assert.True((await Service.StatusAsync(1, _jobId, Token)).IsSuccess);

        _permissions.Setup(x => x.RequireAsync(1, OrganizationPermissionCodes.WriteDocuments, Token))
            .ReturnsAsync(Result<long>.Failure(CommonErrors.AuthRequired()));
        Assert.True((await Service.CancelAsync(1, _jobId, Token)).IsFailure);
        AllowDocument(OrganizationPermissionCodes.WriteDocuments);
        _repository.Setup(x => x.CancelAsync(1, 7, _jobId, Token)).ReturnsAsync(Result.Failure(PdfReportJobErrors.Conflict()));
        Assert.True((await Service.CancelAsync(1, _jobId, Token)).IsFailure);
        _repository.Setup(x => x.CancelAsync(1, 7, _jobId, Token)).ReturnsAsync(Result.Success());
        Assert.True((await Service.CancelAsync(1, _jobId, Token)).IsSuccess);
    }

    [Fact]
    public async Task AlreadyCancelledTokenShortCircuitsValidationAuthorizationAndRepository()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        cancellation.Cancel();
        var token = cancellation.Token;

        // The cancellation boundary precedes even validation of an invalid create request.
        var invalid = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Service.CreateAsync(1, 0, new("unsupported"), token));
        Assert.Equal(token, invalid.CancellationToken);
        var create = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Service.CreateAsync(1, 9, null, token));
        Assert.Equal(token, create.CancellationToken);
        var status = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Service.StatusAsync(1, _jobId, token));
        Assert.Equal(token, status.CancellationToken);
        var cancel = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Service.CancelAsync(1, _jobId, token));
        Assert.Equal(token, cancel.CancellationToken);

        Assert.Empty(_current.Invocations);
        Assert.Empty(_permissions.Invocations);
        Assert.Empty(_repository.Invocations);
    }

    [Fact]
    public void ReportErrorContractUsesStablePublicCodes()
    {
        Assert.Equal("PDF_JOB_INVALID", PdfReportJobErrors.Invalid().Code);
        Assert.Equal("PDF_JOB_NOT_AVAILABLE", PdfReportJobErrors.NotAvailable().Code);
        Assert.Equal("PDF_JOB_QUOTA", PdfReportJobErrors.Quota().Code);
        Assert.Equal("PDF_JOB_CONFLICT", PdfReportJobErrors.Conflict().Code);
        Assert.Equal("PDF_SOURCE_CHANGED", PdfReportJobErrors.SourceChanged().Code);
        Assert.Equal("PDF_JOB_TIMEOUT", PdfReportJobErrors.Timeout().Code);
        Assert.Equal("PDF_JOB_FAILED", PdfReportJobErrors.Failed().Code);
        Assert.Equal("PDF_JOB_DISPATCH_FAILED", PdfReportJobErrors.DispatchFailed().Code);
    }

    private void AllowRequest() => _permissions.Setup(x => x.RequireAsync(1, OrganizationPermissionCodes.ReadRequests, Token))
        .ReturnsAsync(Result<long>.Success(1));
    private void AllowDocument(string permission) => _permissions.Setup(x => x.RequireAsync(1, permission, Token))
        .ReturnsAsync(Result<long>.Success(1));
    private static PdfReportJobDto Row(Guid id, string locale) => new(id, "9", "0000000000000001", locale,
        "Pending", null, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
}
