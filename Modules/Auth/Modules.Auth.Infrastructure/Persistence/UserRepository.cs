using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.Auth.Domain;
using Modules.Auth.Persistence;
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
    public async Task<Result<User>> RotateRefreshTokenAsync(string oldHash, string newHash, DateTime expiresAt,
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAsync(
            (connection, token) => connection.QuerySingleOrDefaultAsync<User>(
                new CommandDefinition("sp_User_RotateRefreshToken", new { OldHash = oldHash, NewHash = newHash, ExpiresAt = expiresAt },
                    commandType: CommandType.StoredProcedure, cancellationToken: token)),
            cancellationToken);
        return result.Bind(user => user is null
            ? Result<User>.Failure(AuthErrors.InvalidRefreshToken())
            : Result<User>.Success(user));
    }

    /// <inheritdoc />
    public Task<Result<bool>> RevokeRefreshTokenAsync(int userId, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async (connection, token) =>
            await connection.ExecuteScalarAsync<int>(
                new CommandDefinition("sp_User_RevokeRefreshToken", new { Id = userId },
                    commandType: CommandType.StoredProcedure, cancellationToken: token)) > 0,
            cancellationToken);

    /// <inheritdoc />
    public Task<Result<User>> CreateAsync(User user, CancellationToken cancellationToken = default) =>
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
                    user.RefreshToken,
                    user.RefreshTokenExpiresAt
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
    public Task<Result<User>> UpdateAsync(User user, CancellationToken cancellationToken = default)
    {
        var parameters = new
        {
            user.Id,
            user.Email,
            user.PasswordHash,
            user.FirstName,
            user.LastName,
            user.PhoneNumber,
            user.IsActive,
            user.RefreshToken,
            user.RefreshTokenExpiresAt,
            user.LastLoginAt,
            user.UpdatedBy
        };

        return ExecuteAsync(
            async (connection, token) =>
            {
                await connection.ExecuteAsync(
                    new CommandDefinition(
                        "sp_User_Update",
                        parameters,
                        commandType: CommandType.StoredProcedure,
                        cancellationToken: token));

                return user;
            },
            cancellationToken);
    }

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
