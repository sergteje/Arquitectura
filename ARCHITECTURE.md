# Architecture

Arquitectura is a **modular monolith**: a single deployable ASP.NET Core application whose code is
divided into strongly bounded modules. This document explains the structure, the dependency rules and
the runtime composition. For the React client's current structure, target modular design and navigation
contract, see [FRONTEND_ARCHITECTURE.md](FRONTEND_ARCHITECTURE.md).

## Goals

- One API, one deployment, one database.
- Modules that can be understood, tested and changed in isolation.
- Hard boundaries enforced by the compiler and by architecture tests.
- Preserved HTTP contracts so the React client keeps working unchanged.

## Layers

```
Arquitectura.Host                     ← composition root + transport (middleware, health, docs)
        │  (references Contracts + Api + AddXModule)
        ▼
Modules.X.Api ──► Modules.X.Contracts        (minimal API endpoint maps)
Modules.X  ──►  BuildingBlocks.Abstractions        (module core: contracts, features, domain ports)
Modules.X.Infrastructure ──► BuildingBlocks        (Dapper repositories, module services, DI)
        │
        ▼
BuildingBlocks.AspNetCore ──► BuildingBlocks.Abstractions   (Result → IResult mapping)
BuildingBlocks.Infrastructure ──► BuildingBlocks.Abstractions
```

### `Arquitectura.Host`

The single entry point. It:

- registers shared infrastructure (`AddBuildingBlocksInfrastructure`);
- calls `AddAuthModule`, `AddWeatherModule`, `AddDataTableModule`;
- maps the module endpoints (`MapAuthEndpoints`, `MapWeatherEndpoints`, `MapDataTableEndpoints`);
- configures JWT bearer, CORS, rate limiting, OpenAPI + Scalar, Hangfire, health checks;
- hosts the web middleware.

It must not contain business logic and must not touch module internals beyond contracts, the endpoint
maps and the DI extensions.

### Modules

Each module is split into three projects:

| Project | Contains | Depends on |
|---------|----------|------------|
| `Modules.X` | `Domain`, `Features` (commands, queries, handlers, validators), `Contracts`, `Persistence` ports | `BuildingBlocks.Abstractions` |
| `Modules.X.Infrastructure` | Dapper repositories, JWT/token services, jobs, `AddXModule` | `Modules.X`, `BuildingBlocks.*` |
| `Modules.X.Api` | Minimal API endpoint map (`MapXEndpoints`) | `Modules.X`, `BuildingBlocks.AspNetCore` |

`Contracts` and the `MapXEndpoints` extension are the only surfaces other code may consume.

### BuildingBlocks

- `BuildingBlocks.Abstractions` - technical contracts only: executor contracts over `ResulTus.Mediator`, `ICurrentUser`,
  `IDbConnectionFactory`, `IUnitOfWork`, `IDistributedCacheService`, job queue/scheduler contracts
  (`IBackgroundJobQueue`, `IRecurringJobScheduler` and their attributes), `Entity`, `Specification`,
  pagination, cache/resilience markers. No business logic.
- `BuildingBlocks.Infrastructure` - the `ISender` adapter and pipeline behaviors over the
  source-generated `ResulTus.Mediator` dispatcher (including the explicit validator registration and
  rejection-logging bridge for `ResulTus.Contracts.Mediator`), Hangfire-backed job queue/scheduler
  (plus unavailable defaults), Dapper/Redis primitives, notifications and health checks. It never
  references a module. `Arquitectura.Host` is the composition root that runs the
  `ResulTus.Mediator.SourceGenerators` generator over Host, module and infrastructure assemblies.
- `BuildingBlocks.AspNetCore` — HTTP mapping (`Result`/`Error` → `IResult`, RFC 9457 ProblemDetails)
  shared by the module endpoint projects. It never references a module.

## Request flow

```
HTTP request
  → middleware pipeline (exception handling, correlation, audit, auth, rate limit)
  → minimal API endpoint (Modules.X.Api)
  → ISender.Send(command/query)
  → mediator pipeline: Contract validation (-1000) → Diagnostics (0) → Logging (20) → Resilience (30) → CacheInvalidation (40)
  → module handler (Modules.X.Features)
  → repository port (Modules.X.Persistence)
  → Dapper repository (Modules.X.Infrastructure.Persistence) → SQL Server stored procedure
  → Result<T> / Error
  → BuildingBlocks.AspNetCore ResultHttpExtensions → RFC 9457 ProblemDetails + status code
```

## Result pattern

