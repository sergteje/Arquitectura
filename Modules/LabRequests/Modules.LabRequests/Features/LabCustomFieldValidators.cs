using Modules.LabRequests.Contracts;
using ResulTus.Contracts;

namespace Modules.LabRequests.Features;

// Transport shape and scope only. Schema semantics and stable domain errors
// remain in the Result service and, authoritatively, locked SQL.
public sealed class GetLabCustomFieldSchemaValidator : ContractValidator<GetLabCustomFieldSchemaQuery>
{
    public GetLabCustomFieldSchemaValidator() => RuleFor(x => x.OrganizationId).GreaterThan(0);
}

public sealed class CreateLabCustomFieldValidator : ContractValidator<CreateLabCustomFieldCommand>
{
    public CreateLabCustomFieldValidator()
    {
        RuleFor(x => x.OrganizationId).GreaterThan(0);
        RuleFor(x => x.Body).NotNull();
    }
}

public sealed class UpdateLabCustomFieldValidator : ContractValidator<UpdateLabCustomFieldCommand>
{
    public UpdateLabCustomFieldValidator()
    {
        RuleFor(x => x.OrganizationId).GreaterThan(0);
        RuleFor(x => x.FieldId).GreaterThan(0);
        RuleFor(x => x.Body).NotNull();
    }
}
