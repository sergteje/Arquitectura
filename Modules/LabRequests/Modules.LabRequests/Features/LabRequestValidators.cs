using Modules.LabRequests.Contracts;
using ResulTus.Contracts;

namespace Modules.LabRequests.Features;

public static class LabRequestRules
{
    public const int MaximumLines = 50;
    public const int MaximumTextLength = 200;
    public const int MaximumNotesLength = 1000;
    public const int MaximumPage = 1_000_000;
    public const int MaximumPageSize = 100;
    public const int MaximumHistoryPageSize = 50;

    public static bool IsText(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= MaximumTextLength;
    public static bool IsDocumentNumber(string? value) => value is null || (value.Length is >= 8 and <= 19
        && value[^7] == '-' && (char.IsAsciiLetterUpper(value[0]) || char.IsAsciiDigit(value[0]))
        && value[..^7].All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '-')
        && value[^6..].All(char.IsAsciiDigit) && value[^6..] != "000000");
    public static bool IsVersion(string? value) => value is { Length: 16 } && value.All(Uri.IsHexDigit);
    public static bool IsLines(List<string?>? lines) => lines is { Count: >= 1 and <= MaximumLines } && lines.All(IsText);
    public static bool IsContent(SaveLabRequestBody? body) => body is not null && IsText(body.Subject)
        && (body.Notes is null || body.Notes.Length <= MaximumNotesLength) && IsLines(body.Lines);
}

public sealed class ListLabRequestsValidator : ContractValidator<ListLabRequestsQuery>
{
    public ListLabRequestsValidator()
    {
        RuleFor(x => x.Page).InclusiveBetween(1, LabRequestRules.MaximumPage);
        RuleFor(x => x.PageSize).InclusiveBetween(1, LabRequestRules.MaximumPageSize);
    }
}

public sealed class GetLabRequestValidator : ContractValidator<GetLabRequestQuery>
{
    public GetLabRequestValidator() => RuleFor(x => x.RequestId).GreaterThan(0);
}

public sealed class GetLabRequestHistoryValidator : ContractValidator<GetLabRequestHistoryQuery>
{
    public GetLabRequestHistoryValidator()
    {
        RuleFor(x => x.RequestId).GreaterThan(0);
        RuleFor(x => x.Page).InclusiveBetween(1, LabRequestRules.MaximumPage);
        RuleFor(x => x.PageSize).InclusiveBetween(1, LabRequestRules.MaximumHistoryPageSize);
    }
}

public sealed class CreateLabRequestValidator : ContractValidator<CreateLabRequestCommand>
{
    public CreateLabRequestValidator()
    {
        RuleFor(x => x.Body).NotNull();
        When(x => x.Body is not null, () =>
        {
            RuleFor(x => x.Body.Subject).NotNull().Must(LabRequestRules.IsText).WithMessage("A subject of 1–200 characters is required.");
            RuleFor(x => x.Body.Notes).Must(notes => notes is null || notes.Length <= LabRequestRules.MaximumNotesLength);
            RuleFor(x => x.Body.Lines).NotNull().Must(LabRequestRules.IsLines).WithMessage("Provide 1–50 nonempty text lines of at most 200 characters.");
            RuleFor(x => x.Body.Version).Must(version => version is null).WithMessage("A new request must not specify a version.");
        });
    }
}

public sealed class UpdateLabRequestValidator : ContractValidator<UpdateLabRequestCommand>
{
    public UpdateLabRequestValidator()
    {
        RuleFor(x => x.RequestId).GreaterThan(0);
        RuleFor(x => x.Body).NotNull();
        When(x => x.Body is not null, () =>
        {
            RuleFor(x => x.Body.Subject).NotNull().Must(LabRequestRules.IsText);
            RuleFor(x => x.Body.Notes).Must(notes => notes is null || notes.Length <= LabRequestRules.MaximumNotesLength);
            RuleFor(x => x.Body.Lines).NotNull().Must(LabRequestRules.IsLines);
            RuleFor(x => x.Body.Version).NotNull().Must(LabRequestRules.IsVersion).WithMessage("An exact 16-hex-character version is required.");
        });
    }
}
