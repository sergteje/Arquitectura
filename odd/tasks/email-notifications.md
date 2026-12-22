# Failure alert emails (Notifications)

Objective. Send structured emails for actionable failures (ErrorType Failure/Unexpected/Timeout and
HTTP 5xx) through MailKit/MimeKit, enqueued as a Hangfire job, deduplicated per failure key with a
time window and an occurrence count, behind a kill switch. Branch `feat/email-notifications`.
Test runner: `dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release`.

## Specs

- **S1 — Kill switch and configuration.** `Notifications:Email:Enabled` (default `false`) is the kill
  switch: when false no job is enqueued and no SMTP client is created. Options: `Host`, `Port`
  (default `587`), `UserName`, `Password`, `From`, `Recipients` (string array),
  `DeduplicationWindowMinutes` (default `15`). Secrets come from environment/user secrets; nothing
  secret in `appsettings.json`.
- **S2 — Observation points.** Failed mediator results with `ErrorType.Failure`, `ErrorType.Timeout`
  or `ErrorType.Unexpected` are observed in `LoggingBehavior` (non-actionable 4xx categories are
  ignored). Unhandled exceptions that answer 5xx are observed in `GlobalExceptionHandler` (4xx
  mapped exceptions are ignored). Sending never runs on the request path: the observer only enqueues
  `SendFailureAlertJob` through `IFailureAlertQueue`; any enqueue failure is logged and swallowed.
- **S3 — Deduplication.** Key = `(Error.Code, first stack frame)`; result failures without a stack
  use the request name/HTTP source as the second component. Within the window only the first
  occurrence is sent; later occurrences are suppressed and counted. The next alert after the window
  reports `Occurrences since previous alert = suppressed + 1` and resets the counter. In-memory
  per instance (single-instance MVP, documented).
- **S4 — Content and privacy.** The email includes only structured metadata: error code/type, source,
  first stack frame, HTTP method/path, user id, correlation id, trace id, timestamp and occurrence
  count. Never request/response bodies, tokens, validation values or exception messages.
- **S5 — Templates and transport.** Embedded HTML and plain-text templates rendered by a placeholder
  renderer (`{{Placeholder}}`, HTML-encoded in HTML); `IEmailSender` abstraction with MailKit SMTP
  implementation (`SecureSocketOptions.Auto`, optional auth); `SendFailureAlertJob` has automatic
  Hangfire retries and throws on send failure so failures are visible.
- **S6 — Docs.** `DEPLOYMENT.md` documents `Notifications:Email:*`; `ROADMAP.md` item 2 records the
  delivered error-alert slice and the remaining job-event slice; `appsettings.json` ships the
  non-secret defaults.

## Tasks

| ID | Specs | Route | Status | Commit |
| --- | --- | --- | --- | --- |
| T1 | S1, S2, S3, S4, S5 | inline | done | `afab193` |
| T2 | S6 | inline | done | `afab193` |

## Log

- L1 (user request, verbatim): "2. Podemos meterlo."
- L2 — Implemented failure alert emails: `IFailureAlertQueue`/`FailureAlert` in `BuildingBlocks.Abstractions.Notifications`; `EmailNotificationOptions`, `FailureAlertEmail`, `FailureAlertDeduplicator`, `EmailTemplateRenderer`, `IEmailSender`/`SmtpEmailSender`, `NullFailureAlertQueue`, embedded HTML/text templates in `BuildingBlocks.Infrastructure.Notifications`; `HangfireFailureAlertQueue`, `SendFailureAlertJob`, `AddFailureAlertEmails` registration in `Arquitectura.Host/Web/Notifications`; observation in `LoggingBehavior` (actionable failed results) and `GlobalExceptionHandler` (5xx only); `appsettings.json` non-secret defaults; docs in `DEPLOYMENT.md` and `ROADMAP.md`. Fixed DI lifetime (singleton queue with scope factory) after endpoint tests exposed the scoped-in-singleton validation. Checks: Release build 0 warnings/0 errors, 443/443 tests. Also fixed malformed `Arquitectura.Database.sqlproj` (`c0d7841`: orphan fragments left by the T12 legacy-proc removal made Visual Studio fail to open the project; XML now valid and every disk SQL file is declared). Risk: item 2 (SMTP credentials/config, kill switch, no PII), item 3 (new `Notifications:Email:*` contract), item 5 (MailKit/MimeKit dependency).
- Engram mirror pending: Engram server reported degraded readiness during this session.
