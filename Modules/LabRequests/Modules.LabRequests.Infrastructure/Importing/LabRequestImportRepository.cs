using BuildingBlocks.Infrastructure.Jobs;
using System.Data;
using System.Diagnostics;
using System.Text.Json;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Importing;
using Modules.LabRequests.Contracts;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.LabRequests.Infrastructure.Importing;

/// <summary>SQL owns scoped authorization, the immutable snapshot and the atomic commit receipt.</summary>
public sealed class LabRequestImportRepository(IDbConnectionFactory connectionFactory,
    ILogger<LabRequestImportRepository> logger) : ILabRequestImportRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    public Task<Result<bool>> CheckEnabledAsync(int actorUserId, long organizationId, CancellationToken token) =>
        ExecuteAsync<bool>("dbo.sp_LabRequestImport_CheckEnabled", new { ActorUserId = actorUserId, OrganizationId = organizationId },
            value => value, token);

    public Task<Result<LabRequestImportPreview>> StorePreviewAsync(int actorUserId, long organizationId, Guid documentId,
        LabRequestImportSnapshot snapshot, CancellationToken token)
    {
        if (snapshot.Sha256Hex is not { Length: 64 } || !snapshot.Sha256Hex.All(Uri.IsHexDigit) ||
            !ValidRows(snapshot.Rows))
            return Task.FromResult(Result<LabRequestImportPreview>.Failure(LabRequestImportErrors.InvalidSnapshot()));
        return ExecuteAsync<LabRequestImportPreview>("dbo.sp_LabRequestImport_StorePreview", new
        {
            ActorUserId = actorUserId, OrganizationId = organizationId, PreviewId = documentId,
            SourceSha256 = Convert.FromHexString(snapshot.Sha256Hex), SnapshotJson = JsonSerializer.Serialize(snapshot.Rows, JsonOptions),
            RowCount = snapshot.Rows.Count, snapshot.HasErrors,
        }, value => ValidPreview(value,documentId,snapshot.Sha256Hex), token);
    }

    public Task<Result<LabRequestImportReceipt>> CommitAsync(int actorUserId, long organizationId, Guid previewId,
        CancellationToken token) =>
        ExecuteAsync<LabRequestImportReceipt>("dbo.sp_LabRequestImport_Commit", new
        {
            ActorUserId = actorUserId, OrganizationId = organizationId, PreviewId = previewId,
            TraceParent = DurableJobTrace.CaptureServerTraceParent(),
        }, value => value.PreviewId==previewId && value.RequestCount is >=1 and <=LabRequestImportReader.MaximumDataRows
            && value.CommittedAt!=default && value.CommittedAt.Offset==TimeSpan.Zero, token);

    private static bool ValidRows(IReadOnlyList<LabRequestImportRow>? rows) =>
        rows is {Count:>=1 and <=LabRequestImportReader.MaximumDataRows}
        && rows.All(row=>row is not null && row.RowNumber is >=2 and <=LabRequestImportReader.MaximumDataRows+1
            && (row.Worksheet is null || row.Worksheet.Length is >=1 and <=31)
            && (row.Subject?.Length??0)<=200 && (row.Notes?.Length??0)<=1000 && (row.Line?.Length??0)<=200
            && row.Issues is not null && row.Issues.All(issue=>issue is not null &&
                issue.Severity is "error" or "warning" && issue.Code is {Length:>=1 and <=64}
                && issue.Field is {Length:>=1 and <=16})
            && (row.Issues.Any(issue=>issue.Severity=="error")
                || (!string.IsNullOrWhiteSpace(row.Subject)&&!string.IsNullOrWhiteSpace(row.Line))))
        && rows.Select(row=>row.Worksheet).Distinct(StringComparer.Ordinal).Count()==1
        && rows.Zip(rows.Skip(1),(first,second)=>first.RowNumber<second.RowNumber).All(ordered=>ordered);

    private static bool ValidPreview(LabRequestImportPreview value,Guid documentId,string sha256)
    {
        if(value.PreviewId!=documentId || !string.Equals(value.Sha256Hex,sha256,StringComparison.OrdinalIgnoreCase)
            || value.ExpiresAt==default || value.ExpiresAt.Offset!=TimeSpan.Zero || !ValidRows(value.Rows))return false;
        var hasErrors=value.Rows.Any(row=>row.Issues.Any(issue=>issue.Severity=="error"));
        return value.CanCommit==(value.CommittedAt is null && !hasErrors)
            && ((value.CommittedCount is null && value.CommittedAt is null)
                || (!hasErrors && value.CommittedCount==value.Rows.Count && value.CommittedAt is { } committed
                    && committed!=default && committed.Offset==TimeSpan.Zero));
    }

    private async Task<Result<T>> ExecuteAsync<T>(string procedure, object parameters,Func<T,bool> validateResponse,CancellationToken token)
    {
        return await Result.TryResultAsync(async cancellationToken =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            var row = await connection.QuerySingleAsync<SqlResponse>(new CommandDefinition(procedure, parameters,
                commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
            if (row.Status != 0)
                return Result<T>.Failure(row.Status switch
                {
                    1 => LabRequestErrors.OrganizationNotAvailable(),
                    2 => LabRequestErrors.Forbidden(),
                    3 => LabRequestImportErrors.NotAvailable(),
                    4 => LabRequestImportErrors.InvalidSnapshot(),
                    5 => LabRequestImportErrors.NotCommittable(),
                    9 => CommonErrors.DatabaseError(),
                    20 => LabRequestImportErrors.RequiredCustomFields(),
                    21 => LabRequestImportErrors.Disabled(),
                    _ => LabRequestImportErrors.InvalidSnapshot(),
                });

            return Result<string?>.Success(row.Payload)
                .RequireValue(() => LabRequestImportErrors.InvalidSnapshot())
                .Bind(payload => Result<T>.Success(JsonSerializer.Deserialize<T>(payload, JsonOptions)!))
                .Ensure(value => value is not null && validateResponse(value), () => LabRequestImportErrors.InvalidSnapshot())
                .Tap(value =>
                {
                    if (row.AuditCorrelation is { } correlation && Guid.TryParseExact(correlation, "N", out _))
                        Activity.Current?.SetTag("lab.audit.correlation", correlation);
                });
        }, ClassifyFailure, token);
    }

    private Error ClassifyFailure(Exception exception)
    {
        // SQL diagnostics may contain a rejected cell value; expose/log only the classified code.
        var error = SqlErrorClassification.Classify(exception);
        logger.LogError("A laboratory import persistence operation failed: {ErrorCode}", error.Code);
        return error;
    }

    private sealed class SqlResponse
    {
        public int Status { get; set; }
        public string? Payload { get; set; }
        public string? AuditCorrelation { get; set; }
    }
}
