# ResulTus ecosystem adoption and ROP audit

Objective. Refresh the ResulTus package set, adopt the newly published ResulTus ecosystem packages
where they fit, and close the places where application code bypassed the Result/ROP pattern.
Branch `refactor/resul-tus-ecosystem`, base `master` @ `84b9a5e`.
Runner: `dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release`.

## Specs

- **S1 - Package set.** Every `ResulTus*` package stays at the latest stable version on NuGet
  (currently `1.7.0`). Evaluate the newly published ecosystem packages and adopt the ones that fit
  existing code: `ResulTus.Resilience` replaces `Polly` inside `ResilienceBehavior`, preserving the
  retry contract (two retries for transient failures, none for permanent ones or non-idempotent
  requests). Record why `ResulTus.Mediator`, `ResulTus.Serialization`, `ResulTus.Collections`,
  `ResulTus.HttpClient` and the `0.1.0` experimental packages are not adopted now.
- **S2 - No inline Error construction.** Application code builds errors through generated
  `[ResultErrors]` factories. `AUTH_REQUIRED` (`ICurrentUser.UserIdResult`) and `VALIDATION_ERROR`
  (`ValidationBehavior`) move to `CommonErrors` factories; existing codes, types and messages stay
  unchanged.
- **S3 - Jobs API on Result.** `IHangfireJobsService` / `HangfireJobsService` /
  `DisabledHangfireJobsService` return `Result`/`Result<T>` instead of `bool`, nullable results and
  `throw`. Errors come from a `[ResultErrors]` `JobsErrors` factory. `JobsEndpoints` and
  `JobsApiAuthorizationFilter` project results through `BuildingBlocks.AspNetCore` /
  `ResulTus.AspNetCore` instead of building `Results.Problem` or validation dictionaries by hand.
  HTTP status codes and problem `code` extensions stay: 503 `JOBS_UNAVAILABLE`, 403
  `JOBS_API_FORBIDDEN`, 404 `JOB_NOT_FOUND`, 400 validation problem with `from`/`count` field errors.
- **S4 - DataTable export on Result.** `DataTableExportJob` uses `Result` with module error factories
  instead of the private `JobOutcome` string wrapper. `CreateDataTableExportCommandHandler` builds the
  export payload through a `Result` chain (`BuildPayload` returns `Result<ExportRequestPayload>`), and
  `IExportFileStorage.OpenReadAsync` returns `Result<DataTableExportDownload>`. Persisted job messages
  (`Export is not enabled for this table.`, `Reading the export data failed.`, `Export failed.`) and
  handler error codes stay unchanged.
- **S5 - Handlers use ROP operators.** DataTable query/command handlers compose outcomes with
  `Map`/`Bind`/`BindAsync`/`Ensure`/`MapError` instead of manual success/failure switches that
  re-wrap errors. Auth and Weather chains stay as they are.
- **S6 - Verification.** Release build warning-free, full test suite green, new tests pin the audited
  behaviors (error factory usage, jobs result contract, export payload/storage results), and the
  frontend checks still pass.

## Tasks

| ID | Specs | Route | Status | Evidence |
| --- | --- | --- | --- | --- |
| T1 | S1 | inline | done | NuGet `dotnet list package --outdated` and flat-container checks: all ResulTus packages already at latest 1.7.0; added `ResulTus.Resilience` 0.1.0 and removed `Polly` from `Directory.Packages.props` and `BuildingBlocks.Infrastructure.csproj`; focused resilience/validation/current-user tests 16/16 |
| T2 | S2 | inline | done | added `CommonErrors.AuthRequired()` / `CommonErrors.ValidationError()`; no inline `Error.*` construction remains outside generated factories; CurrentUser/ValidationBehavior assertions pin code `AUTH_REQUIRED` / `VALIDATION_ERROR` |
| T3 | S3 | inline | done | `JobsErrors` source-generated factory; `IHangfireJobsService` returns `Result<T, RequestError>`; `DisabledHangfireJobsService` returns `JOBS_UNAVAILABLE` instead of throwing; endpoints/filter project through `RequestResultHttpResults` / `ResultStatus`; `JOBS_UNAVAILABLE` maps 503; validation moved into `GetFailedJobs`; Jobs API tests 40/40 green including 503 precedence and validation fields |
| T4 | S4 | inline | done | `DataTableExportJob` on `Result<ExportFile>` with factories (`EXPORT_DEFINITION_NOT_FOUND`, `EXPORT_REQUEST_INVALID`, `EXPORT_DATA_READ_FAILED`, `EXPORT_FAILED`); `CreateDataTableExportCommandHandler` ROP chain; `IExportFileStorage.OpenReadAsync` returns `Result<DataTableExportDownload>`; DataTable module tests 201/201 green |
| T5 | S5 | inline | done | refactored DataTable definition/grid/preferences/views/export-status handlers to `Map`/`Bind`/`BindAsync`/`Ensure`/`MapError`; no `Result.Failure(error)` re-wrap switches remain in module handlers |
| T6 | S6 | inline | done | Release build 0 warnings/0 errors; full suite 452/452; frontend `npm run lint` clean, `npm run test:run` 77/77, `npm run build` OK (chunk-size advisory only) |