Results use **ResulTus** (package versions are defined in [Directory.Packages.props](Directory.Packages.props)). A handler returns `Result<TResponse, RequestError>`; inside the handler
the business flow composes the single-error `Result<T>` tier and `ToRequestResult` crosses into the
mediator contract once. Failures carry a typed `Error` with a stable `Code`, a `Message` and an
`ErrorType`, plus the structured `ValidationErrors` when the request failed validation.

`BuildingBlocks.AspNetCore.ResultStatus` maps results to HTTP:

- legacy codes keep their historical status (`NOT_FOUND` → 404, `VALIDATION_ERROR` → 400,
  `RETRY_EXHAUSTED` => 503, `JOBS_UNAVAILABLE` => 503, `TIMEOUT` => 504);
- a generic `ErrorType.Failure` stays 400 (the old default for database failures);
- every other category delegates to `ResulTus.AspNetCore`'s `ResultHttpStatus.GetStatusCode`;
- the body is RFC 9457 ProblemDetails (`{ type, title, status, detail, code }`); validation failures
  include the `errors` field map.

The result pipeline dogfoods the whole ResulTus suite: `Extensions` (`Ensure`), `AspNetCore`
(ProblemDetails), `Contracts` + `Contracts.Mediator` (reflection-free fluent validators and
structured field errors), `SourceGenerators` (`[ResultErrors]` factories), `Mediator` +
`Mediator.SourceGenerators` (reflection-free dispatcher with wrapped-response behaviors generated in
`Arquitectura.Host`), `Logging` (pipeline behavior through typed `LogAll`), `Diagnostics` (spans and
result metrics), `Resilience` (result-aware retry policy in `ResilienceBehavior`), `Testing`
(assertions) and `Analyzers` (build-time checks).

Handlers stay railway-oriented: they compose `Result` with `Bind`, `Ensure`, `Map` and `MapError`,
and repositories capture infrastructure exceptions with `Result.TryAsync` instead of `try/catch`.
No exception remains in the application layer: the ResulTus contract validation behavior short-circuits
with a failed `Result<TResponse, RequestError>` carrying `ValidationErrors` (logged with the request
name and rejected field names by `LoggingContractValidationFailureMapper`), and `CurrentUser` exposes
`Result<int> UserIdResult` for endpoint composition.

## Observability

- **Traces.** OpenTelemetry subscribes to the ASP.NET Core, HttpClient, `Microsoft.Data.SqlClient`
  and `StackExchange.Redis` activity sources plus the `ResulTus` one. `DiagnosticsBehavior` publishes
  one `mediator {RequestName}` span per request carrying `resul_tus.success`,
  `resul_tus.error_type` and `resul_tus.error_code`, so a trace reads HTTP → mediator → query.
- **Metrics.** The `ResulTus` meter publishes `resul_tus.result.outcomes` and
  `resul_tus.result.duration`, tagged with `outcome` and `error_type` — never with the error code,
  whose cardinality is unbounded. Prometheus scrapes them at `/metrics` and Grafana renders them.
- **Logs.** One structured line per request. `CorrelationIdMiddleware` pushes `CorrelationId`,
  `TraceId` and `SpanId` into the log scope, so a log entry joins its span in Jaeger. HTTP bodies are
  diagnosed only in Development at `Debug`, excluding authentication, jobs and machine-key
  requests. Raw query strings are omitted; `LogBodyRedactor` masks recognized credential member
  aliases and refuses to echo anything that is not JSON. Audit status/path logging is independent.
- **Errors.** Validation failures short-circuit at `ContractValidationBehavior` (order `-1000`) through
  `LoggingContractValidationFailureMapper`, which logs the request name and rejected field names
  (never values). `LoggingBehavior` reports the handler outcome through `ResulTus.Logging` with a level
  derived from the error type.

## Performance and concurrency acceptance

The [performance testing contract](docs/performance-testing.md) governs risk-based acceptance of
high-volume, persistence and concurrent workloads in this laboratory and future ERP modules. It defines
realistic scoped fixtures, bounded opt-in k6 profiles, SQL/HTTP timeout and contention evidence, actual
execution-plan comparisons and reproducible regression baselines. It complements ordinary functional,
architecture and security gates; lab measurements are not production capacity or SLOs.

## Security

- JWT bearer authentication; the signing key is mandatory (`Jwt:Key`), with no hardcoded fallback.
- Passwords use salted **PBKDF2-HMAC-SHA256** (210k iterations). Legacy SHA-256 hashes still verify and
  are transparently rehashed on the next successful login.
