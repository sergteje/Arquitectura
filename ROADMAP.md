# Roadmap

Work agreed for a later session. Each item records the decisions already taken and the evidence
behind it, so the next session starts from facts instead of a blank page. Item numbers are stable:
finished work keeps its old number instead of renumbering the backlog.

---

## Completed

### ResulTus `TryAsync` exception mapper (was item 1)

ResulTus 1.5.0 shipped first, as the order required: four `Func<Exception, Error>` overloads for
`TryAsync<T>`, `TryAsync`, `TryValueTaskAsync<T>` and `TryValueTaskAsync`. A cancelled operation
rethrows and never invokes the mapper; any other exception becomes `Failure(map(exception))` carrying
the original instance. Tag `v1.5.0`, 13 packages on nuget.org.

Arquitectura consumed it in PR #7 (merge `bd305e5`). The central packages are on 1.5.0, each repository
passes a mapper to `Result.TryAsync`, logs the exception with its stack trace and returns
`SqlErrorClassification.Classify(exception)`. Codes: `DATABASE_PROCEDURE_MISSING` (2812),
`DATABASE_COLUMN_MISSING` (207), `DATABASE_OBJECT_MISSING` (208), `DATABASE_CONSTRAINT_VIOLATION`
(2627/2601, 409) and `DATABASE_UNAVAILABLE` (53/4060/18456); an unrecognized number keeps the module
fallback. Technical debt #5 resolved, ADR-013 records the decision.

### Unhandled-exception detail and CI (PR #8)

`GlobalExceptionHandler` wrote `exception.Message` into the `detail` of every problem response. The 500
fallback now answers `An unexpected error occurred.` with `code: INTERNAL_ERROR` while the exception
keeps reaching the log; the exceptions mapped to a 4xx keep their message, which is deliberate API
feedback. `.github/workflows/build.yml` is the repository's first workflow: it builds
`Arquitectura.Cli.slnf -c Release` and runs the test project on `windows-latest` for every push and
pull request to `master`.

### DataTable improvements (was item 3)

Completed in branch `feat/datagrid` (tasks T1–T13; see `odd/tasks/datagrid.md` and
`docs/datagrid.md`). The backend `Modules.DataTable` now serves active definitions, definition-aware
provider queries (`IGridDataProvider` + explicit stored procedures such as
`sp_WeatherForecast_GridData`), versioned preferences with optimistic concurrency, personal views and
asynchronous CSV export through stored procedures and a Hangfire worker. The React `DataGrid`
(`Arquitectura.Client/src/components/data-grid/`) provides declarative, composable and headless modes,
TanStack Table v9/Virtual engine wrappers, a renderer registry, query hooks, cache-first
localStorage/IndexedDB persistence with reconciliation and debounced sync, views/export UI and the
migrated `WeatherList`. Legacy config/data routes, `DataResponseDto`, `sp_GetTableData` and the
presentational `DataTable`/`dataTableApi` were removed; `ENDPOINT_INVENTORY.md` is the frozen contract.
Shared views were added afterwards in branch `feat/shared-views`: `isShared` views are visible
read-only to all authenticated users of the table, while the owner keeps edit, delete, default and
sharing controls. Grouping and aggregation followed in branch `feat/grid-grouping-aggregation`:
`POST /api/datatable/{tableKey}/data` accepts optional `groupBy` and returns server-side single-level
summary rows (group key, `__count`, average `TemperatureC` for `WeatherForecasts`), the toolbar exposes
a Group by selector, views store `groupBy`, and grouped rows are read-only summary rows.
An optional nested AND/OR filter group is available in the filter builder and round-trips
through saved views and CSV export. Existing flat filters keep their conjunctive semantics.
Grouping now accepts up to three ordered columns: one column keeps flat summary rows, while
several columns return hierarchical group rows with client-side expand/collapse and views persist
the ordered list. Grouped-row aggregates are configured per numeric column through column metadata
(`avg`, `sum`, `min`, `max`; `TemperatureC` uses `avg`). Leaf group rows expand on demand to
read-only detail rows through the existing grid data query.
Playwright e2e covers shared views, single and multi-level grouping, and nested filter groups.
CSV export writes and downloads go through `IExportFileStorage`; the bundled implementation stores
files under the local `DataTable:Export:OutputDirectory` and removes partial files on failed jobs.
Consumers with hierarchical data can opt into expandable rows via `getChildRows`. This is a
client-side display feature; `WeatherForecasts`, the HTTP contract, and SQL are unchanged.

---

## 2. Notifications by email — errors and job events

