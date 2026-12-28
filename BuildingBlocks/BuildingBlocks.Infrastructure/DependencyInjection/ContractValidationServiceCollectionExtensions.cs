using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ResulTus;
using ResulTus.Contracts;
using ResulTus.Contracts.Mediator;
using ResulTus.Validation;

namespace BuildingBlocks.Infrastructure.DependencyInjection;

internal static class ValidationFailureErrors
{
    public static RequestError FromValidationErrors(ValidationErrors errors) =>
        new(CommonErrors.ValidationError(), errors);
}

internal sealed class LoggingContractValidationFailureMapper<TRequest, TSuccess>(
    ILogger<LoggingContractValidationFailureMapper<TRequest, TSuccess>> logger)
    : IContractValidationFailureMapper<TRequest, Result<TSuccess, RequestError>>
{
    public Result<TSuccess, RequestError> Map(ValidationErrors errors)
    {
        // Field names only: a rejected value is user input and must never reach the log.
        logger.LogInformation(
            "Validation rejected {RequestName} with {ValidationErrorCount} field errors: {ValidationFields}",
            typeof(TRequest).Name,
            errors.Issues.Count,
            string.Join(", ", errors.Issues.Select(issue => issue.Field).Distinct()));

        return Result<TSuccess, RequestError>.Failure(ValidationFailureErrors.FromValidationErrors(errors));
    }
}

/// <summary>
/// Registers a contract validator for a module request and maps validation failures to
/// <see cref="RequestError"/> while logging the rejected request name and field names.
/// </summary>
public static class ContractValidationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the validator and its logging failure mapper for a request returning
    /// <c>Result&lt;TSuccess, RequestError&gt;</c>.
    /// </summary>
    /// <typeparam name="TRequest">The validated request type.</typeparam>
    /// <typeparam name="TSuccess">The handler success payload.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="validator">The explicit contract validator instance.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddContractRequestValidation<TRequest, TSuccess>(
        this IServiceCollection services,
        IContractValidator<TRequest> validator)
        where TRequest : IRequest<TSuccess>
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(validator);

        services.AddSingleton<IContractValidator<TRequest>>(validator);
        return services.AddLoggingValidationFailureMapper<TRequest, TSuccess>();
    }

    /// <summary>
    /// Registers a singleton validator whose dependencies are resolved from the service provider,
    /// together with the same logging failure mapper as the instance-based registration.
    /// </summary>
    /// <typeparam name="TRequest">The validated request type.</typeparam>
    /// <typeparam name="TSuccess">The handler success payload.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="validatorFactory">The factory for the contract validator.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddContractRequestValidation<TRequest, TSuccess>(
        this IServiceCollection services,
        Func<IServiceProvider, IContractValidator<TRequest>> validatorFactory)
        where TRequest : IRequest<TSuccess>
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(validatorFactory);

        services.AddSingleton<IContractValidator<TRequest>>(validatorFactory);
        return services.AddLoggingValidationFailureMapper<TRequest, TSuccess>();
    }

    /// <summary>
    /// Registers an asynchronous validator and its logging failure mapper for a request returning
    /// <c>Result&lt;TSuccess, RequestError&gt;</c>.
    /// </summary>
    /// <typeparam name="TRequest">The validated request type.</typeparam>
    /// <typeparam name="TSuccess">The handler success payload.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="validator">The explicit contract async validator instance.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddContractAsyncRequestValidation<TRequest, TSuccess>(
        this IServiceCollection services,
        IContractAsyncValidator<TRequest> validator)
        where TRequest : IRequest<TSuccess>
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(validator);

        services.AddSingleton<IContractAsyncValidator<TRequest>>(validator);
        return services.AddLoggingValidationFailureMapper<TRequest, TSuccess>();
    }

    private static IServiceCollection AddLoggingValidationFailureMapper<TRequest, TSuccess>(
        this IServiceCollection services)
        where TRequest : IRequest<TSuccess> =>
        services.AddSingleton<
            IContractValidationFailureMapper<TRequest, Result<TSuccess, RequestError>>,
            LoggingContractValidationFailureMapper<TRequest, TSuccess>>();
}
