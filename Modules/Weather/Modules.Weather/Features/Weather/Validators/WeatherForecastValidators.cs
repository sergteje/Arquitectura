using ResulTus.Contracts;
using Modules.Weather.Contracts;
using Modules.Weather.Features.Weather;

namespace Modules.Weather.Features.Weather.Validators;

/// <summary>Validates <see cref="CreateWeatherForecastCommand"/>.</summary>
public sealed class CreateWeatherForecastCommandValidator : ContractValidator<CreateWeatherForecastCommand>
{
    /// <summary>Initializes the validator.</summary>
    /// <param name="timeProvider">The UTC clock used when validating each request.</param>
    public CreateWeatherForecastCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.Request.Date)
            .NotEmpty().WithMessage("Date is required")
            .Must(date => date >= DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime))
            .WithMessage("Date cannot be in the past");

        RuleFor(x => x.Request.TemperatureC)
            .InclusiveBetween(-100, 100).WithMessage("Temperature must be between -100 and 100 C");

        RuleFor(x => x.Request.Summary)
            .NotEmpty().WithMessage("Summary is required")
            .MaximumLength(500).WithMessage("Summary cannot exceed 500 characters");
    }
}

/// <summary>Validates <see cref="UpdateWeatherForecastCommand"/>.</summary>
public sealed class UpdateWeatherForecastCommandValidator : ContractValidator<UpdateWeatherForecastCommand>
{
    /// <summary>Initializes the validator.</summary>
    public UpdateWeatherForecastCommandValidator()
    {
        RuleFor(x => x.Id)
            .GreaterThan(0).WithMessage("Id must be greater than 0");

        RuleFor(x => x.ExpectedVersion)
            .NotEmpty().WithMessage("ExpectedVersion is required")
            .Must(WeatherVersion.IsValid).WithMessage("ExpectedVersion must contain exactly 16 hexadecimal characters");

        RuleFor(x => x.Request.Date)
            .NotEmpty().WithMessage("Date is required");

        RuleFor(x => x.Request.TemperatureC)
            .InclusiveBetween(-100, 100).WithMessage("Temperature must be between -100 and 100 C");

        RuleFor(x => x.Request.Summary)
            .NotEmpty().WithMessage("Summary is required")
            .MaximumLength(500).WithMessage("Summary cannot exceed 500 characters");
    }
}

/// <summary>Validates <see cref="GetWeatherForecastQuery"/>.</summary>
public sealed class GetWeatherForecastQueryValidator : ContractValidator<GetWeatherForecastQuery>
{
    /// <summary>Initializes the validator.</summary>
    public GetWeatherForecastQueryValidator()
    {
        RuleFor(x => x.Pagination.Page)
            .GreaterThan(0).WithMessage("Page must be greater than 0");

        RuleFor(x => x.Pagination.PageSize)
            .InclusiveBetween(1, 100).WithMessage("PageSize must be between 1 and 100");
    }
}

/// <summary>Validates a delete command before persistence.</summary>
public sealed class DeleteWeatherForecastCommandValidator : ContractValidator<DeleteWeatherForecastCommand>
{
    /// <summary>Initializes the validator.</summary>
    public DeleteWeatherForecastCommandValidator()
    {
        RuleFor(x => x.ExpectedVersion)
            .NotEmpty().WithMessage("ExpectedVersion is required")
            .Must(WeatherVersion.IsValid).WithMessage("ExpectedVersion must contain exactly 16 hexadecimal characters");
    }
}