**Intent.** Send a structured email when something fails, and when a background job (Hangfire)
finishes or fails. The event catalogue is open: error alerts today, job results next, more later.

**Decided.**

- Transport: **MailKit + MimeKit over SMTP**. `System.Net.Mail.SmtpClient` is not an option —
  Microsoft marks it as unsuitable for new development and it lacks modern auth/compliance support.
- If the deployment moves to Azure, Azure Communication Services is the managed alternative. The
  transport sits behind an interface (`IEmailSender`) either way, so the provider is a DI decision.

**Shape.**

- **Never send from the request or logging path.** Sending is a side effect that fails: enqueue a
  Hangfire job (`IBackgroundJobClient.Enqueue`) so retries, failure visibility and the dashboard come
  free. A request that fails must never fail *because* the notification failed.
- **Deduplicate.** Key an error alert by `(Error.Code, first stack frame)` with a time window and put
  the occurrence count in the body. Without it a loop turns into 10k emails.
- **Only actionable failures.** `ErrorType.Unexpected | Failure | Timeout`, or HTTP ≥ 500. An expected
  400 (`Validation`, `Unauthorized`, `NotFound`) is not an alert.
- **Never include PII.** No request/response bodies, no tokens. `ValidationErrors` contributes field
  names only, which is what the log already does.
- **Templates** as embedded HTML + text resources with a placeholder renderer. Add FluentEmail or
  RazorLight only if the template count justifies the dependency.
- **Configuration** through Options (`Notifications:Email:*`: host, port, credentials, from, recipients,
  enabled), secrets from the environment. A kill switch is mandatory.

**Content already available** (built during the observability work, no handler changes needed):
`Error.Code`, `Error.Type`, `CorrelationId`, `TraceId` (Jaeger link), `RequestName`, HTTP method/path,
user id, deployment version, and the validation field names.

**Status.** Slice 1 delivered on 2026-12-22 (`feat/email-notifications`): error alerts only.
MailKit/MimeKit SMTP behind `IEmailSender`, `SendFailureAlertJob` enqueued through Hangfire with
automatic retries, in-memory deduplication by `(Error.Code, first stack frame)` (request name/HTTP
source when no stack frame exists) with a configurable window and suppressed occurrence count on the
next alert, kill switch `Notifications:Email:Enabled`, embedded HTML and plain-text templates, and
observation in `LoggingBehavior` (actionable failed results only) plus `GlobalExceptionHandler` (5xx
only). One recipient list and one sender through `Notifications:Email:*`; SMTP credentials stay out
of `appsettings.json`; sending never runs on the request path.

**Status (slice 2).** Slice 2 delivered on 2026-12-22 (`feat/notifications-slice-2`): Hangfire terminal
`Succeeded`/`Failed` job lifecycle events through an `IApplyStateFilter` (`JobLifecycleNotificationFilter`,
`[BackgroundJobEventExcluded]` for notification jobs), per-event recipient overrides
(`EventRecipients:FailureAlert/JobSucceeded/JobFailed`; null falls back to `Recipients`, empty disables),
per-window digest for job events keyed by `(JobType, Method, Outcome)`, and the opt-in Redis shared
deduplication store (`UseSharedDeduplication=true`, fallback to in-memory on Redis failure). Emails
never carry job arguments, payloads, exception messages or stack traces. Both slices close this item.

---

## 4. Jobs API over Hangfire (delivered 2026-12-22)

**Delivered (slice 1).** The admin HTTP surface is implemented in `Arquitectura.Host/Web/Jobs` and
documented in `ENDPOINT_INVENTORY.md`: `GET /api/jobs/stats`, `GET /api/jobs/recurring`,
`POST /api/jobs/recurring/{id}/trigger`, `GET /api/jobs/failed`, `GET /api/jobs/{jobId}`,
`POST /api/jobs/{jobId}/retry` and `DELETE /api/jobs/{jobId}`. It is mapped only when
`Jobs:Api:Enabled=true`, protected by the production API key middleware and loopback-only outside
Production, returns 503 `JOBS_UNAVAILABLE` when Hangfire storage is not configured, and never
returns job arguments, invocation data, exception text or state data.

**Delivered (slice 2).** The module-facing abstraction lives in `BuildingBlocks.Abstractions.Jobs`
(`IBackgroundJobQueue`, `IRecurringJobScheduler`, `BackgroundJobRetry`,
`DisableConcurrentJobExecution`) with the Hangfire implementation in `BuildingBlocks.Infrastructure.Jobs`
(including a job filter provider that translates the attributes and unavailable defaults).
`AddHangfireJobs()` swaps the defaults when the Host configures Hangfire. DataTable export, failure
alert emails and the Weather recurring scheduler use the shared contracts, and neither
`Modules.DataTable.Infrastructure` nor `Modules.Weather.Infrastructure` references `Hangfire.Core`
anymore. The four Weather placeholder recurring jobs were kept behind the shared scheduler.

