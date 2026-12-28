using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Modules.Auth.Contracts;
using Modules.Auth.Features.Auth.Validators;
using Modules.Auth.Infrastructure.Auth;
using Modules.Auth.Infrastructure.Persistence;
using Modules.Auth.Persistence;
using Modules.Auth.Services;

namespace Modules.Auth.Infrastructure.DependencyInjection;

/// <summary>
/// Composition root for the Auth module.
/// </summary>
public static class AuthModuleExtensions
{
    /// <summary>
    /// Registers the Auth module: handlers, validators, persistence, JWT issuing and its options.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddAuthModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services
            .AddContractRequestValidation<LoginCommand, AuthResponse>(new LoginCommandValidator())
            .AddContractRequestValidation<RegisterCommand, AuthResponse>(new RegisterCommandValidator())
            .AddContractRequestValidation<RefreshTokenCommand, RefreshTokenResponse>(
                new RefreshTokenCommandValidator())
            .AddContractRequestValidation<ChangePasswordCommand, Unit>(new ChangePasswordCommandValidator())
            .AddContractRequestValidation<GetOwnSessionsQuery, IReadOnlyList<OwnSessionDto>>(new GetOwnSessionsQueryValidator())
            .AddContractRequestValidation<RevokeOwnSessionsCommand, Unit>(new RevokeOwnSessionsCommandValidator())
            .AddContractRequestValidation<RequestPasswordResetCommand, Unit>(new RequestPasswordResetCommandValidator())
            .AddContractRequestValidation<RequestEmailVerificationCommand, Unit>(new RequestEmailVerificationCommandValidator())
            .AddContractRequestValidation<ResetPasswordCommand, Unit>(new ResetPasswordCommandValidator())
            .AddContractRequestValidation<VerifyEmailCommand, Unit>(new VerifyEmailCommandValidator());

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Key),
                "The 'Jwt:Key' setting is required. Provide it through configuration or the 'Jwt__Key' environment variable.")
            .ValidateOnStart();

        services.AddOptions<AccountRecoveryOptions>()
            .Bind(configuration.GetSection(AccountRecoveryOptions.SectionName))
            .Validate(options => !options.Enabled || options.HasTrustedOrigin(), "Account recovery requires a trusted HTTPS or loopback frontend origin.")
            .Validate<IHostEnvironment>((options, environment) => !options.Enabled || environment.IsDevelopment(),
                "Account recovery is enabled only in the Development environment.")
            .ValidateOnStart();

        services.AddSingleton<AccountRecoveryWorker>();
        services.AddSingleton<IAccountRecoveryRequests>(provider => provider.GetRequiredService<AccountRecoveryWorker>());
        services.AddHostedService<AccountRecoveryWorker>(provider => provider.GetRequiredService<AccountRecoveryWorker>());

        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IUserRepository, UserRepository>();

        return services;
    }
}
