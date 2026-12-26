using System.Data;
using System.Text.Json;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.Notifications.Contracts;
using Modules.Notifications.Errors;
using Modules.Notifications.Persistence;
using ResulTus;

namespace Modules.Notifications.Infrastructure.Persistence;

public sealed class OrganizationNotificationRepository(IDbConnectionFactory connectionFactory,
    ILogger<OrganizationNotificationRepository> logger) : IOrganizationNotificationRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public Task<Result<NotificationConsumptionDto>> ConsumeRequestEventAsync(Guid eventId, Guid leaseId, CancellationToken token) =>
        ExecuteAsync<NotificationConsumptionDto>("dbo.sp_OrganizationNotifications_ConsumeRequestEvent",
            new { EventId = eventId, LeaseId = leaseId }, token);

    public Task<Result<OrganizationNotificationPageDto>> ListAsync(long organizationId, int actorUserId, long? beforeId, int limit, CancellationToken token) =>
        ExecuteAsync<OrganizationNotificationPageDto>("dbo.sp_OrganizationNotifications_Read",
            new { OrganizationId = organizationId, ActorUserId = actorUserId, BeforeId = beforeId, Limit = limit }, token);

    public Task<Result<bool>> MarkReadAsync(long organizationId, int actorUserId, long notificationId, CancellationToken token) =>
        ExecuteAsync<bool>("dbo.sp_OrganizationNotifications_MarkRead",
            new { OrganizationId = organizationId, ActorUserId = actorUserId, NotificationId = notificationId }, token);

    public Task<Result<bool>> CheckScopeAsync(long organizationId, int actorUserId, CancellationToken token) =>
        ExecuteAsync<bool>("dbo.sp_OrganizationNotifications_CheckScope",
            new { OrganizationId = organizationId, ActorUserId = actorUserId }, token);

    private async Task<Result<T>> ExecuteAsync<T>(string procedure, object parameters, CancellationToken cancellationToken)
    {
        var result = await Result.TryAsync(async token =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(token);
            var row = await connection.QuerySingleAsync<InboxRow>(new CommandDefinition(procedure, parameters,
                commandType: CommandType.StoredProcedure, cancellationToken: token));
            if (row.Status != 0)
                return Result<T>.Failure(row.Status switch
                {
                    1 => OrganizationNotificationErrors.OrganizationNotAvailable(),
                    2 => OrganizationNotificationErrors.Forbidden(),
                    3 => OrganizationNotificationErrors.NotFound(),
                    4 => OrganizationNotificationErrors.Invalid(),
                    6 => OrganizationNotificationErrors.LeaseLost(),
                    7 => OrganizationNotificationErrors.SourceInvalid(),
                    _ => throw new InvalidOperationException("Unknown organization inbox status.")
                });

            var payload = JsonSerializer.Deserialize<T>(row.Payload ?? throw new InvalidOperationException("Missing inbox response."), JsonOptions);
            if (payload is null || payload is OrganizationNotificationPageDto page &&
                (page.Items is null || page.Items.Any(item => item is null)))
                throw new InvalidOperationException("Invalid organization inbox response.");
            return Result<T>.Success(payload);
        }, ClassifyFailure, cancellationToken);
        return result.Match(value => value, error => Result<T>.Failure(error));
    }

    private Error ClassifyFailure(Exception exception)
    {
        var error = SqlErrorClassification.Classify(exception);
        // No source IDs, query params or payload/exception messages in inbox diagnostics.
        logger.LogError("An organization notification database operation failed ({ErrorCode}, {ExceptionType}).",
            error.Code, exception.GetType().Name);
        return error;
    }

    private sealed record InboxRow(int Status, string? Payload);
}
