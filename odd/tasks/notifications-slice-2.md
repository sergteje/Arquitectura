# Email notifications slice 2: job lifecycle events, per-event recipients and shared dedup

**Objective.** Complete ROADMAP item 2: send structured emails when Hangfire jobs finish or fail,
route recipients per event type, use per-window digest semantics for job events, and provide an
opt-in Redis-backed shared deduplication store for multi-instance deployments.
**Branch.** `feat/notifications-slice-2`, base `master` @ `9c4beb5`.
**Runner.** `dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release`.

## Specs

- **S1 - Event recipients and configuration.** `EmailNotificationOptions` keeps the global
  `Enabled` kill switch, SMTP settings and default `Recipients`. It adds
  `EventRecipients.FailureAlert`, `EventRecipients.JobSucceeded` and
  `EventRecipients.JobFailed`: a `null` entry falls back to `Recipients`, and an explicitly empty
  array disables that event type. `JobEventWindowMinutes` defaults to `60`; `UseSharedDeduplication`
  defaults to `false`.
- **S2 - Job lifecycle events.** A Hangfire `IApplyStateFilter` in the Host observes `SucceededState`
  and `FailedState` transitions and publishes a `JobLifecycleEvent` with job id, type, method, queue,
  outcome, timestamp, succeeded duration and failed exception type only. It never captures arguments,
  payloads, exception messages or stack traces. Methods marked with the new scheduler-neutral
  `[BackgroundJobEventExcluded]` attribute are skipped, including the notification jobs themselves.
  Events are queued through `IJobLifecycleEventQueue` and sent by `SendJobLifecycleEventJob` with
  embedded HTML/text templates and retry attempts.
- **S3 - Digest and shared deduplication.** Failure alerts keep their `(code, stack frame/source)`
  key and slice-1 semantics. Job events use a per-window digest keyed by
  `job|type|method|outcome`: the first occurrence sends immediately, duplicates inside the window are
  suppressed, and the next alert after the window carries the suppressed occurrence count. Both
  event families share `IFailureAlertDeduplicator`. The in-memory implementation stays the default;
  `RedisFailureAlertDeduplicator` uses an atomic Redis Lua script keyed under
  `arquitectura:notifications:dedup:` when `UseSharedDeduplication=true`, logs and falls back to a
  local in-memory deduplicator if Redis fails (never dropping an alert or throwing into callers).
- **S4 - Verification and docs.** Tests cover option recipient resolution, template rendering,
  job-event queue dedup/retries, state-filter mapping/exclusions, sender per-event recipients,
  Redis fallback and existing failure-alert behavior. Release build 0 warnings/0 errors, full suite
  green; `appsettings.json`, `DEPLOYMENT.md`, `ROADMAP.md` and the feature log updated; no secrets
  or PII in emails.

## Tasks

| ID | Specs | Route | Status | Evidence |
| --- | --- | --- | --- | --- |
| T1 | S1, S2, S3 | inline | done | `EmailNotificationOptions` event recipients + windows; `JobLifecycleEvent`/queue; job lifecycle templates/payload/renderer; `IFailureAlertDeduplicator` + Redis Lua store with in-memory fallback; `SmtpEmailSender` validates resolved recipients |
| T2 | S2, S3 | inline | done | Host `JobLifecycleNotificationFilter`/`JobLifecycleNotificationFilterProvider` registered when Hangfire is enabled; `BackgroundJobJobLifecycleEventQueue`, `SendJobLifecycleEventJob`; `[BackgroundJobEventExcluded]` on both notification jobs; per-event recipients in both send jobs |
| T3 | S4 | inline | done | notifications tests 28/28 (new options, template, job-event queue, sender, filter, Redis fallback); full suite 467/467; Release build 0 warnings/0 errors; live Redis probe `first=True/1 second=False/2 third=False/3`; docs/appsettings/ROADMAP updated |

## Log

**L1 - Owner request (2026-12-22, verbatim).** "El 2" selecting the notifications-by-email slice 2
from the pending backlog list (ROADMAP item 2).

**L2 - Decisions (2026-12-22).** Per-event recipients are nullable overrides (`EventRecipients`):
`null` falls back to `Recipients`, an explicit empty array disables only that event. Job events use
per-window digest semantics keyed by `(JobType, Method, Outcome)` with `JobEventWindowMinutes`
default `60`: first occurrence sends, duplicates inside the window are suppressed and their count
travels on the next alert. Shared deduplication is opt-in
(`Notifications:Email:UseSharedDeduplication=true`) using an atomic Redis Lua hash per key with a
two-window retention so the next alert keeps the suppressed count; on Redis failure it logs and falls
back to the in-memory deduplicator. The Hangfire `IApplyStateFilter` is registered only in the Host
when Hangfire storage is configured and excludes notification jobs with
`[BackgroundJobEventExcluded]`; emails carry no arguments, payloads, exception messages or stack
traces.

**L3 - Evidence (2026-12-22).** `dotnet build Arquitectura.Cli.slnf -c Release`: 0 warnings /
0 errors. `dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release --no-build`:
467/467. Focused notifications tests: 28/28. Live Redis probe against `arquitectura-redis`:
`first=True/1 second=False/2 third=False/3`; test key cleaned; Redis container stopped after probe.
Docs updated: `DEPLOYMENT.md`, `Arquitectura.Host/appsettings.json`, `ROADMAP.md` item 2.
