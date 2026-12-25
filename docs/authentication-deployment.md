# Authentication deployment checklist

- Browser endpoints use JWT user authentication, without a shared machine credential.
- Configure `ApiKey__Key` for machine endpoints that require it; do not expose it through Vite variables or browser storage.
- The jobs API is opt-in (`Jobs__Api__Enabled=true`). In production provide a separate `Jobs__Api__Key` through the server secret manager. The middleware rejects jobs requests if the configured jobs key equals the general machine key.
- Treat bearer tokens, refresh tokens and machine keys as credentials. Review deployed logs and telemetry in the maintainer's restricted environment, rotate any affected keys, and invalidate sessions where appropriate.
- Verify login, authenticated reads and jobs authorization against the actual deployed configuration before release. Local regression probes do not demonstrate that deployed keys have been rotated or logs reviewed.
