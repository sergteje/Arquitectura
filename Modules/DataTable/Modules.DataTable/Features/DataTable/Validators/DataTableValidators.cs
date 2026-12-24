using System.Text.Json;
using ResulTus.Contracts;
using Modules.DataTable.Contracts;

namespace Modules.DataTable.Features.DataTable.Validators;

/// <summary>Validates <see cref="GetDataTableGridDataQuery"/>.</summary>
public sealed class GetDataTableGridDataQueryValidator : ContractValidator<GetDataTableGridDataQuery>
{
    /// <summary>Initializes the validator.</summary>
    public GetDataTableGridDataQueryValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
        RuleFor(x => x.Request).NotNull().WithMessage("Request is required");

        When(x => x.Request is not null, () =>
        {
            RuleFor(x => x.Request.Page).GreaterThan(0).WithMessage("Page must be greater than 0");
            RuleFor(x => x.Request.PageSize).GreaterThan(0).WithMessage("PageSize must be greater than 0");
            RuleFor(x => x.Request.Search)
                .MaximumLength(DataTableLimits.MaxSearchLength)
                .WithMessage($"Search must be at most {DataTableLimits.MaxSearchLength} characters");
            RuleFor(x => x.Request.GroupBy)
                .Must(groupBy => groupBy is null || groupBy.Count <= DataTableLimits.MaxGroupBy)
                .WithMessage($"At most {DataTableLimits.MaxGroupBy} group columns are allowed");
            When(x => x.Request.GroupBy is not null, () =>
            {
                RuleFor(x => x.Request.GroupBy).Custom((groupBy, context) =>
                {
                    if (groupBy is null)
                    {
                        return;
                    }

                    for (var index = 0; index < groupBy.Count; index += 1)
                    {
                        var item = groupBy[index];
                        if (string.IsNullOrWhiteSpace(item))
                        {
                            context.AddFailure("GroupBy column is required", "Contract.NotEmpty", $"{context.PropertyName}[{index}]");
                        }
                        else if (item.Length > 100)
                        {
                            context.AddFailure("GroupBy column must be at most 100 characters", "Contract.MaximumLength", $"{context.PropertyName}[{index}]");
                        }
                    }
                });
            });
        });

        When(x => x.Request is not null, () =>
        {
            RuleFor(x => x.Request.Sorting).NotNull().WithMessage("Sorting cannot be null");
        });

        When(x => x.Request is not null && x.Request.Sorting is not null, () =>
        {
            RuleFor(x => x.Request.Sorting)
                .Must(sorting => sorting.Count <= DataTableLimits.MaxSorting)
                .WithMessage($"At most {DataTableLimits.MaxSorting} sort entries are allowed");
            RuleFor(x => x.Request.Sorting)
                .Must(sorting => sorting!.All(item => item is not null))
                .WithMessage("Sorting entries must not be null");
            RuleForEach(x => x.Request.Sorting).ChildRules(sorting =>
            {
                sorting.RuleFor(item => item.Id)
                    .NotEmpty().WithMessage("Sorting id is required")
                    .MaximumLength(100).WithMessage("Sorting id must be at most 100 characters");
            });
        });

        When(x => x.Request is not null, () =>
        {
            RuleFor(x => x.Request.Filters).NotNull().WithMessage("Filters cannot be null");
        });

        When(x => x.Request is not null && x.Request.Filters is not null, () =>
        {
            RuleFor(x => x.Request.Filters)
                .Must(filters => filters.Count <= DataTableLimits.MaxFilters)
                .WithMessage($"At most {DataTableLimits.MaxFilters} filters are allowed");
            RuleFor(x => x.Request.Filters)
                .Must(filters => filters!.All(item => item is not null))
                .WithMessage("Filter entries must not be null");
            RuleForEach(x => x.Request.Filters).ChildRules(filter =>
            {
                filter.RuleFor(item => item.Id)
                    .NotEmpty().WithMessage("Filter id is required")
                    .MaximumLength(100).WithMessage("Filter id must be at most 100 characters");
                filter.RuleFor(item => item.Operator)
                    .NotEmpty().WithMessage("Filter operator is required")
                    .MaximumLength(50).WithMessage("Filter operator must be at most 50 characters");
            });
        });
    }
}

