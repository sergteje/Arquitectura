# Module-facing background jobs abstraction

Objective. Give modules one shared way to enqueue background jobs and schedule recurring jobs without
referencing `Hangfire.Core`, keeping the Hangfire implementation in BuildingBlocks.Infrastructure and
the Host. Branch `feat/jobs-abstraction`. Test runner:
`dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release`.

## Specs

- **S1 — Abstractions.** `BuildingBlocks.Abstractions.Jobs` exposes `IBackgroundJobQueue`
  (`Enqueue<TJob>(Expression<Func<TJob, Task>>)` -> job id), `IRecurringJobScheduler`
  (`AddOrUpdate<TJob>(jobId, methodCall, cronExpression)`) and two scheduler-neutral method
  attributes: `BackgroundJobRetryAttribute` (`Attempts`, `DelaysInSeconds`) and
  `DisableConcurrentJobExecutionAttribute` (`timeoutInSeconds`).
- **S2 — Hangfire implementation.** `BuildingBlocks.Infrastructure.Jobs` implements both interfaces
  over Hangfire (`HangfireBackgroundJobQueue` resolves `IBackgroundJobClient` through a scope;
  `HangfireRecurringJobScheduler` calls `IRecurringJobManager.AddOrUpdate`), translates the custom
  attributes into Hangfire `AutomaticRetryAttribute`/`DisableConcurrentExecutionAttribute` through
  `BackgroundJobFilterProvider`, and registers defaults (`Unavailable*`) when Hangfire is not
  configured. `AddHangfireJobs()` replaces the defaults when the Host configures Hangfire.
- **S3 — DataTable.** `DataTableExportJob` drops Hangfire attributes and uses the shared attributes;
  `BackgroundJobExportJobQueue` replaces `HangfireExportJobQueue`, and
  `Modules.DataTable.Infrastructure` no longer references `Hangfire.Core`.
- **S4 — Weather.** `WeatherForecastJobs` uses the shared attributes; `WeatherJobScheduler` replaces
  `HangfireJobScheduler` over `IRecurringJobScheduler`, and `Modules.Weather.Infrastructure` no longer
  references `Hangfire.Core`. The four placeholder recurring jobs stay behind the shared scheduler.
- **S5 — Notifications.** `BackgroundJobFailureAlertQueue` replaces `HangfireFailureAlertQueue` and
  enqueues `SendFailureAlertJob` through `IBackgroundJobQueue`; `SendFailureAlertJob` uses the shared
  retry attribute.
- **S6 — Docs.** `ARCHITECTURE.md`, `AGENTS.md` and `ROADMAP.md` item 4 record the abstraction as
  delivered; Hangfire stays in Host + BuildingBlocks.Infrastructure only.

## Tasks

| ID | Specs | Route | Status | Commit |
| --- | --- | --- | --- | --- |
| T1 | S1, S2 | inline | done | `21ed033` |
| T2 | S3, S4, S5, S6 | inline | done | `21ed033` |

## Log

- L1 (user request, verbatim): "dale el 2" (ROADMAP item 4: module-facing jobs abstraction).
- L2 — Implemented `BuildingBlocks.Abstractions.Jobs` (`IBackgroundJobQueue`, `IRecurringJobScheduler`, `BackgroundJobRetry`, `DisableConcurrentJobExecution`), Hangfire implementation/filter provider/unavailable defaults in `BuildingBlocks.Infrastructure.Jobs`, `AddHangfireJobs()` in Program, `BackgroundJobExportJobQueue` + custom attributes in DataTable (Hangfire package removed), `WeatherJobScheduler` + custom attributes in Weather (Hangfire package removed), `BackgroundJobFailureAlertQueue` over `IBackgroundJobQueue`; docs updated (`ARCHITECTURE.md`, `AGENTS.md`, `ROADMAP.md` item 4). Checks: Release build 0 warnings/0 errors, 449/449 tests. Live probe (SQL Server 2022 `ArquitecturaE2E` + HTTPS Host with `Jobs:Api:Enabled=true`): `/api/jobs/recurring` lists the 4 Weather jobs scheduled through the shared scheduler; a DataTable export POST enqueued through `IBackgroundJobQueue` completed (`succeeded=1`) and its status returned `Completed` with `downloadUrl`. Risk: item 5 (job abstraction/dependency move, Hangfire stays in Host + BuildingBlocks.Infrastructure only).
- Engram mirror pending: Engram server reported degraded readiness during this session.
