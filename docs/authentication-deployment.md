# Authentication deployment checklist

The maintainer confirmed that Arquitectura currently runs only in development and CI. There is no deployed production environment to review or rotate credentials for. The code-level checks run in CI against disposable services, including a Production-configured host with real SQL/Redis login, authenticated reads and jobs authorization. Repeat the operational checks below before enabling a real deployment.

- Browser endpoints use JWT user authentication, without a shared machine credential. Configure `ApiKey__Key` for machine endpoints that require it; do not expose it through Vite variables or browser storage.
- The jobs API is opt-in (`Jobs__Api__Enabled=true`). In production provide a separate `Jobs__Api__Key` through the server secret manager. The middleware rejects jobs requests if the configured jobs key equals the general machine key.
- HTTP body diagnostics are Development-only at Debug, and skip authentication endpoints, jobs endpoints and requests bearing a machine key in every environment. Raw query strings are never included in these diagnostics; recognized credential aliases are masked. Audit method/path/outcome remains available independently.
- Before a production release, verify login and authenticated browser requests without a machine key, jobs rejection for anonymous/general-key callers, and approved jobs access using the separately provisioned credential.
- Review deployed logs and telemetry in the maintainer's restricted environment: use a disposable synthetic marker rather than copying live credentials, inspect application logs, reverse-proxy logs and trace attributes for credential disclosure (including query strings, headers and bodies), and keep raw request logging disabled. Never paste logs or credential values into issues.
- Only if a real credential was exposed or an old example value was reused, rotate the affected key through the deployment secret manager and invalidate affected sessions as appropriate. Do not rotate credentials merely because a historical placeholder was flagged.

Local and CI regression probes demonstrate application behavior, not the contents of any future deployed log sink.

## Authenticated password changes

The account toolbar calls `POST /api/auth/change-password` with the signed bearer
and the current/new password, under the existing auth rate limiter and password
policy (minimum eight characters). The current verifier is loaded only from an
active account and active signed session. The stored procedure compares the
verified hash under an exclusive user-row lock, rechecks the signed session,
updates the hash and deletes every refresh session in one transaction. Login,
refresh rotation and logout share the user-before-session lock order. Rotation
first uses an advisory nonlocking owner lookup only to avoid index/cluster
lock inversion; the active owner, exact hash and expiry are checked again
inside the locked transaction. A missing advisory owner is rejected; a login verified
against the old hash cannot create a session after the change commits. An
already-existing refresh credential, including one rotated concurrently, is
revoked. The browser clears its local session on success.

Existing access JWTs are not globally checked against SQL on ordinary requests;
they remain valid until their configured expiration. Password change itself
requires a live signed session, so an old bearer cannot make another credential
change. The screen does not promise immediate global access-token invalidation.
The existing auth diagnostics exclusion applies to the password change route;
never add submitted credentials, hashes, or tokens to telemetry.

## Own-session administration

The account toolbar lists only the authenticated user's active refresh sessions:
an opaque identifier required for individual revocation, the UTC refresh expiry,
and which entry matches the signed session. The UI abbreviates noncurrent
identifiers. Individual revocation carries the opaque identifier only in the
Auth request body, excluded from body diagnostics; it never enters the audited URL.
The response includes no user ID/email, refresh/access credential,
hash, IP address, user-agent or device fingerprint.

The list and mutations check that both the account and its signed session still
exist and are active. A user-first SQL lock serializes list and revocation with
login, rotation and password change. The target session is checked server-side
against the authenticated owner; missing, expired and foreign targets receive
the same 404. Revoking others preserves the caller; revoking all or the current
session clears the browser's local authentication state. Existing access JWTs
are not checked globally; their normal configured expiry still applies. These
operations revoke existing refresh sessions at commit and do not prohibit a
fresh login using valid account credentials afterward.
## Account recovery and email verification (lab only)

The account recovery routes are under the existing Auth rate limiter. Configure
`Auth__AccountRecovery__Enabled=true` only in Development, with a trusted
`Auth__AccountRecovery__FrontendOrigin` (HTTPS or HTTP loopback; no path,
query, fragment or user information). The default is disabled. User requests
receive the same 202 acknowledgement for an unknown/disabled account, a
disabled capability, a full queue, or a request that later fails delivery.
A syntactically invalid email still receives normal validation problems.

The existing `IEmailSender` is reused. CI uses an in-process fake mailbox
and real SQL; the concrete MailKit sender is accepted only with loopback SMTP
and synthetic `.invalid` recipients for this lab. Do not configure production
delivery, forward these messages, or send account links to real users.
No mail is sent in the normal disabled configuration.

A bounded in-process queue decouples account lookup and delivery from the
anonymous request. It is intentionally ephemeral: a crash, saturation or
SMTP failure can discard a request. The user can retry after the one-minute
per-account/purpose cooldown. The queue is not Hangfire and never puts raw
account tokens in durable jobs or SQL. A random 256-bit token is emitted
only in the test/local email and link fragment. The database stores a SHA-256
verifier, purpose, exact email fingerprint and expiry (15 minutes for reset,
24 hours for verification), not the raw token. Tokens of the same purpose
replace earlier links. Password change invalidates pending reset links;
a successful reset atomically consumes its token, updates the password and
revokes all refresh sessions. Verification atomically consumes its own token
and only changes `EmailConfirmed`; existing accounts are not forced to verify
before signing in. The public user projection adds the informational
`emailConfirmed` property without modifying login requirements.

The browser removes the token fragment immediately and uses it only in memory
for the POST. Links are constructed from the configured origin, not Host or
Forwarded-Host headers. An already-issued access JWT retains its existing
expiration; refresh and sensitive password changes reject the revoked session.