/// <summary>Validates <see cref="CreateDataTableExportCommand"/> shape and bounds.</summary>
public sealed class CreateDataTableExportCommandValidator : ContractValidator<CreateDataTableExportCommand>
{
    /// <summary>Initializes the validator.</summary>
    public CreateDataTableExportCommandValidator()
    {
        RuleFor(x => x.Request).NotNull().WithMessage("Request is required");

        When(x => x.Request is not null, () =>
        {
            RuleFor(x => x.Request.Search)
                .MaximumLength(DataTableLimits.MaxSearchLength)
                .WithMessage($"Search must be at most {DataTableLimits.MaxSearchLength} characters");

            When(x => DataTableExportShapeRules.IsQueryShape(x.Request), () =>
            {
                RuleFor(x => x.Request.Page)
                    .NotNull().WithMessage("Page is required")
                    .GreaterThan(0).WithMessage("Page must be greater than 0");
                RuleFor(x => x.Request.PageSize)
                    .NotNull().WithMessage("PageSize is required")
                    .GreaterThan(0).WithMessage("PageSize must be greater than 0");
                RuleFor(x => x.Request.Sorting).NotNull().WithMessage("Sorting cannot be null");

                When(x => x.Request.Sorting is not null, () =>
                {
                    RuleFor(x => x.Request.Sorting)
                        .Must(sorting => sorting!.Count <= DataTableLimits.MaxSorting)
                        .WithMessage($"At most {DataTableLimits.MaxSorting} sort entries are allowed");
                    RuleFor(x => x.Request.Sorting)
                        .Must(sorting => sorting!.All(item => item is not null))
                        .WithMessage("Sorting entries must not be null");
                    RuleForEach(x => x.Request.Sorting).ChildRules(sorting =>
                    {
                        sorting.RuleFor(item => item.Id)
                            .NotEmpty().WithMessage("Sorting id is required")
                            .MaximumLength(100).WithMessage("Sorting id must be at most 100 characters");
                    });
                });

                RuleFor(x => x.Request.Filters).NotNull().WithMessage("Filters cannot be null");

                When(x => x.Request.Filters is not null, () =>
                {
                    RuleFor(x => x.Request.Filters)
                        .Must(DataTableExportShapeRules.IsFilterArray)
                        .WithMessage("Filters must be an array");

                    When(x => DataTableExportShapeRules.IsFilterArray(x.Request.Filters), () =>
                    {
                        RuleFor(x => x.Request.Filters)
                            .Must(filters => DataTableExportShapeRules.FilterArrayCount(filters) <= DataTableLimits.MaxFilters)
                            .WithMessage($"At most {DataTableLimits.MaxFilters} filters are allowed");
                        RuleFor(x => x.Request.Filters)
                            .Must(filters => DataTableExportShapeRules.TryReadFilterArray(filters, out var list)
                                && list is not null
                                && list.All(item => item is not null))
                            .WithMessage("Filter entries must not be null");
                        RuleFor(x => x.Request.Filters)
                            .Must(filters => DataTableExportShapeRules.TryReadFilterArray(filters, out var list)
                                && list is not null
                                && list.All(item => item is not null
                                    && !string.IsNullOrWhiteSpace(item.Id)
                                    && item.Id.Length <= 100
                                    && !string.IsNullOrWhiteSpace(item.Operator)
                                    && item.Operator.Length <= 50))
                            .WithMessage("Filter entries must have a valid id and operator");
                    });
                });
            });

            When(x => !DataTableExportShapeRules.IsQueryShape(x.Request)
                && x.Request.Filters is { } filters
                && filters.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined), () =>
            {
                RuleFor(x => x.Request.Filters)
                    .Must(legacyFilters => legacyFilters is { } value && value.ValueKind == JsonValueKind.Object)
                    .WithMessage("Filters must be an object or array");

                When(x => x.Request.Filters is { } objectFilters && objectFilters.ValueKind == JsonValueKind.Object, () =>
                {
                    RuleFor(x => x.Request.Filters)
                        .Must(legacyFilters => DataTableExportShapeRules.LegacyFilterCount(legacyFilters) <= DataTableLimits.MaxFilters)
                        .WithMessage($"At most {DataTableLimits.MaxFilters} filters are allowed");
                });
            });
        });
    }
}