- Browser endpoints use JWT authentication. In Production, API key middleware protects machine endpoints; jobs administration requires a distinct server-side key and does not create user claims from machine credentials.
- Auth issues independent opaque, hashed refresh credentials per session; rotation is atomic, logout revokes only the relevant session, and browser credentials are held in memory. Reload requires sign-in; existing access JWTs expire according to their configured lifetime.
- Security headers and non-cacheable sensitive paths are applied by middleware.

## Caching

Caching is explicit, not a pipeline behavior. `Result<T>` is a readonly struct that does not
round-trip through a serializer, so `QueryCachingExtensions.GetOrSetAsync` caches only the successful
payload of a query. Cache invalidation is opt-in through `ICacheInvalidatingRequest`, which only the
Weather write commands implement. The cache runs on the single shared Redis multiplexer.
Weather paginated reads and explicit detail `fresh=false` are stale-tolerant display only. Detail is SQL-first when `fresh` is omitted or true; does not fall back to Redis if SQL is unavailable. A failed post-commit rotation must not fail the committed write. Redis-only generations prevent late readers poisoning a successfully rotated namespace, but cannot ensure strong freshness after failed rotation; the original payload retains its TTL, and a delayed reader may cache after a commit. Never cache grants or authoritative business decisions. Weather grid uses SQL; a user edits/deletes the displayed version and SQL CAS rejects stale versions. See `tests/recovery/README.md` (#360).

## DataTable module and DataGrid

`Modules.DataTable` exposes active table definitions, definition-aware grid queries, versioned user
preferences with optimistic concurrency, personal and shared views, nested AND/OR filter groups,
multi-level grouping with configurable per-column aggregates and leaf detail expansion, and
asynchronous CSV export through `IExportFileStorage`. Data providers implement `IGridDataProvider` and
execute explicit stored procedures (for example `sp_WeatherForecast_GridData`); the provider registry
plus active definition is the data allow-list, and client identifiers are never concatenated into SQL.
Legacy config/data projections and `sp_GetTableData` were retired once the React `DataGrid` replaced
the presentational `DataTable`.

The React DataGrid lives in `Arquitectura.Client/src/components/data-grid/`: `core/` owns the headless
state/provider API, `engine/` wraps TanStack Table v9 with server-side sorting/filtering/pagination,
`renderers/` maps backend renderer ids to components, `hooks/` wraps TanStack Query, and `persistence/`
implements cache-first localStorage/IndexedDB caching, reconciliation and debounced remote sync with
revision conflict handling and BroadcastChannel propagation. See [docs/datagrid.md](docs/datagrid.md).

## Background jobs

Hangfire is configured in the Host only when a connection string is present. Modules never reference
`Hangfire.Core`: they enqueue work through `IBackgroundJobQueue` and register recurring jobs through
`IRecurringJobScheduler` (both in `BuildingBlocks.Abstractions.Jobs`, implemented over Hangfire in
`BuildingBlocks.Infrastructure.Jobs`). `AddHangfireJobs()` replaces the unavailable defaults with the
Hangfire implementations and registers the job filter provider when the Host configures Hangfire.
Job methods declare retry and concurrency rules with `BackgroundJobRetry` /
`DisableConcurrentJobExecution`, which the filter provider translates into Hangfire filters.

The Weather module contributes its recurring jobs through `AddWeatherModuleJobs()` using
`IRecurringJobScheduler`; the four placeholder jobs stay behind the shared scheduler, and
registration is skipped when Hangfire is disabled so DI validation never fails in environments
without a database. The DataTable module enqueues `DataTableExportJob` through
`IExportJobQueue`/`BackgroundJobExportJobQueue`; the job streams the selected page or filtered set
to CSV and records its state through export stored procedures. The Host enqueues failure alert
emails through the same queue (`BackgroundJobFailureAlertQueue`), and the admin `/api/jobs` surface
continues to talk to Hangfire directly.

## Configuration

Everything is Options-based: `JwtOptions`, `RedisOptions`, `DatabaseOptions`, `ApiKey:Key`.
`Jwt:Key` is mandatory and validated at startup. There are no hardcoded secrets.

## API documentation

OpenAPI is generated at runtime by `Microsoft.AspNetCore.OpenApi` and served at `/openapi/v1.json`.
Scalar renders the interactive reference at `/scalar`.

## Further reading

- [MODULE_BOUNDARIES.md](MODULE_BOUNDARIES.md) — the enforceable rules.
- [ENDPOINT_INVENTORY.md](ENDPOINT_INVENTORY.md) — the frozen HTTP contract.
- [ADR/](ADR/) — the decision records.
