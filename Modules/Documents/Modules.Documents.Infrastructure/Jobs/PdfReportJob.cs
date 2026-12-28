using System.Diagnostics;
using BuildingBlocks.Infrastructure.Jobs;
using System.Globalization;
using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Requests;
using BuildingBlocks.Infrastructure.Documents;
using Microsoft.Extensions.Logging;
using Modules.Documents.Errors;
using Modules.Documents.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Documents.Infrastructure.Jobs;

/// <summary>Executes one leased neutral report. SQL is the authority for actor, source version and visibility.</summary>
public sealed class PdfReportJob(IPdfReportJobRepository repository, IAuthorizedLabRequestReportReader reader,
    IPrivateDocumentFileStore files, ILogger<PdfReportJob> logger)
{
    [BackgroundJobRetry(Attempts = 0)] // durable SQL dispatcher/lease handles retry after process loss
    public async Task ExecuteAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await ExecuteOnceAsync(id, cancellationToken);
        if (result.TryGetError(out var error))
            logger.LogWarning("PDF report job {JobId} returned {ErrorCode}.", id, error.Code);
    }

    public async Task<Result> ExecuteOnceAsync(Guid id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var executionId = Guid.NewGuid();
        var documentId = Guid.NewGuid();
        var claim = await repository.ClaimAsync(id, executionId, documentId, cancellationToken);
        return await claim.Ensure(executions => executions is not null && executions.Count <= 1,
                () => PdfReportJobErrors.Failed())
            .Match(executions => ExecuteClaimedAsync(id, executionId, documentId, executions, cancellationToken),
                error => Task.FromResult(Result.Failure(error)));
    }

    private async Task<Result> ExecuteClaimedAsync(Guid id, Guid executionId, Guid documentId,
        List<PdfReportExecution> executions, CancellationToken cancellationToken)
    {
        if (executions.Count == 0)
            return Result.Success(); // duplicate or terminal: no rendering, no publication

        var execution = executions[0];
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            using var attempt = DurableJobTrace.StartConsumer("documents.pdf.consume", execution.TraceParent);
            return await RunClaimedAsync(id, executionId, documentId, execution, cancellationToken);
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    private async Task<Result> RunClaimedAsync(Guid id, Guid executionId, Guid documentId,
        PdfReportExecution execution, CancellationToken cancellationToken)
    {
        if (execution.DocumentId != documentId || execution.OrganizationId <= 0 ||
            execution.OwnerUserId <= 0 || execution.RequestId <= 0)
        {
            var invalid = PdfReportJobErrors.Failed();
            await PersistFailureAsync(id, executionId, retry: false, invalid);
            return Result.Failure(invalid);
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            var stored = await RenderAndStoreAsync(execution, deadline.Token);
            // Ready document and Completed job commit together with a fresh actor, source version and lease check.
            // A failed/ambiguous completion is not overwritten; durable recovery owns that case.
            var validated = await ValueTask.FromResult(stored.Ensure(file => file is not null, () => PdfReportJobErrors.Failed()))
                .OnFailureAsync(async (error, _) => await PersistFailureAsync(id, executionId, retry: false, error));
            return await validated.Match(file => repository.CompleteAsync(id, executionId, execution.DocumentId, file, deadline.Token),
                error => Task.FromResult(Result.Failure(error)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutdown remains exceptional; a bounded independent state write releases the lease.
            await PersistFailureAsync(id, executionId, retry: true, PdfReportJobErrors.Failed());
            throw;
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            var timeout = PdfReportJobErrors.Timeout();
            await PersistFailureAsync(id, executionId, retry: false, timeout);
            return Result.Failure(timeout);
        }
    }

    private async Task<Result<StoredDocumentFile>> RenderAndStoreAsync(PdfReportExecution execution, CancellationToken token)
    {
        var source = await reader.ReadAsync(execution.OwnerUserId, execution.OrganizationId, execution.RequestId, token);
        return await source
            .Ensure(snapshot => snapshot is not null && execution.SourceVersion is { Length: 8 }, () => PdfReportJobErrors.Failed())
            .Ensure(snapshot => string.Equals(snapshot.Version, Convert.ToHexString(execution.SourceVersion), StringComparison.OrdinalIgnoreCase),
                () => PdfReportJobErrors.SourceChanged())
            .Ensure(snapshot => execution.Locale is ("es-ES" or "en-US") && snapshot.Lines is { Count: >= 1 and <= 50 },
                () => PdfReportJobErrors.Invalid())
            .Match(snapshot => RenderValidatedAsync(execution, snapshot, token),
                error => Task.FromResult(Result<StoredDocumentFile>.Failure(error)));
    }

    private async Task<Result<StoredDocumentFile>> RenderValidatedAsync(PdfReportExecution execution,
        LabRequestReportSnapshot snapshot, CancellationToken token)
    {
        var spanish = execution.Locale == "es-ES";
        var report = new PdfReport(spanish ? "Informe de solicitud" : "Request report",
            $"{execution.RequestId.ToString(CultureInfo.InvariantCulture)} / {snapshot.Version}", snapshot.CreatedDate,
            snapshot.Lines.Select(text => new PdfReportRow(NormalizeText(text), 1m)).ToArray(),
            NormalizeText(snapshot.Subject), spanish ? PdfReportLocale.EsEs : PdfReportLocale.EnUs, PdfReportMeasure.LineCount);

        // A private temporary stream is required because the producer is synchronous and the
        // document store verifies/streams an input. Native Windows DeleteOnClose is kernel-owned;
        // Unix managed DeleteOnClose alone leaves a file after SIGKILL. Unlink on Unix before
        // writing the first byte: the open handle stays seekable, and the kernel reclaims its data.
        // The bounded report shape never buffers the PDF in managed memory.
        string? emptyIntermediate = null;
        try
        {
            var windows = OperatingSystem.IsWindows();
            var tempOptions = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous | (windows ? FileOptions.DeleteOnClose : FileOptions.None),
                BufferSize = 64 * 1024
            };
            if (!windows)
                tempOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            var temporary = Path.Combine(Path.GetTempPath(), "arquitectura-report-" + Guid.NewGuid().ToString("N") + ".part");
            await using var output = new FileStream(temporary, tempOptions);
            if (!windows)
            {
                emptyIntermediate = temporary; // only an empty, exclusively created file can reach cleanup
                File.Delete(temporary);
                emptyIntermediate = null;
            }
            return await PdfReportRenderer.Render(report, output, token)
                .Ensure(() => output.Length is > 0 and <= DocumentFilePolicy.MaxBytes, () => DocumentFileErrors.Invalid())
                .Match(() =>
                {
                    token.ThrowIfCancellationRequested();
                    output.Position = 0;
                    return files.PublishAsync(execution.DocumentId, DocumentFilePolicy.Pdf, output, token);
                }, error => Task.FromResult(Result<StoredDocumentFile>.Failure(error)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            logger.LogWarning("Private PDF intermediate stream failed ({FailureType}).", exception.GetType().Name);
            return Result<StoredDocumentFile>.Failure(DocumentFileErrors.StorageFailed());
        }
        finally
        {
            if (emptyIntermediate is not null)
            {
                try { File.Delete(emptyIntermediate); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    logger.LogWarning("Empty private PDF intermediate cleanup failed ({FailureType}).", exception.GetType().Name);
                }
            }
        }
    }

    private async Task PersistFailureAsync(Guid id, Guid executionId, bool retry, Error original)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            var result = await repository.ResolveFailureAsync(id, executionId, retry,
                original.Code ?? "PDF_JOB_FAILED", timeout.Token);
            if (result.TryGetError(out var error))
                logger.LogWarning("PDF report job {JobId} state returned {ErrorCode}; lease recovery remains available.", id, error.Code);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            logger.LogWarning("PDF report job {JobId} state timed out; lease recovery remains available.", id);
        }
    }

    // Request text may contain line breaks/tabs. A report line remains one visible record;
    // normalize control characters to spaces, preserving its other user-entered text.
    private static string NormalizeText(string? text) => text is null ? string.Empty
        : new(text.Select(character => char.IsControl(character) ? ' ' : character).ToArray());
}