## Log

- L1 (user request, from prior session checkpoint): update all `ResulTus*` NuGet packages to latest
  and adopt newly available ResulTus ecosystem packages where appropriate; audit that the mandatory
  Result/ROP pattern (`Result`, `Result<T>`, `Result<T, RequestError>`, `Bind`/`Ensure`/`Map`/`MapError`,
  `Result.TryAsync`, `[ResultErrors]`, `ToRequestResult`) is used everywhere possible, since recent
  changes may have skipped it.
- L2 - Discovery: all referenced `ResulTus*` packages are already at `1.7.0`, the latest stable
  version. New stable packages are `ResulTus.Mediator` + `SourceGenerators`, `Serialization`,
  `Collections`, `HttpClient`; new `0.1.0` packages are `Resilience`, `Union`, `Workflow`, `Contracts`,
  `Mapper.SourceGenerators` and companions.
- L3 - Decision: adopting `ResulTus.Mediator` would collide with the typed `RequestError` and the
  open-generic pipeline behaviors (the generator only closes two-parameter behaviors used verbatim as
  `(TRequest, TResponse)`, while the pipeline needs to construct `Result<TResponse, RequestError>`),
  so the existing `BuildingBlocks` mediator stays. `Serialization` has no Result-over-JSON use site,
  `Collections` no sequence-of-result use site and `HttpClient` no outbound HTTP call site; the
  `0.1.0` Union/Workflow/Contracts/Mapper packages are experimental and unused. `ResulTus.Resilience`
  fits `ResilienceBehavior` directly and replaces `Polly`.
- L4 - Audit findings: `ICurrentUser` and `ValidationBehavior` built inline `Error` values; the Jobs
  API returned `bool`/nullable results, built `Results.Problem`/validation dictionaries by hand, and
  threw from `DisabledHangfireJobsService`; `DataTableExportJob` used a private string `JobOutcome`
  and `TryRead`/`Succeeded` wrappers; export payload validation used `bool`/out parameters; DataTable
  handlers used manual `Match` switches that re-wrapped errors; `ExportFileStorage` returned a
  nullable download. Fixed in T2-T5.
- L5 - Audit boundaries kept exception-based on purpose: startup invariants (`Program` JWT key,
  `DbConnectionFactory`, `EmailTemplateRenderer`), framework/transport adapters (`ApiKeyMiddleware`,
  Hangfire job queue/scheduler unavailable defaults, SMTP send, background-job retry contract,
  `GlobalExceptionHandler`), and cache reads (`IDistributedCacheService` degrades to misses and never
  throws). Application handlers, repositories (`Result.TryAsync`), endpoints and job outcomes use
  ResulTus.
- L6 - Docs updated: `README.md` (ResulTus 1.7.0 and resilience), `ARCHITECTURE.md` (1.7.0, suite
  list, `JOBS_UNAVAILABLE` legacy mapping), `AGENTS.md` (frontend CI job), `ADR/README.md`
  (`ResulTus.Resilience` row).
- L7 - Final evidence (2026-12-22): `dotnet build Arquitectura.Cli.slnf -c Release` 0 warnings /
  0 errors; `dotnet test Arquitectura.Tests -c Release` 452/452; frontend lint clean, vitest 77/77,
  Vite build OK. `dotnet list Arquitectura.Cli.slnf package --outdated` reports no ResulTus updates
  (only the two known OpenTelemetry beta feeds).
