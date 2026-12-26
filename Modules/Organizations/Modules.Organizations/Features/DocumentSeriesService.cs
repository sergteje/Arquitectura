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

public sealed class DocumentSeriesService(ICurrentUser currentUser, IDocumentSeriesRepository repository)
{
    public Task<Result<DocumentSeriesDto>> ReadAsync(GetDocumentSeriesQuery query, CancellationToken token) =>
        WithScope(query.OrganizationId, query.FiscalYearId, (actor, year) => repository.ReadAsync(query.OrganizationId, actor, year, token));

    public Task<Result<DocumentSeriesDto>> WriteAsync(SetDocumentSeriesCommand command, CancellationToken token) =>
        WithScope(command.OrganizationId, command.FiscalYearId, (actor, year) =>
            Result<SetDocumentSeriesRequest>.Success(command.Request)
                .Ensure(request => request is not null && IsCanonicalPrefix(request.Prefix)
                    && request.Version is { Length: 16 } version && version.All(Uri.IsHexDigit), () => DocumentSeriesErrors.Invalid())
                .Match(request => repository.WriteAsync(command.OrganizationId, actor, year, request.Prefix!,
                    Convert.FromHexString(request.Version!), token), Failure));

    public static bool IsCanonicalPrefix(string? value) => value is { Length: >= 1 and <= 12 }
        && (char.IsAsciiLetterUpper(value[0]) || char.IsAsciiDigit(value[0]))
        && value.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '-');

    private Task<Result<DocumentSeriesDto>> WithScope(long organizationId, string rawYear,
        Func<int, long, Task<Result<DocumentSeriesDto>>> action) =>
        (currentUser.IsAuthenticated && currentUser.UserId is { } id && id > 0
            ? Result<int>.Success(id) : Result<int>.Failure(CommonErrors.AuthRequired()))
        .Ensure(_ => organizationId > 0, () => OrganizationErrors.ScopeRequired())
        .Match(actor => ParseYear(rawYear).Match(year => action(actor, year), Failure), Failure);

    private static Result<long> ParseYear(string value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && id > 0 && value == id.ToString(CultureInfo.InvariantCulture)
        ? Result<long>.Success(id) : Result<long>.Failure(DocumentSeriesErrors.Invalid());

    private static Task<Result<DocumentSeriesDto>> Failure(Error error) => Task.FromResult(Result<DocumentSeriesDto>.Failure(error));
}

public sealed class GetDocumentSeriesHandler(DocumentSeriesService service) : IRequestHandler<GetDocumentSeriesQuery, DocumentSeriesDto>
{
    public async ValueTask<Result<DocumentSeriesDto, RequestError>> Handle(GetDocumentSeriesQuery request, CancellationToken cancellationToken) =>
        (await service.ReadAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class SetDocumentSeriesHandler(DocumentSeriesService service) : IRequestHandler<SetDocumentSeriesCommand, DocumentSeriesDto>
{
    public async ValueTask<Result<DocumentSeriesDto, RequestError>> Handle(SetDocumentSeriesCommand request, CancellationToken cancellationToken) =>
        (await service.WriteAsync(request, cancellationToken)).ToRequestResult();
}
