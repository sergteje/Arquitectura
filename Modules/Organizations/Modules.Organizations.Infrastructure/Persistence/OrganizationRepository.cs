using System.Data;
using System.Data.Common;
using System.Globalization;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.Organizations.Contracts;
using Modules.Organizations.Persistence;
using ResulTus;

namespace Modules.Organizations.Infrastructure.Persistence;

public sealed class OrganizationRepository(
    IDbConnectionFactory connectionFactory,
    ILogger<OrganizationRepository> logger) : IOrganizationRepository
{
    public Task<Result<List<OrganizationMembershipDto>>> ListAsync(int userId, CancellationToken cancellationToken) =>
        ExecuteAsync(
            async (connection, token) =>
            {
                var rows = await connection.QueryAsync<OrganizationRow>(new CommandDefinition(
                    "dbo.sp_Organization_ListByUser", new { UserId = userId },
                    commandType: CommandType.StoredProcedure, cancellationToken: token));
                return rows.Select(row => new OrganizationMembershipDto(
                    row.Id.ToString(CultureInfo.InvariantCulture), row.Name)).ToList();
            }, cancellationToken);

    public Task<Result<bool>> HasMembershipAsync(int userId, long organizationId, CancellationToken cancellationToken) =>
        ExecuteAsync(
            (connection, token) => connection.QuerySingleAsync<bool>(new CommandDefinition(
                "dbo.sp_Organization_HasMembership", new { UserId = userId, OrganizationId = organizationId },
                commandType: CommandType.StoredProcedure, cancellationToken: token)), cancellationToken);

    private async Task<Result<T>> ExecuteAsync<T>(Func<DbConnection, CancellationToken, Task<T>> operation, CancellationToken cancellationToken) =>
        await Result.TryAsync(async token =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(token);
            return await operation(connection, token);
        }, ClassifyFailure, cancellationToken);

    private Error ClassifyFailure(Exception exception)
    {
        logger.LogError(exception, "An organization database operation failed.");
        return SqlErrorClassification.Classify(exception);
    }

    private sealed record OrganizationRow(long Id, string Name);
}