/// <summary>Validates <see cref="GetDataTableDefinitionQuery"/>.</summary>
public sealed class GetDataTableDefinitionQueryValidator : ContractValidator<GetDataTableDefinitionQuery>
{
    /// <summary>Initializes the validator.</summary>
    public GetDataTableDefinitionQueryValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
    }
}

/// <summary>Validates <see cref="GetDataTablePreferencesQuery"/>.</summary>
public sealed class GetDataTablePreferencesQueryValidator : ContractValidator<GetDataTablePreferencesQuery>
{
    /// <summary>Initializes the validator.</summary>
    public GetDataTablePreferencesQueryValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
    }
}

/// <summary>Validates <see cref="DeleteDataTablePreferencesCommand"/>.</summary>
public sealed class DeleteDataTablePreferencesCommandValidator : ContractValidator<DeleteDataTablePreferencesCommand>
{
    /// <summary>Initializes the validator.</summary>
    public DeleteDataTablePreferencesCommandValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
    }
}

/// <summary>Validates <see cref="SaveDataTablePreferencesCommand"/>.</summary>
public sealed class SaveDataTablePreferencesCommandValidator : ContractValidator<SaveDataTablePreferencesCommand>
{
    /// <summary>Initializes the validator.</summary>
    public SaveDataTablePreferencesCommandValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
        RuleFor(x => x.Request).NotNull().WithMessage("Request is required");

        When(x => x.Request is not null, () =>
        {
            RuleFor(x => x.Request.SchemaVersion).Equal(1).WithMessage("SchemaVersion must be 1");
            RuleFor(x => x.Request.ExpectedRevision)
                .GreaterThanOrEqualTo(0)
                .WithMessage("ExpectedRevision must be zero or greater");
            RuleFor(x => x.Request.Preferences).NotNull().WithMessage("Preferences are required");
        });

        When(x => x.Request is not null && x.Request.Preferences is not null, () =>
        {
            RuleFor(x => x.Request.Preferences!.Columns).NotNull().WithMessage("Columns cannot be null");
            RuleFor(x => x.Request.Preferences!.Sorting).NotNull().WithMessage("Sorting cannot be null");
            RuleFor(x => x.Request.Preferences!.Density).NotEmpty().WithMessage("Density is required");
            RuleFor(x => x.Request.Preferences!.PageSize).GreaterThan(0).WithMessage("PageSize must be greater than 0");
        });

        When(x => x.Request is not null && x.Request.Preferences is not null && x.Request.Preferences!.Columns is not null, () =>
        {
            RuleFor(x => x.Request.Preferences!.Columns)
                .Must(columns => columns!.All(column => column is not null))
                .WithMessage("Column entries must not be null");
            RuleForEach(x => x.Request.Preferences!.Columns).ChildRules(column =>
            {
                column.RuleFor(item => item.Key)
                    .NotEmpty().WithMessage("Column key is required")
                    .MaximumLength(100).WithMessage("Column key must be at most 100 characters");
                column.RuleFor(item => item.Order)
                    .GreaterThanOrEqualTo(0).WithMessage("Column order must be zero or greater");
                column.RuleFor(item => item.Width)
                    .GreaterThan(0).When(item => item.Width.HasValue)
                    .WithMessage("Column width must be greater than 0");
            });
        });

        When(x => x.Request is not null && x.Request.Preferences is not null && x.Request.Preferences!.Sorting is not null, () =>
        {
            RuleFor(x => x.Request.Preferences!.Sorting)
                .Must(sorting => sorting!.All(item => item is not null))
                .WithMessage("Sorting entries must not be null");
            RuleForEach(x => x.Request.Preferences!.Sorting).ChildRules(sorting =>
            {
                sorting.RuleFor(item => item.Id)
                    .NotEmpty().WithMessage("Sorting id is required")
                    .MaximumLength(100).WithMessage("Sorting id must be at most 100 characters");
            });
        });
    }
}

