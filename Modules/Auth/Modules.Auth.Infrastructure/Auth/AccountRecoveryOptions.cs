namespace Modules.Auth.Infrastructure.Auth;

/// <summary>Explicit development-only account-link delivery configuration.</summary>
public sealed class AccountRecoveryOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Auth:AccountRecovery";

    /// <summary>Opt-in; anonymous requests receive the same response when disabled.</summary>
    public bool Enabled { get; set; }

    /// <summary>Trusted frontend origin, never derived from a request header.</summary>
    public string FrontendOrigin { get; set; } = "http://localhost:5173";

    internal bool HasTrustedOrigin() =>
        Uri.TryCreate(FrontendOrigin, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
        && uri.UserInfo.Length == 0 && uri.AbsolutePath == "/" && uri.Query.Length == 0 && uri.Fragment.Length == 0;
}