**History.** The 2026-12-21 investigation found no generic jobs API: DataTable used
`IExportJobQueue`/`HangfireExportJobQueue` and Weather used `IJobScheduler`/`HangfireJobScheduler`,
both referencing `Hangfire.Core` directly. Both slices above replaced those paths; the admin API
remains the only Host-level Hangfire surface.

---

## ResulTus package follow-ups (updated 2026-12-24)

**Context.** All ResulTus packages needed by Arquitectura are published and adopted in ordered
slices tracked in `odd/tasks/resultus-adoption.md`: slices 1-4 adopted Logging/Validation/Testing,
AspNetCore, Diagnostics and Resilience/DI; slice 5 adopted Mapper and removed Mapster; slice 6
adopted SourceGenerators/Analyzers and Mediator.SourceGenerators (duplicate error codes split to
`USER_NOT_FOUND_BY_ID` and `RECURRING_JOB_NOT_FOUND`, `RESULT009` enforced in production and
suppressed for tests that intentionally build arbitrary errors).

The 25-package skill wave (2026-12-24) shipped a consumer-facing skill inside every package and
bumped the published versions: ResulTus/Extensions 1.8.0, Logging 1.9.0, Validation 1.8.0,
Testing 1.10.0, AspNetCore 1.10.0, Diagnostics 1.10.0, Resilience/Resilience.DependencyInjection
1.1.0, Mapper/Mapper.SourceGenerators 1.1.0, SourceGenerators 1.9.0, Analyzers 1.9.0, Mediator 1.9.0,
Mediator.SourceGenerators 1.10.0. The Contracts migration guide (`docs/contracts-migration.md`) was
executed on branch `feat/contracts-migration` (see `odd/tasks/contracts-migration.md`): all 21
production validators derive from `ContractValidator<T>`, are registered explicitly with the
`ResulTus.Contracts.Mediator` typed-result bridge, and `FluentValidation`,
`FluentValidation.DependencyInjectionExtensions` and `ResulTus.Validation.FluentValidation` were
removed. Contracts 1.1.0 is adopted; no FluentValidation reference remains. Package skills are
installed locally with `dotnet-package-skills install` into `.agents/skills/` (gitignored).

**Priority 2 - dogfooding replacements**

- **`ResulTus.Serialization`**: evaluate only for a real payload (jobs/cache/outbound). Needs
  `RequestError`/`ValidationErrors` round-trip tests and an AOT/`JsonSerializerOptions` registration
  helper; caching failures stays out of scope.

**Priority 3 - only when a real use appears**

- **`ResulTus.Collections`**: batch/multi-result flows; needs all-errors aggregation and `ValueTask`
  overloads. No current use site.
- **`ResulTus.HttpClient`**: when Weather `ExternalSync` or another outbound integration exists; needs
  `IHttpClientFactory`/DI integration, `HttpClientError`/ProblemDetails -> `Error`/`RequestError`
  mapping and empty/204 response handling.
- **`ResulTus.Workflow`**: when a compensable multi-step flow exists; needs typed error,
  Mediator/OTel integration and a stable API.
- **`ResulTus.Union`**: no concrete use site.

**Verification per adopted slice.** Update central packages and remove the workaround in the same PR;
run Release build, full tests and the frontend CI job; update `README.md`, `ARCHITECTURE.md`, ADR and
this roadmap. Remaining follow-ups wait on a real consumer (P3) or a concrete payload (`Serialization`).

---

## Deferred package upgrades (checked 2026-12-21)

- **TypeScript 7.1.2**: blocked — `typescript-eslint` 8.76 declares the peer range
  `typescript >=4.8.4 <6.1.0`; the project is on TypeScript 6.0.3 (latest supported; `baseUrl` removed
  from both tsconfigs). Revisit when `typescript-eslint` supports TypeScript 7.
- **OpenTelemetry 1.21.0-beta.1** (`Exporter.Prometheus.AspNetCore`, `Instrumentation.StackExchangeRedis`):
  no newer version is published on NuGet; the stable OpenTelemetry packages are on 1.22.0.

Resolved on 2026-12-21: `@types/node` moved to 26.x together with the Node 26 runtime
(`engines.node >= 26`, compose frontend `node:26-alpine`).