/// <summary>Validates the shared create/update view request shape.</summary>
public sealed class DataTableViewRequestShapeValidator : ContractValidator<SaveDataTableViewRequestDto>
{
    /// <summary>Initializes the validator.</summary>
    public DataTableViewRequestShapeValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required")
            .MaximumLength(100).WithMessage("Name must be at most 100 characters");
        RuleFor(x => x.Description).MaximumLength(500).WithMessage("Description must be at most 500 characters");
        RuleFor(x => x.Configuration).NotNull().WithMessage("Configuration is required");

        When(x => x.Configuration is not null, () =>
        {
            RuleFor(x => x.Configuration!.SchemaVersion).Equal(1).WithMessage("SchemaVersion must be 1");
            RuleFor(x => x.Configuration!.PageSize)
                .GreaterThan(0).When(x => x.Configuration!.PageSize.HasValue)
                .WithMessage("PageSize must be greater than 0");
            RuleFor(x => x.Configuration!.Search)
                .MaximumLength(DataTableLimits.MaxSearchLength)
                .WithMessage($"Search must be at most {DataTableLimits.MaxSearchLength} characters");
            RuleFor(x => x.Configuration!.GroupBy)
                .Must(groupBy => groupBy is null || groupBy.Count <= DataTableLimits.MaxGroupBy)
                .WithMessage($"At most {DataTableLimits.MaxGroupBy} group columns are allowed");
            When(x => x.Configuration!.GroupBy is not null, () =>
            {
                RuleFor(x => x.Configuration!.GroupBy).Custom((groupBy, context) =>
                {
                    if (groupBy is null)
                    {
                        return;
                    }

                    for (var index = 0; index < groupBy.Count; index += 1)
                    {
                        var item = groupBy[index];
                        if (string.IsNullOrWhiteSpace(item))
                        {
                            context.AddFailure("GroupBy column is required", "Contract.NotEmpty", $"{context.PropertyName}[{index}]");
                        }
                        else if (item.Length > 100)
                        {
                            context.AddFailure("GroupBy column must be at most 100 characters", "Contract.MaximumLength", $"{context.PropertyName}[{index}]");
                        }
                    }
                });
            });
        });

        When(x => x.Configuration is not null && x.Configuration!.Filters is not null, () =>
        {
            RuleFor(x => x.Configuration!.Filters)
                .Must(filters => filters!.Count <= DataTableLimits.MaxFilters)
                .WithMessage($"At most {DataTableLimits.MaxFilters} filters are allowed");
            RuleFor(x => x.Configuration!.Filters)
                .Must(filters => filters!.All(filter => filter is not null))
                .WithMessage("Filter entries must not be null");
            RuleForEach(x => x.Configuration!.Filters).ChildRules(filter =>
            {
                filter.RuleFor(item => item.Id).NotEmpty().WithMessage("Filter id is required")
                    .MaximumLength(100).WithMessage("Filter id must be at most 100 characters");
                filter.RuleFor(item => item.Operator).NotEmpty().WithMessage("Filter operator is required")
                    .MaximumLength(50).WithMessage("Filter operator must be at most 50 characters");
            });
        });

        When(x => x.Configuration is not null && x.Configuration!.Sorting is not null, () =>
        {
            RuleFor(x => x.Configuration!.Sorting)
                .Must(sorting => sorting!.Count <= DataTableLimits.MaxSorting)
                .WithMessage($"At most {DataTableLimits.MaxSorting} sort entries are allowed");
            RuleFor(x => x.Configuration!.Sorting)
                .Must(sorting => sorting!.All(item => item is not null))
                .WithMessage("Sorting entries must not be null");
            RuleForEach(x => x.Configuration!.Sorting).ChildRules(sorting =>
            {
                sorting.RuleFor(item => item.Id)
                    .NotEmpty().WithMessage("Sorting id is required")
                    .MaximumLength(100).WithMessage("Sorting id must be at most 100 characters");
            });
        });

