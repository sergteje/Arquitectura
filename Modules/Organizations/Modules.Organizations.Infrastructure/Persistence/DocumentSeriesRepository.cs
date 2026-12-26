using System.Data;
using System.Globalization;
using System.Text.Json;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Features;
using Modules.Organizations.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Organizations.Infrastructure.Persistence;

public sealed class DocumentSeriesRepository(IDbConnectionFactory connectionFactory,
    ILogger<DocumentSeriesRepository> logger) : IDocumentSeriesRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };
    public Task<Result<DocumentSeriesDto>> ReadAsync(long organizationId, int actor, long fiscalYearId, CancellationToken token) =>
        ExecuteAsync(fiscalYearId, new { OrganizationId = organizationId, ActorUserId = actor, FiscalYearId = fiscalYearId }, token);

    public Task<Result<DocumentSeriesDto>> WriteAsync(long organizationId, int actor, long fiscalYearId, string prefix, byte[] version,
        CancellationToken token) =>
        ExecuteAsync(fiscalYearId, new { OrganizationId = organizationId, ActorUserId = actor, FiscalYearId = fiscalYearId,
            Write = true, Prefix = prefix, ExpectedVersion = version }, token);

    private async Task<Result<DocumentSeriesDto>> ExecuteAsync(long year, object parameters, CancellationToken token)
    {
        var result = await Result.TryAsync(async cancellationToken =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            var row = await connection.QuerySingleAsync<SqlResponse>(new CommandDefinition("dbo.sp_Organization_DocumentSeries", parameters,
                commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
            if (row.Status != 0)
                return Result<DocumentSeriesDto>.Failure(row.Status switch
                {
                    1 => OrganizationErrors.NotAvailable(),
                    2 => OrganizationErrors.Forbidden(),
                    3 => DocumentSeriesErrors.YearUnavailable(),
                    4 => DocumentSeriesErrors.Invalid(),
                    5 => DocumentSeriesErrors.Conflict(),
                    _ => throw new InvalidOperationException("Unknown document series status.")
                });
            var value = JsonSerializer.Deserialize<DocumentSeriesDto>(row.Payload ?? "", JsonOptions);
            if (value is null || value.FiscalYearId != year.ToString(CultureInfo.InvariantCulture)
                || value.Version is not { Length: 16 } || !value.Version.All(Uri.IsHexDigit)
                || value.LastIssued is < 0 or > 999999
                || (value.Prefix is null ? value.LastIssued != 0 || value.Version != "0000000000000000"
                    : !DocumentSeriesService.IsCanonicalPrefix(value.Prefix)))
                throw new InvalidOperationException("Invalid document series response.");
            return Result<DocumentSeriesDto>.Success(value);
        }, exception =>
        {
            logger.LogError(exception, "Document series operation failed.");
            return SqlErrorClassification.Classify(exception);
        }, token);
        return result.Bind(static value => value);
    }
    private sealed record SqlResponse(int Status, string? Payload);
}
