using FluentValidation;
using Modules.DataTable.Contracts;

namespace Modules.DataTable.Features.DataTable.Validators;

/// <summary>Validates <see cref="GetDataTableGridDataQuery"/>.</summary>
public sealed class GetDataTableGridDataQueryValidator : AbstractValidator<GetDataTableGridDataQuery>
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
                .Must(sorting => sorting.All(item => item is not null))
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
                .Must(filters => filters.All(item => item is not null))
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

/// <summary>Validates <see cref="GetDataTableDefinitionQuery"/>.</summary>
public sealed class GetDataTableDefinitionQueryValidator : AbstractValidator<GetDataTableDefinitionQuery>
{
    /// <summary>Initializes the validator.</summary>
    public GetDataTableDefinitionQueryValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
    }
}

/// <summary>Validates <see cref="GetDataTableConfigQuery"/>.</summary>
public sealed class GetDataTableConfigQueryValidator : AbstractValidator<GetDataTableConfigQuery>
{
    /// <summary>Initializes the validator.</summary>
    public GetDataTableConfigQueryValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
    }
}

/// <summary>Validates <see cref="SaveDataTableConfigCommand"/>.</summary>
public sealed class SaveDataTableConfigCommandValidator : AbstractValidator<SaveDataTableConfigCommand>
{
    /// <summary>Initializes the validator.</summary>
    public SaveDataTableConfigCommandValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
        RuleFor(x => x.Config).NotNull().WithMessage("Config is required");
        RuleFor(x => x.Config.PageSize)
            .InclusiveBetween(DataTableLimits.MinPageSize, DataTableLimits.MaxPageSize)
            .WithMessage($"PageSize must be between {DataTableLimits.MinPageSize} and {DataTableLimits.MaxPageSize}");
    }
}

/// <summary>Validates <see cref="GetDataTableDataQuery"/>.</summary>
public sealed class GetDataTableDataQueryValidator : AbstractValidator<GetDataTableDataQuery>
{
    /// <summary>Initializes the validator.</summary>
    public GetDataTableDataQueryValidator()
    {
        RuleFor(x => x.TableKey).NotEmpty().WithMessage("TableKey is required");
        RuleFor(x => x.Request.Page).GreaterThan(0).WithMessage("Page must be greater than 0");
        RuleFor(x => x.Request.PageSize)
            .InclusiveBetween(DataTableLimits.MinPageSize, DataTableLimits.MaxPageSize)
            .WithMessage($"PageSize must be between {DataTableLimits.MinPageSize} and {DataTableLimits.MaxPageSize}");
    }
}
