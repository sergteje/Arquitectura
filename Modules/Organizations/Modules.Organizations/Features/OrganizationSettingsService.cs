using System.Globalization;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Organizations.Features;

public sealed class OrganizationSettingsService(ICurrentUser currentUser, IOrganizationSettingsRepository repository)
{
    public Task<Result<OrganizationSettingsDto>> ReadAsync(GetOrganizationSettingsQuery query, CancellationToken token) =>
        WithScope(query.OrganizationId, query.BranchId, (actor, branch) => repository.ReadAsync(query.OrganizationId, actor, branch, token));

    public Task<Result<OrganizationSettingsDto>> WriteAsync(SetOrganizationSettingsCommand command, CancellationToken token) =>
        WithScope(command.OrganizationId, command.BranchId, (actor, branch) =>
            Result<SetOrganizationSettingsRequest>.Success(command.Request)
                .Ensure(request => request is not null && request.Version is { Length: 16 } version && version.All(Uri.IsHexDigit)
                    && request.DefaultPageSize is null or (>= 10 and <= 100), () => OrganizationSettingsErrors.Invalid())
                .Match(request => repository.WriteAsync(command.OrganizationId, actor, branch, Convert.FromHexString(request.Version!),
                    request.ImportEnabled, request.DefaultPageSize, token), Failure));

    private Task<Result<OrganizationSettingsDto>> WithScope(long organizationId, string? rawBranch,
        Func<int, long?, Task<Result<OrganizationSettingsDto>>> action) =>
        (currentUser.IsAuthenticated && currentUser.UserId is { } id && id > 0
            ? Result<int>.Success(id) : Result<int>.Failure(CommonErrors.AuthRequired()))
        .Ensure(_ => organizationId > 0, () => OrganizationErrors.ScopeRequired())
        .Match(actor => ParseBranch(rawBranch).Match(branch => action(actor, branch), Failure), Failure);

    private static Result<long?> ParseBranch(string? value) =>
        value is null ? Result<long?>.Success(null) :
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && id > 0 && value == id.ToString(CultureInfo.InvariantCulture)
        ? Result<long?>.Success(id) : Result<long?>.Failure(OrganizationSettingsErrors.Invalid());

    private static Task<Result<OrganizationSettingsDto>> Failure(Error error) =>
        Task.FromResult(Result<OrganizationSettingsDto>.Failure(error));
}