        When(x => x.Configuration is not null && x.Configuration!.Columns is not null, () =>
        {
            RuleFor(x => x.Configuration!.Columns)
                .Must(columns => columns!.All(column => column is not null))
                .WithMessage("Column entries must not be null");
            RuleForEach(x => x.Configuration!.Columns).ChildRules(column =>
            {
                column.RuleFor(item => item.Key)
                    .NotEmpty().WithMessage("Column key is required")
                    .MaximumLength(100).WithMessage("Column key must be at most 100 characters");
                column.RuleFor(item => item.Order)
                    .GreaterThanOrEqualTo(0).WithMessage("Column order must be zero or greater");
                column.RuleFor(item => item.Width)
                    .GreaterThan(0).When(item => item.Width.HasValue)
                    .WithMessage("Column width must be greater than 0");
            });
        });
    }
}

/// <summary>Validates <see cref="GetDataTableViewsQuery"/>.</summary>
public sealed class GetDataTableViewsQueryValidator : ContractValidator<GetDataTableViewsQuery>
{
    /// <summary>Initializes the validator.</summary>
    public GetDataTableViewsQueryValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
    }
}

/// <summary>Validates <see cref="GetDataTableViewQuery"/>.</summary>
public sealed class GetDataTableViewQueryValidator : ContractValidator<GetDataTableViewQuery>
{
    /// <summary>Initializes the validator.</summary>
    public GetDataTableViewQueryValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id must be greater than 0");
    }
}

/// <summary>Validates <see cref="CreateDataTableViewCommand"/>.</summary>
public sealed class CreateDataTableViewCommandValidator : ContractValidator<CreateDataTableViewCommand>
{
    /// <summary>Initializes the validator.</summary>
    public CreateDataTableViewCommandValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
        RuleFor(x => x.Request).NotNull().WithMessage("Request is required");
        When(x => x.Request is not null, () =>
            RuleFor(x => x.Request).SetValidator(new DataTableViewRequestShapeValidator()));
    }
}

/// <summary>Validates <see cref="UpdateDataTableViewCommand"/>.</summary>
public sealed class UpdateDataTableViewCommandValidator : ContractValidator<UpdateDataTableViewCommand>
{
    /// <summary>Initializes the validator.</summary>
    public UpdateDataTableViewCommandValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id must be greater than 0");
        RuleFor(x => x.Request).NotNull().WithMessage("Request is required");
        When(x => x.Request is not null, () =>
            RuleFor(x => x.Request).SetValidator(new DataTableViewRequestShapeValidator()));
    }
}

/// <summary>Validates <see cref="DeleteDataTableViewCommand"/>.</summary>
public sealed class DeleteDataTableViewCommandValidator : ContractValidator<DeleteDataTableViewCommand>
{
    /// <summary>Initializes the validator.</summary>
    public DeleteDataTableViewCommandValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id must be greater than 0");
    }
}

/// <summary>Validates <see cref="GetDataTableExportStatusQuery"/>.</summary>
public sealed class GetDataTableExportStatusQueryValidator : ContractValidator<GetDataTableExportStatusQuery>
{
    /// <summary>Initializes the validator.</summary>
    public GetDataTableExportStatusQueryValidator()
    {
        RuleFor(x => x.RequestId).NotEmpty().WithMessage("RequestId is required");
    }
}

/// <summary>Validates <see cref="GetDataTableExportDownloadQuery"/>.</summary>
public sealed class GetDataTableExportDownloadQueryValidator : ContractValidator<GetDataTableExportDownloadQuery>
{
    /// <summary>Initializes the validator.</summary>
    public GetDataTableExportDownloadQueryValidator()
    {
        RuleFor(x => x.RequestId).NotEmpty().WithMessage("RequestId is required");
    }
}

/// <summary>Validates <see cref="SetDefaultDataTableViewCommand"/>.</summary>
public sealed class SetDefaultDataTableViewCommandValidator : ContractValidator<SetDefaultDataTableViewCommand>
{
    /// <summary>Initializes the validator.</summary>
    public SetDefaultDataTableViewCommandValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id must be greater than 0");
    }
}
