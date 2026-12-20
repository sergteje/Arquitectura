using Modules.DataTable.Contracts;
using ResulTus;

namespace Modules.DataTable.Persistence;

/// <summary>
/// Persistence port for dynamic table configuration and data.
/// </summary>
public interface IDataTableRepository
{
    /// <summary>Lists the active table definitions.</summary>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The active definitions, or a failure.</returns>
    Task<Result<List<DataTableDefinitionSummaryDto>>> GetDefinitionsAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Reads one active table definition and its columns.</summary>
    /// <param name="tableKey">The table identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The definition, or a failure.</returns>
    Task<Result<DataTableDefinitionDto>> GetDefinitionAsync(
        string tableKey,
        CancellationToken cancellationToken = default);

    /// <summary>Reads the table configuration for a user.</summary>
    /// <param name="tableKey">The table key.</param>
    /// <param name="userId">The user identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The table configuration.</returns>
    Task<Result<DataTableConfigResponseDto>> GetTableConfigAsync(
        string tableKey,
        int userId,
        CancellationToken cancellationToken = default);

    /// <summary>Persists the user's table preferences.</summary>
    /// <param name="tableKey">The table key.</param>
    /// <param name="userId">The user identifier.</param>
    /// <param name="config">The preferences to persist.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A success or failure result.</returns>
    Task<Result> SaveUserConfigAsync(
        string tableKey,
        int userId,
        SaveDataTableConfigRequestDto config,
        CancellationToken cancellationToken = default);

    /// <summary>Deletes the user's table preferences.</summary>
    /// <param name="tableKey">The table key.</param>
    /// <param name="userId">The user identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A success or failure result.</returns>
    Task<Result> ResetUserConfigAsync(
        string tableKey,
        int userId,
        CancellationToken cancellationToken = default);

    /// <summary>Reads one user's stored preferences for a table.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="tableKey">The table identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The preferences envelope, with revision 0 and null preferences when none is stored.</returns>
    Task<Result<DataTablePreferencesResponseDto>> GetUserPreferencesAsync(
        int userId,
        string tableKey,
        CancellationToken cancellationToken = default);

    /// <summary>Saves one user's preferences with optimistic concurrency.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="tableKey">The table identifier.</param>
    /// <param name="schemaVersion">The document schema version.</param>
    /// <param name="expectedRevision">The expected current revision.</param>
    /// <param name="preferences">The preferences document.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The saved envelope, or a conflict failure with the current revision.</returns>
    Task<Result<DataTablePreferencesResponseDto>> SaveUserPreferencesAsync(
        int userId,
        string tableKey,
        int schemaVersion,
        int expectedRevision,
        DataTablePreferencesDto preferences,
        CancellationToken cancellationToken = default);

    /// <summary>Deletes one user's stored preferences.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="tableKey">The table identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A success or failure result.</returns>
    Task<Result> DeleteUserPreferencesAsync(
        int userId,
        string tableKey,
        CancellationToken cancellationToken = default);

    /// <summary>Lists one user's personal views for a table.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="tableKey">The table identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The user's views for the table.</returns>
    Task<Result<List<DataTableViewDto>>> GetUserViewsAsync(
        int userId,
        string tableKey,
        CancellationToken cancellationToken = default);

    /// <summary>Reads one personal view owned by the user.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="id">The view identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The view, or a not-found failure.</returns>
    Task<Result<DataTableViewDto>> GetUserViewByIdAsync(
        int userId,
        int id,
        CancellationToken cancellationToken = default);

    /// <summary>Creates a personal view owned by the user.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="tableKey">The table identifier.</param>
    /// <param name="name">The view name.</param>
    /// <param name="description">The optional description.</param>
    /// <param name="configuration">The view configuration.</param>
    /// <param name="isDefault">Whether the view becomes the default.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The created view, or a name-conflict failure.</returns>
    Task<Result<DataTableViewDto>> CreateUserViewAsync(
        int userId,
        string tableKey,
        string name,
        string? description,
        DataTableViewConfigurationDto configuration,
        bool isDefault,
        CancellationToken cancellationToken = default);

    /// <summary>Updates a personal view owned by the user.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="id">The view identifier.</param>
    /// <param name="name">The view name.</param>
    /// <param name="description">The optional description.</param>
    /// <param name="configuration">The view configuration.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The updated view, or a not-found/name-conflict failure.</returns>
    Task<Result<DataTableViewDto>> UpdateUserViewAsync(
        int userId,
        int id,
        string name,
        string? description,
        DataTableViewConfigurationDto configuration,
        CancellationToken cancellationToken = default);

    /// <summary>Deletes a personal view owned by the user.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="id">The view identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A success or not-found failure.</returns>
    Task<Result> DeleteUserViewAsync(
        int userId,
        int id,
        CancellationToken cancellationToken = default);

    /// <summary>Marks a personal view as the user's default for its table.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="id">The view identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The updated view, or a not-found failure.</returns>
    Task<Result<DataTableViewDto>> SetDefaultUserViewAsync(
        int userId,
        int id,
        CancellationToken cancellationToken = default);

    /// <summary>Creates an export request through its stored procedure.</summary>
    /// <param name="userId">The owner user identifier.</param>
    /// <param name="tableKey">The table identifier.</param>
    /// <param name="payload">The canonical export request payload.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The export acknowledgement.</returns>
    Task<Result<DataTableExportResponseDto>> CreateExportRequestAsync(
        int userId,
        string tableKey,
        ExportRequestPayload payload,
        CancellationToken cancellationToken = default);

    /// <summary>Reads an export request owned by the user.</summary>
    /// <param name="userId">The owner user identifier.</param>
    /// <param name="requestId">The export request identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The export request, or a not-found failure.</returns>
    Task<Result<ExportRequestRecord>> GetExportRequestAsync(
        int userId,
        Guid requestId,
        CancellationToken cancellationToken = default);

    /// <summary>Updates an export request with its processing state and file metadata.</summary>
    /// <param name="requestId">The export request identifier.</param>
    /// <param name="status">The new status (<c>Processing</c>, <c>Completed</c> or <c>Failed</c>).</param>
    /// <param name="filePath">The produced file path.</param>
    /// <param name="fileName">The produced file name.</param>
    /// <param name="errorMessage">The failure message.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A success or failure result.</returns>
    Task<Result> CompleteExportRequestAsync(
        Guid requestId,
        string status,
        string? filePath,
        string? fileName,
        string? errorMessage,
        CancellationToken cancellationToken = default);
}
