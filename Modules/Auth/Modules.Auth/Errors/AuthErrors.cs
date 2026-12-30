using ResulTus;

namespace Modules.Auth.Errors;

/// <summary>Errors owned by the Auth module.</summary>
[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class AuthErrors
{
    /// <summary>The credentials do not match a user.</summary>
    /// <returns>An unauthorized error.</returns>
    [ErrorFactory("AUTH_INVALID_CREDENTIALS", ErrorType.Unauthorized, "Invalid email or password")]
    public static partial Error InvalidCredentials();

    /// <summary>The account is disabled.</summary>
    /// <returns>A forbidden error.</returns>
    [ErrorFactory("AUTH_ACCOUNT_DISABLED", ErrorType.Forbidden, "Account is disabled")]
    public static partial Error AccountDisabled();

    /// <summary>Checking whether the user exists failed.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("AUTH_LOOKUP_FAILED", ErrorType.Failure, "Error checking user existence")]
    public static partial Error LookupFailed();

    /// <summary>The e-mail is already registered.</summary>
    /// <returns>A conflict error.</returns>
    [ErrorFactory("AUTH_EMAIL_EXISTS", ErrorType.Conflict, "Email already registered")]
    public static partial Error EmailExists();

    /// <summary>Creating the user failed.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("AUTH_CREATE_FAILED", ErrorType.Failure, "Failed to create user")]
    public static partial Error CreateFailed();

    /// <summary>Updating the user failed.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("AUTH_UPDATE_FAILED", ErrorType.Failure, "Failed to update user")]
    public static partial Error UpdateFailed();

    /// <summary>The refresh token is not valid.</summary>
    /// <returns>An unauthorized error.</returns>
    [ErrorFactory("AUTH_INVALID_REFRESH_TOKEN", ErrorType.Unauthorized, "Invalid refresh token")]
    public static partial Error InvalidRefreshToken();

    /// <summary>The user owning the refresh token does not exist.</summary>
    /// <returns>An unauthorized error.</returns>
    [ErrorFactory("AUTH_USER_NOT_FOUND", ErrorType.Unauthorized, "User not found")]
    public static partial Error UserNotFound();

    /// <summary>The refresh token expired or was rotated.</summary>
    /// <returns>An unauthorized error.</returns>
    [ErrorFactory("AUTH_REFRESH_TOKEN_EXPIRED", ErrorType.Unauthorized, "Refresh token expired")]
    public static partial Error RefreshTokenExpired();

    /// <summary>Logging out failed.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("AUTH_LOGOUT_FAILED", ErrorType.Failure, "Failed to logout")]
    public static partial Error LogoutFailed();

    /// <summary>The submitted current password is incorrect.</summary>
    [ErrorFactory("AUTH_CURRENT_PASSWORD_INCORRECT", ErrorType.Validation, "Current password is incorrect")]
    public static partial Error CurrentPasswordIncorrect();

    /// <summary>The replacement password must differ from the current password.</summary>
    [ErrorFactory("AUTH_PASSWORD_UNCHANGED", ErrorType.Validation, "Choose a different password")]
    public static partial Error PasswordUnchanged();

    /// <summary>The authenticated session or verified credential is no longer current.</summary>
    [ErrorFactory("AUTH_SESSION_STALE", ErrorType.Unauthorized, "Sign in again")]
    public static partial Error SessionStale();

    /// <summary>The own-session target is missing, expired, or belongs to another account.</summary>
    [ErrorFactory("AUTH_SESSION_UNAVAILABLE", ErrorType.NotFound, "Session is unavailable")]
    public static partial Error SessionUnavailable();

    /// <summary>The session revocation scope or target is invalid.</summary>
    [ErrorFactory("AUTH_SESSION_REQUEST_INVALID", ErrorType.Validation, "Invalid session revocation request")]
    public static partial Error SessionRequestInvalid();

    /// <summary>The persistence contract returned an unexpected revocation outcome.</summary>
    [ErrorFactory("AUTH_SESSION_REVOCATION_UNEXPECTED", ErrorType.Unexpected, "Session revocation failed")]
    public static partial Error SessionRevocationUnexpected();

    /// <summary>An account-action token was invalid, expired or already consumed.</summary>
    [ErrorFactory("AUTH_ACCOUNT_TOKEN_INVALID", ErrorType.Validation, "The account link is invalid or expired")]
    public static partial Error AccountTokenInvalid();

    /// <summary>An account-link transport failure; only the safe exception type is retained.</summary>
    [ErrorFactory("AUTH_ACCOUNT_DELIVERY_FAILED", ErrorType.Failure, "Account-link delivery failed ({failureType}).")]
    public static partial Error AccountDeliveryFailed(string failureType);

    /// <summary>An unexpected account-link worker fault.</summary>
    [ErrorFactory("AUTH_ACCOUNT_DELIVERY_UNEXPECTED", ErrorType.Unexpected, "Account-link worker encountered an unexpected failure ({failureType}).")]
    public static partial Error AccountDeliveryUnexpected(string failureType);

    /// <summary>No user matches the e-mail.</summary>
    /// <param name="email">The e-mail that was searched.</param>
    /// <returns>A not-found error.</returns>
    [ErrorFactory("USER_NOT_FOUND", ErrorType.NotFound, "User with email '{email}' was not found")]
    public static partial Error UserNotFoundByEmail(string email);

    /// <summary>No user matches the identifier.</summary>
    /// <param name="id">The identifier that was searched.</param>
    /// <returns>A not-found error.</returns>
    [ErrorFactory("USER_NOT_FOUND_BY_ID", ErrorType.NotFound, "User with id '{id}' was not found")]
    public static partial Error UserNotFoundById(int id);
}
