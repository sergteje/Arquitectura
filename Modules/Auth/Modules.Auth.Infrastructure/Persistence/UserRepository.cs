using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.Auth.Domain;
using Modules.Auth.Contracts;
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using ResulTus;
using ResulTus.Extensions;

using Modules.Auth.Errors;

namespace Modules.Auth.Infrastructure.Persistence;

/// <summary>
/// Dapper implementation of <see cref="IUserRepository"/> over the <c>sp_User_*</c> stored procedures.
/// </summary>
/// <param name="connectionFactory">The connection factory.</param>
/// <param name="logger">The logger that records the captured exception with its stack trace.</param>
public sealed class UserRepository(
    IDbConnectionFactory connectionFactory,
    ILogger<UserRepository> logger) : IUserRepository
{
    /// <inheritdoc />
    public async Task<Result<User>> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var loaded = await ExecuteAsync(
            (connection, token) => connection.QueryFirstOrDefaultAsync<User>(
                new CommandDefinition(
                    "sp_User_GetByEmail",
                    new { Email = email },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token)),
            cancellationToken);

        return loaded.Bind(user => user is null
            ? Result<User>.Failure(AuthErrors.UserNotFoundByEmail(email))
            : Result<User>.Success(user));
    }

    /// <inheritdoc />
    public async Task<Result<User>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var loaded = await ExecuteAsync(
            (connection, token) => connection.QueryFirstOrDefaultAsync<User>(
                new CommandDefinition(
                    "sp_User_GetById",
                    new { Id = id },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token)),
            cancellationToken);

        return loaded.Bind(user => user is null
            ? Result<User>.Failure(AuthErrors.UserNotFoundById(id))
            : Result<User>.Success(user));
    }

    /// <inheritdoc />
    public async Task<Result<SessionIdentity>> RotateRefreshTokenAsync(string oldHash, string newHash, DateTime expiresAt,
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAsync(
            (connection, token) => connection.QuerySingleOrDefaultAsync<SessionIdentity>(
                new CommandDefinition("sp_User_RotateRefreshToken", new { OldHash = oldHash, NewHash = newHash, ExpiresAt = expiresAt },
                    commandType: CommandType.StoredProcedure, cancellationToken: token)),
            cancellationToken);
        return result.Bind(user => user is null
            ? Result<SessionIdentity>.Failure(AuthErrors.InvalidRefreshToken())
            : Result<SessionIdentity>.Success(user));
    }

    /// <inheritdoc />
    public Task<Result<bool>> RevokeRefreshTokenAsync(int userId, Guid sessionId, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (connection, token) =>
            await connection.ExecuteScalarAsync<int>(
                new CommandDefinition("sp_User_RevokeRefreshToken", new { UserId = userId, SessionId = sessionId },
                    commandType: CommandType.StoredProcedure, cancellationToken: token)) > 0,
            cancellationToken);

    /// <inheritdoc />
    public async Task<Result<string>> GetActiveSessionPasswordHashAsync(int userId, Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAsync(
            (connection, token) => connection.QuerySingleOrDefaultAsync<string>(
                new CommandDefinition("sp_User_GetActiveSessionPasswordHash", new
                {
                    UserId = userId,
                    SessionId = sessionId
                }, commandType: CommandType.StoredProcedure, cancellationToken: token)),
            cancellationToken);

        return result.Bind(hash => hash is null
            ? Result<string>.Failure(AuthErrors.SessionStale())
            : Result<string>.Success(hash));
    }

    /// <inheritdoc />
    public Task<Result<bool>> ChangePasswordAsync(int userId, Guid sessionId, string expectedPasswordHash,
        string newPasswordHash, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (connection, token) =>
            await connection.ExecuteScalarAsync<int>(
                new CommandDefinition("sp_User_ChangePassword", new
                {
                    UserId = userId,
                    SessionId = sessionId,
                    ExpectedPasswordHash = expectedPasswordHash,
                    PasswordHash = newPasswordHash
                }, commandType: CommandType.StoredProcedure, cancellationToken: token)) == 1,
            cancellationToken);

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<OwnSessionDto>>> GetOwnSessionsAsync(int userId, Guid currentSessionId,
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAsync(
            (connection, token) => connection.QueryAsync<OwnSessionDto>(
                new CommandDefinition("sp_User_ListSessions", new { UserId = userId, CurrentSessionId = currentSessionId },
                    commandType: CommandType.StoredProcedure, cancellationToken: token)),
            cancellationToken);

        // SQL DATETIME2 does not carry a timezone; the contract does.
        return result.Map(sessions => (IReadOnlyList<OwnSessionDto>)sessions
            .Select(session => session with { ExpiresAt = DateTime.SpecifyKind(session.ExpiresAt, DateTimeKind.Utc) }).ToArray());
    }

    /// <inheritdoc />
    public Task<Result<SessionRevocationOutcome>> RevokeOwnSessionsAsync(int userId, Guid currentSessionId,
        SessionRevocationMode mode, Guid? targetSessionId, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (connection, token) => (SessionRevocationOutcome)await connection.ExecuteScalarAsync<int>(
                new CommandDefinition("sp_User_RevokeSessions", new
                {
                    UserId = userId,
                    CurrentSessionId = currentSessionId,
                    Mode = (byte)mode,
                    TargetSessionId = targetSessionId
                }, commandType: CommandType.StoredProcedure, cancellationToken: token)),
            cancellationToken);

    /// <inheritdoc />
    public Task<Result<string?>> IssueAccountTokenAsync(AccountTokenPurpose purpose, string tokenHash, string? email,
        int? userId, Guid? sessionId, CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            (connection, token) => connection.QuerySingleOrDefaultAsync<string>(
                new CommandDefinition("sp_User_IssueAccountToken", new
                {
                    Purpose = (byte)purpose,
                    TokenHash = tokenHash,
                    Email = email,
                    UserId = userId,
                    SessionId = sessionId
                }, commandType: CommandType.StoredProcedure, cancellationToken: token)),
            cancellationToken);

    /// <inheritdoc />
    public Task<Result<bool>> ResetPasswordAsync(string tokenHash, string newPasswordHash, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (connection, token) =>
            await connection.ExecuteScalarAsync<int>(
                new CommandDefinition("sp_User_ResetPassword", new { TokenHash = tokenHash, PasswordHash = newPasswordHash },
                    commandType: CommandType.StoredProcedure, cancellationToken: token)) == 1,
            cancellationToken);

    /// <inheritdoc />
    public Task<Result<bool>> VerifyEmailAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (connection, token) =>
            await connection.ExecuteScalarAsync<int>(
                new CommandDefinition("sp_User_VerifyEmail", new { TokenHash = tokenHash },
                    commandType: CommandType.StoredProcedure, cancellationToken: token)) == 1,
            cancellationToken);

    /// <inheritdoc />
    public Task<Result<User>> CreateAsync(User user, Guid sessionId, string refreshHash, DateTime expiresAt,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            async (connection, token) =>
            {
                var parameters = new
                {
                    user.Email,
                    user.PasswordHash,
                    user.FirstName,
                    user.LastName,
                    user.PhoneNumber,
                    user.CreatedBy,
                    SessionId = sessionId,
                    RefreshTokenHash = refreshHash,
                    ExpiresAt = expiresAt
                };

                user.Id = await connection.ExecuteScalarAsync<int>(
                    new CommandDefinition(
                        "sp_User_Create",
                        parameters,
                        commandType: CommandType.StoredProcedure,
                        cancellationToken: token));

                return user;
            },
            cancellationToken);

    /// <inheritdoc />
    public Task<Result<bool>> StartSessionAsync(User user, string expectedPasswordHash, Guid sessionId,
        string refreshHash, DateTime expiresAt, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (connection, token) =>
            await connection.ExecuteScalarAsync<int>(
                new CommandDefinition("sp_User_StartSession", new
                {
                    UserId = user.Id,
                    ExpectedPasswordHash = expectedPasswordHash,
                    user.PasswordHash,
                    SessionId = sessionId,
                    RefreshTokenHash = refreshHash,
                    ExpiresAt = expiresAt
                }, commandType: CommandType.StoredProcedure, cancellationToken: token)) == 1,
            cancellationToken);

    /// <inheritdoc />
    public async Task<Result<bool>> ExistsAsync(string email, CancellationToken cancellationToken = default)
    {
        var count = await ExecuteAsync(
            (connection, token) => connection.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    "sp_User_Exists",
                    new { Email = email },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token)),
            cancellationToken);

        return count.Map(value => value > 0);
    }

    private async Task<Result<T>> ExecuteAsync<T>(
        Func<DbConnection, CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken) =>
        await Result.TryAsync(
            async token =>
            {
                await using var connection = connectionFactory.CreateConnection();
                return await operation(connection, token);
            },
            ClassifyFailure,
            cancellationToken);

    /// <summary>
    /// Logs the exception with its stack trace, then classifies it into a client-safe error.
    /// </summary>
    /// <param name="exception">The exception captured by <c>Result.TryAsync</c>.</param>
    /// <returns>The classified error.</returns>
    private Error ClassifyFailure(Exception exception)
    {
        logger.LogError(
            exception,
            "A database operation failed in {Repository}.",
            nameof(UserRepository));

        return SqlErrorClassification.Classify(exception);
    }
}
