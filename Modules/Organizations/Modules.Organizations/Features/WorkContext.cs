using System.Globalization;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Organizations.Features;

public sealed class WorkContext(ICurrentUser currentUser, IWorkContextRepository repository)
{
    public Task<Result<WorkContextDto>> ReadAsync(long organizationId, CancellationToken token) =>
        ExecuteAsync(organizationId, new("read"), token);

    public Task<Result<WorkContextDto>> MutateAsync(long organizationId, WorkContextMutation mutation, CancellationToken token) =>
        Result.Success().Ensure(() => mutation.Action != "read", () => OrganizationErrors.InvalidWorkContext())
            .Match(() => ExecuteAsync(organizationId, mutation, token), error => Task.FromResult(Result<WorkContextDto>.Failure(error)));

    private Task<Result<WorkContextDto>> ExecuteAsync(long organizationId, WorkContextMutation mutation, CancellationToken token) =>
        (currentUser.IsAuthenticated && currentUser.UserId is { } actorId && actorId > 0
            ? Result<int>.Success(actorId) : Result<int>.Failure(CommonErrors.AuthRequired()))
        .Ensure(_ => organizationId > 0, () => OrganizationErrors.ScopeRequired())
        .Match(actor => Parse(mutation).Match(operation => repository.ExecuteAsync(organizationId, actor, operation, token),
            error => Task.FromResult(Result<WorkContextDto>.Failure(error))),
            error => Task.FromResult(Result<WorkContextDto>.Failure(error)));

    public static Result<WorkContextOperation> Parse(WorkContextMutation input)
    {
        static long? Id(string? text) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            && value > 0 && value.ToString(CultureInfo.InvariantCulture) == text ? value : null;
        static bool ValidId(string? original, long? parsed) => original is null || parsed.HasValue;
        var branch = Id(input.BranchId); var center = Id(input.WorkCenterId); var year = Id(input.FiscalYearId);
        var period = Id(input.PeriodId); var request = Id(input.RequestId);
        var name = input.Name?.Trim();
        var named = name is { Length: > 0 and <= 100 };
        var dated = input.StartsOn.HasValue && input.EndsOn.HasValue && input.StartsOn <= input.EndsOn;
        var version = input.ExpectedVersion is { Length: 16 } raw && raw.All(Uri.IsHexDigit) ? Convert.FromHexString(raw) : null;
        var valid = input.Action switch
        {
            "read" => true,
            "branch" => named,
            "center" => named && branch.HasValue,
            "year" => named && dated,
            "period" => named && dated && year.HasValue,
            "close" or "reopen" => year.HasValue && period.HasValue,
            "grant" or "revoke" => branch.HasValue && input.TargetUserId is > 0,
            "assign" => branch.HasValue && center.HasValue && year.HasValue && period.HasValue && request.HasValue
                && input.DocumentDate.HasValue && version is not null,
            _ => false
        };
        return Result<WorkContextOperation>.Success(new WorkContextOperation(input.Action ?? "", name, branch, center, year, period, input.StartsOn,
                input.EndsOn, input.TargetUserId, request, input.DocumentDate, version))
            .Ensure(_ => valid && ValidId(input.BranchId, branch) && ValidId(input.WorkCenterId, center)
                && ValidId(input.FiscalYearId, year) && ValidId(input.PeriodId, period) && ValidId(input.RequestId, request),
                () => OrganizationErrors.InvalidWorkContext());
    }
}

public sealed class ReadWorkContextHandler(WorkContext context) : IRequestHandler<ReadWorkContextQuery, WorkContextDto>
{
    public async ValueTask<Result<WorkContextDto, RequestError>> Handle(ReadWorkContextQuery request, CancellationToken token) =>
        (await context.ReadAsync(request.OrganizationId, token)).ToRequestResult();
}

public sealed class MutateWorkContextHandler(WorkContext context) : IRequestHandler<MutateWorkContextCommand, WorkContextDto>
{
    public async ValueTask<Result<WorkContextDto, RequestError>> Handle(MutateWorkContextCommand request, CancellationToken token) =>
        (await context.MutateAsync(request.OrganizationId, request.Request, token)).ToRequestResult();
}
