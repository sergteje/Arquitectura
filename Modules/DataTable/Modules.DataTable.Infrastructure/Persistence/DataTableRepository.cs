using BuildingBlocks.Infrastructure.Jobs;
using System.Data;
using System.Data.Common;
using System.Text.Json;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.DataTable.Contracts;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using ResulTus;
using ResulTus.Extensions;

using Modules.DataTable.Errors;

namespace Modules.DataTable.Infrastructure.Persistence;

/// <summary>
/// Dapper implementation of <see cref="IDataTableRepository"/> over the dynamic-table stored procedures.
/// </summary>
/// <param name="connectionFactory">The connection factory.</param>
/// <param name="logger">The logger that records the captured exception with its stack trace.</param>
public sealed class DataTableRepository(
    IDbConnectionFactory connectionFactory,
    ILogger<DataTableRepository> logger) : IDataTableRepository
{
    private static readonly JsonSerializerOptions PreferencesJsonOptions = new(JsonSerializerDefaults.Web);

    /// <inheritdoc />
    public Task<Result<List<DataTableDefinitionSummaryDto>>> GetDefinitionsAsync(
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            async (connection, token) =>
            {
                var rows = await connection.QueryAsync(new CommandDefinition(
                    "sp_GetTableDefinitions",
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                var definitions = new List<DataTableDefinitionSummaryDto>();
                foreach (dynamic row in rows)
                {
                    definitions.Add(MapSummary(row));
                }

                return definitions;
            },
            DataTableErrors.ConfigError,
            cancellationToken);

    /// <inheritdoc />
    public async Task<Result<DataTableDefinitionDto>> GetDefinitionAsync(
        string tableKey,
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAsync(
            async (connection, token) =>
            {
                using var multi = await connection.QueryMultipleAsync(new CommandDefinition(
                    "sp_GetTableDefinition",
                    new { TableKey = tableKey },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                var definition = await multi.ReadFirstOrDefaultAsync<dynamic>();
                if (definition is null)
                {
                    return null;
                }

                var columns = await multi.ReadAsync<dynamic>();
                var mappedColumns = new List<DataTableColumnDefinitionDto>();
                foreach (dynamic column in columns)
                {
                    var mappedColumn = (DataTableColumnDefinitionDto)MapColumn(column);
                    if (GridAccessPolicy.IsSharedColumn(tableKey, mappedColumn.Key))
                    {
                        mappedColumns.Add(mappedColumn);
                    }
                }

                return new DataTableDefinitionDto(
                    TableKey: (string)definition.TableKey,
                    Title: (string)definition.Title,
                    Description: (string?)definition.Description,
                    DefinitionVersion: (int)definition.DefinitionVersion,
                    DefaultPageSize: (int)definition.DefaultPageSize,
                    MaxPageSize: (int)definition.MaxPageSize,
                    DefaultDensity: (string)definition.DefaultDensity,
                    Capabilities: new DataTableCapabilitiesDto(
                        GlobalSearch: (bool)definition.AllowGlobalSearch,
                        ColumnReorder: (bool)definition.AllowColumnReorder,
                        ColumnResize: (bool)definition.AllowColumnResize,
                        ColumnVisibility: (bool)definition.AllowColumnVisibility,
                        ColumnPinning: (bool)definition.AllowColumnPinning,
                        Selection: (bool)definition.AllowSelection,
                        Export: (bool)definition.AllowExport),
                    Columns: mappedColumns);
            },
            DataTableErrors.ConfigError,
            cancellationToken);

        return result.Match(
            definition => definition is null
                ? Result<DataTableDefinitionDto>.Failure(DataTableErrors.TableNotFound(tableKey))
                : Result<DataTableDefinitionDto>.Success(definition),
            error => Result<DataTableDefinitionDto>.Failure(error));
    }

    /// <inheritdoc />
    public Task<Result<DataTablePreferencesResponseDto>> GetUserPreferencesAsync(
        int userId,
        string tableKey,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            async (connection, token) =>
            {
                var row = await connection.QueryFirstOrDefaultAsync(new CommandDefinition(
                    "sp_GetUserTablePreferences",
                    new { UserId = userId, TableKey = tableKey },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                if (row is null)
                {
                    return new DataTablePreferencesResponseDto
                    {
                        SchemaVersion = 1,
                        Revision = 0,
                        UpdatedAt = null,
                        Preferences = null
                    };
                }

                var preferences = string.IsNullOrWhiteSpace((string?)row.PreferencesJson)
                    ? null
                    : JsonSerializer.Deserialize<DataTablePreferencesDto>((string)row.PreferencesJson, PreferencesJsonOptions);

                return new DataTablePreferencesResponseDto
                {
                    SchemaVersion = (int)row.SchemaVersion,
                    Revision = (int)row.Revision,
                    UpdatedAt = (DateTime?)row.UpdatedAt,
                    Preferences = preferences
                };
            },
            DataTableErrors.ConfigError,
            cancellationToken);

    /// <inheritdoc />
    public async Task<Result<DataTablePreferencesResponseDto>> SaveUserPreferencesAsync(
        int userId,
        string tableKey,
        int schemaVersion,
        int expectedRevision,
        DataTablePreferencesDto preferences,
        CancellationToken cancellationToken = default)
    {
        var document = new
        {
            schemaVersion,
            columns = preferences.Columns,
            sorting = preferences.Sorting,
            density = preferences.Density,
            pageSize = preferences.PageSize
        };
        var json = JsonSerializer.Serialize(document, PreferencesJsonOptions);

        var result = await ExecuteAsync(
            async (connection, token) =>
            {
                var outcome = await connection.QueryFirstAsync(new CommandDefinition(
                    "sp_SaveUserTablePreferences",
                    new
                    {
                        UserId = userId,
                        TableKey = tableKey,
                        PreferencesJson = json,
                        SchemaVersion = schemaVersion,
                        ExpectedRevision = expectedRevision
                    },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                return new SavePreferencesOutcome(
                    Outcome: (string)outcome.Outcome,
                    Revision: (int?)outcome.Revision,
                    UpdatedAt: (DateTime?)outcome.UpdatedAt);
            },
            DataTableErrors.SaveConfigError,
            cancellationToken);

        return result.Match(
            outcome => outcome.Outcome switch
            {
                "SAVED" => Result<DataTablePreferencesResponseDto>.Success(new DataTablePreferencesResponseDto
                {
                    SchemaVersion = schemaVersion,
                    Revision = outcome.Revision ?? 0,
                    UpdatedAt = outcome.UpdatedAt,
                    Preferences = preferences
                }),
                "CONFLICT" => Result<DataTablePreferencesResponseDto>.Failure(
                    DataTableErrors.PreferencesConflict(outcome.Revision ?? 0)),
                _ => Result<DataTablePreferencesResponseDto>.Failure(DataTableErrors.SaveConfigError())
            },
            error => Result<DataTablePreferencesResponseDto>.Failure(error));
    }

    /// <inheritdoc />
    public Task<Result> DeleteUserPreferencesAsync(
        int userId,
        string tableKey,
        CancellationToken cancellationToken = default) =>
        ExecuteUnitAsync(
            (connection, token) => connection.ExecuteAsync(new CommandDefinition(
                "sp_DeleteUserTablePreferences",
                new { UserId = userId, TableKey = tableKey },
                commandType: CommandType.StoredProcedure,
                cancellationToken: token)),
            DataTableErrors.ResetConfigError,
            cancellationToken);

    /// <inheritdoc />
    public Task<Result<List<DataTableViewDto>>> GetUserViewsAsync(
        int userId,
        string tableKey,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            async (connection, token) =>
            {
                var rows = await connection.QueryAsync(new CommandDefinition(
                    "sp_GetUserTableViews",
                    new { UserId = userId, TableKey = tableKey },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                var views = new List<DataTableViewDto>();
                foreach (dynamic row in rows)
                {
                    views.Add(MapView(row));
                }

                return views;
            },
            DataTableErrors.ConfigError,
            cancellationToken);

    /// <inheritdoc />
    public async Task<Result<DataTableViewDto>> GetUserViewByIdAsync(
        int userId,
        int id,
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAsync(
            async (connection, token) =>
            {
                var row = await connection.QueryFirstOrDefaultAsync(new CommandDefinition(
                    "sp_GetUserTableViewById",
                    new { UserId = userId, Id = id },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                return row is null ? null : MapView(row);
            },
            DataTableErrors.ConfigError,
            cancellationToken);

        return result.Match(
            view => view is null
                ? Result<DataTableViewDto>.Failure(DataTableErrors.ViewNotFound())
                : Result<DataTableViewDto>.Success(view),
            error => Result<DataTableViewDto>.Failure(error));
    }

    /// <summary>Re-reads saved views through sp_GetUserTableViewById for computed IsOwner and viewer-scoped IsDefault.</summary>
    private Task<Result<DataTableViewDto>> ReloadSavedViewAsync(
        int userId,
        int id,
        CancellationToken cancellationToken) =>
        GetUserViewByIdAsync(userId, id, cancellationToken);

    /// <inheritdoc />
    public async Task<Result<DataTableViewDto>> CreateUserViewAsync(
        int userId,
        string tableKey,
        string name,
        string? description,
        DataTableViewConfigurationDto configuration,
        bool isDefault,
        bool isShared,
        CancellationToken cancellationToken = default)
    {
        var configurationJson = JsonSerializer.Serialize(configuration, PreferencesJsonOptions);

        var outcomeResult = await ExecuteAsync(
            async (connection, token) =>
            {
                var outcome = await connection.QueryFirstAsync(new CommandDefinition(
                    "sp_CreateUserTableView",
                    new
                    {
                        UserId = userId,
                        TableKey = tableKey,
                        Name = name,
                        Description = description,
                        ConfigurationJson = configurationJson,
                        IsDefault = isDefault,
                        IsShared = isShared
                    },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                return new ViewOutcome((string)outcome.Outcome, (int?)outcome.Id);
            },
            DataTableErrors.SaveConfigError,
            cancellationToken);

        var createdId = outcomeResult.Match(
            outcome => outcome.Outcome switch
            {
                "SAVED" => Result<int>.Success(outcome.Id ?? 0),
                "NAME_CONFLICT" => Result<int>.Failure(DataTableErrors.ViewNameConflict()),
                _ => Result<int>.Failure(DataTableErrors.SaveConfigError())
            },
            error => Result<int>.Failure(error));

        return await createdId.Match(
            async id => id <= 0
                ? Result<DataTableViewDto>.Failure(DataTableErrors.SaveConfigError())
                : await ReloadSavedViewAsync(userId, id, cancellationToken),
            error => Task.FromResult(Result<DataTableViewDto>.Failure(error)));
    }

    /// <inheritdoc />
    public async Task<Result<DataTableViewDto>> UpdateUserViewAsync(
        int userId,
        int id,
        string name,
        string? description,
        DataTableViewConfigurationDto configuration,
        bool isShared,
        CancellationToken cancellationToken = default)
    {
        var configurationJson = JsonSerializer.Serialize(configuration, PreferencesJsonOptions);

        var outcomeResult = await ExecuteAsync(
            async (connection, token) =>
            {
                var outcome = await connection.QueryFirstAsync(new CommandDefinition(
                    "sp_UpdateUserTableView",
                    new
                    {
                        UserId = userId,
                        Id = id,
                        Name = name,
                        Description = description,
                        ConfigurationJson = configurationJson,
                        IsShared = isShared
                    },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                return new ViewOutcome((string)outcome.Outcome, (int?)outcome.Id);
            },
            DataTableErrors.SaveConfigError,
            cancellationToken);

        return await outcomeResult.Match(
            async outcome => outcome.Outcome switch
            {
                "SAVED" => await ReloadSavedViewAsync(userId, id, cancellationToken),
                "NAME_CONFLICT" => Result<DataTableViewDto>.Failure(DataTableErrors.ViewNameConflict()),
                "NOT_FOUND" => Result<DataTableViewDto>.Failure(DataTableErrors.ViewNotFound()),
                _ => Result<DataTableViewDto>.Failure(DataTableErrors.SaveConfigError())
            },
            error => Task.FromResult(Result<DataTableViewDto>.Failure(error)));
    }

    /// <inheritdoc />
    public async Task<Result> DeleteUserViewAsync(
        int userId,
        int id,
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAsync(
            async (connection, token) => await connection.QueryFirstAsync<int>(new CommandDefinition(
                "sp_DeleteUserTableView",
                new { UserId = userId, Id = id },
                commandType: CommandType.StoredProcedure,
                cancellationToken: token)),
            DataTableErrors.ResetConfigError,
            cancellationToken);

        return result.Match(
            deletedRows => deletedRows > 0
                ? Result.Success()
                : Result.Failure(DataTableErrors.ViewNotFound()),
            error => Result.Failure(error));
    }

    /// <inheritdoc />
    public async Task<Result<DataTableViewDto>> SetDefaultUserViewAsync(
        int userId,
        int id,
        CancellationToken cancellationToken = default)
    {
        var outcomeResult = await ExecuteAsync(
            async (connection, token) =>
            {
                var outcome = await connection.QueryFirstAsync(new CommandDefinition(
                    "sp_SetDefaultUserTableView",
                    new { UserId = userId, Id = id },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                return (string)outcome.Outcome;
            },
            DataTableErrors.ResetConfigError,
            cancellationToken);

        return await outcomeResult.Match(
            async outcome => outcome == "SAVED"
                ? await ReloadSavedViewAsync(userId, id, cancellationToken)
                : Result<DataTableViewDto>.Failure(DataTableErrors.ViewNotFound()),
            error => Task.FromResult(Result<DataTableViewDto>.Failure(error)));
    }

    /// <inheritdoc />
    public async Task<Result<DataTableExportResponseDto>> CreateExportRequestAsync(
        int userId,
        string tableKey,
        ExportRequestPayload payload,
        CancellationToken cancellationToken = default)
    {
        var requestId = Guid.NewGuid();

        var result = await ExecuteAsync(
            async (connection, token) =>
            {
                return await connection.QuerySingleAsync<string>(new CommandDefinition(
                    "sp_CreateExportRequest",
                    new
                    {
                        RequestId = requestId,
                        UserId = userId,
                        TableKey = tableKey,
                        payload.FiltersJson,
                        payload.SortColumn,
                        payload.SortDirection,
                        payload.Search,
                        payload.SortingJson,
                        payload.Page,
                        payload.PageSize,
                        payload.AllFiltered,
                        payload.Format,
                        TraceParent = DurableJobTrace.CaptureServerTraceParent()
                    },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));
            },
            DataTableErrors.ExportError,
            cancellationToken);

        return result.Match(
            outcome => outcome == "CREATED"
                ? Result<DataTableExportResponseDto>.Success(new DataTableExportResponseDto
                {
                    RequestId = requestId,
                    Message = "Export started"
                })
                : Result<DataTableExportResponseDto>.Failure(DataTableErrors.ExportQuotaExceeded()),
            error => Result<DataTableExportResponseDto>.Failure(error));
    }

    /// <inheritdoc />
    public async Task<Result<ExportRequestRecord>> GetExportRequestAsync(
        int userId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAsync(
            async (connection, token) =>
            {
                var row = await connection.QueryFirstOrDefaultAsync(new CommandDefinition(
                    "sp_GetExportRequest",
                    new { UserId = userId, RequestId = requestId },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                return row is null ? null : MapExportRequest(row);
            },
            DataTableErrors.ExportError,
            cancellationToken);

        return result.Match(
            record => record is null
                ? Result<ExportRequestRecord>.Failure(DataTableErrors.ExportNotFound())
                : Result<ExportRequestRecord>.Success(record),
            error => Result<ExportRequestRecord>.Failure(error));
    }

    /// <inheritdoc />
    public Task<Result<bool>> ClaimExportRequestAsync(
        int userId, Guid requestId, Guid executionId, CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            async (connection, token) => await connection.QuerySingleAsync<int>(new CommandDefinition(
                "sp_ClaimExportRequest",
                new { UserId = userId, RequestId = requestId, ExecutionId = executionId },
                commandType: CommandType.StoredProcedure,
                cancellationToken: token)) == 1,
            DataTableErrors.ExportError,
            cancellationToken);

    /// <inheritdoc />
    public Task<Result<List<ExportDispatch>>> GetExportDispatchBatchAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            async (connection, token) => (await connection.QueryAsync<ExportDispatch>(new CommandDefinition(
                "sp_GetExportDispatchBatch",
                commandType: CommandType.StoredProcedure,
                cancellationToken: token))).AsList(),
            DataTableErrors.ExportError,
            cancellationToken);

    /// <inheritdoc />
    public async Task<Result> CompleteExportRequestAsync(
        Guid requestId,
        Guid executionId,
        string status,
        string? filePath,
        string? fileName,
        string? errorMessage,
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAsync(
            (connection, token) => connection.QuerySingleAsync<int>(new CommandDefinition(
                "sp_CompleteExportRequest",
                new
                {
                    RequestId = requestId,
                    ExecutionId = executionId,
                    Status = status,
                    FilePath = filePath,
                    FileName = fileName,
                    ErrorMessage = errorMessage
                },
                commandType: CommandType.StoredProcedure,
                cancellationToken: token)),
            DataTableErrors.ExportError,
            cancellationToken);
        return result.Match(
            updated => updated switch
            {
                1 => Result.Success(),
                2 => Result.Failure(LabRequestGridErrors.Forbidden()),
                _ => Result.Failure(DataTableErrors.ExportError()),
            },
            error => Result.Failure(error));
    }

    private sealed record SavePreferencesOutcome(string Outcome, int? Revision, DateTime? UpdatedAt);

    private sealed record ViewOutcome(string Outcome, int? Id);

    internal static ExportRequestRecord MapExportRequest(dynamic row, bool scoped = false, bool includeTraceParent = true) =>
        new(
            RequestId: (Guid)row.RequestId,
            TableKey: (string)row.TableKey,
            Status: (string)row.Status,
            FiltersJson: (string?)row.FiltersJson ?? "[]",
            Search: (string?)row.Search,
            SortingJson: (string?)row.SortingJson ?? "[]",
            Page: (int?)row.Page,
            PageSize: (int?)row.PageSize,
            AllFiltered: (bool)row.AllFiltered,
            SortColumn: (string?)row.SortColumn,
            SortDirection: (string?)row.SortDirection,
            FileName: (string?)row.FileName,
            FilePath: (string?)row.FilePath,
            ErrorMessage: (string?)row.ErrorMessage,
            CreatedAt: (DateTime?)row.CreatedAt,
            CompletedAt: (DateTime?)row.CompletedAt,
            ExpiresAt: (DateTime?)row.ExpiresAt,
            Format: (string)row.Format,
            OrganizationId: scoped ? (long?)row.OrganizationId : null,
            AccessMask: scoped ? (byte)row.AccessMask : (byte)0,
            ActorUserId: scoped ? (int?)row.UserId : null,
            TraceParent: includeTraceParent ? (string?)row.TraceParent : null);

    internal static DataTableViewDto MapView(dynamic row)
    {
        var configurationJson = (string?)row.ConfigurationJson;
        var configuration = string.IsNullOrWhiteSpace(configurationJson)
            ? new DataTableViewConfigurationDto()
            : JsonSerializer.Deserialize<DataTableViewConfigurationDto>(configurationJson, PreferencesJsonOptions)
                ?? new DataTableViewConfigurationDto();

        return new DataTableViewDto(
            Id: (int)row.Id,
            TableKey: (string)row.TableKey,
            Name: (string)row.Name,
            Description: (string?)row.Description,
            Configuration: configuration,
            IsDefault: (bool)row.IsDefault,
            IsShared: (bool)row.IsShared,
            IsOwner: (bool)row.IsOwner,
            CreatedAt: (DateTime?)row.CreatedAt,
            UpdatedAt: (DateTime?)row.UpdatedAt);
    }

    private static DataTableDefinitionSummaryDto MapSummary(dynamic row) =>
        new(
            TableKey: (string)row.TableKey,
            Title: (string)row.Title,
            Description: (string?)row.Description,
            DefinitionVersion: (int)row.DefinitionVersion);

    internal static DataTableColumnDefinitionDto MapColumn(dynamic column)
    {
        var dataType = (string)column.DataType;

        return new DataTableColumnDefinitionDto(
            Key: (string)column.ColumnKey,
            Title: (string)column.Title,
            Description: (string?)column.Description,
            DataType: dataType,
            Renderer: (string?)column.Renderer,
            Format: (string?)column.Format,
            DefaultVisible: (bool)column.IsVisibleByDefault,
            Order: (int)column.SortOrder,
            Width: (int?)column.Width,
            MinWidth: (int?)column.MinWidth,
            MaxWidth: (int?)column.MaxWidth,
            Alignment: (string?)column.Alignment,
            Sortable: (bool)column.IsSortable,
            Filterable: (bool)column.IsFilterable,
            Searchable: (bool)column.IsSearchable,
            Resizable: (bool)column.IsResizable,
            Reorderable: (bool)column.IsReorderable,
            Pinnable: (bool)column.IsPinnable,
            AlwaysVisible: (bool)column.IsAlwaysVisible,
            FilterType: (string?)column.FilterType,
            AllowedOperators: DataTableOperators.Resolve(
                dataType,
                ParseAllowedOperators((string?)column.AllowedOperatorsJson)),
            DefaultValue: (string?)column.DefaultValue,
            Metadata: ParseMetadata((string?)column.MetadataJson));
    }

    private static List<string>? ParseAllowedOperators(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<List<string>>(json);

    private static JsonElement? ParseMetadata(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private async Task<Result<T>> ExecuteAsync<T>(
        Func<DbConnection, CancellationToken, Task<T>> operation,
        Func<Error> errorFactory,
        CancellationToken cancellationToken) =>
        await Result.TryAsync(
            async token =>
            {
                await using var connection = connectionFactory.CreateConnection();
                await connection.OpenAsync(token);
                return await operation(connection, token);
            },
            exception => ClassifyFailure(exception, errorFactory),
            cancellationToken);

    private async Task<Result> ExecuteUnitAsync(
        Func<DbConnection, CancellationToken, Task> operation,
        Func<Error> errorFactory,
        CancellationToken cancellationToken) =>
        await Result.TryAsync(
            async token =>
            {
                await using var connection = connectionFactory.CreateConnection();
                await connection.OpenAsync(token);
                await operation(connection, token);
            },
            exception => ClassifyFailure(exception, errorFactory),
            cancellationToken);

    /// <summary>
    /// Logs the exception with its stack trace, then classifies it into a client-safe error, keeping
    /// the module code when the failure has no known SQL classification.
    /// </summary>
    /// <param name="exception">The exception captured by <c>Result.TryAsync</c>.</param>
    /// <param name="errorFactory">The module error used when the SQL number is not recognized.</param>
    /// <returns>The classified error.</returns>
    private Error ClassifyFailure(Exception exception, Func<Error> errorFactory)
    {
        logger.LogError(
            exception,
            "A database operation failed in {Repository}.",
            nameof(DataTableRepository));

        return SqlErrorClassification.Classify(exception, errorFactory);
    }
}
