# Architecture Decision Records

Records of the decisions taken during the modular-monolith migration. Format: **Context → Decision →
Consequences**.

| ID | Title | Status |
|----|-------|--------|
| ADR-001 | Flat repository layout, one project per module layer pair | Accepted |
| ADR-002 | Module public surface is `Contracts/` | Accepted |
| ADR-003 | One `BuildingBlocks.Infrastructure` | Accepted |
| ADR-004 | First-party mediator replaces MediatR | Accepted |
| ADR-005 | Explicit read-through caching | Accepted |
| ADR-006 | Preserve error body and status mapping | Superseded by ADR-010 |
| ADR-007 | Fix pre-existing defects as part of the move | Accepted |
| ADR-008 | Missing `sp_DeleteUserTableConfig` documented, later added | Resolved |
| ADR-009 | Minimal API endpoints owned by each module | Accepted |
| ADR-010 | Dogfood the full ResulTus suite | Accepted |
| ADR-011 | Railway-oriented handlers, no exceptions in the application layer | Accepted |
| ADR-012 | Result diagnostics, and logs that never carry a credential | Accepted |
| ADR-013 | Classify SQL failures by their error number | Accepted |
| ADR-014 | ResulTus.Mediator replaces the first-party mediator | Accepted |

---

## ADR-001 — Flat repository layout, one project per module layer pair

**Context.** The previous layout was a classic Clean Architecture with one project per layer
(`Api`, `Application`, `Domain`, `Infrastructure`, `Persistence`). That layout encouraged cross-feature
coupling and made a module boundary impossible to enforce.

**Decision.** Use a flat repository layout with one project per module layer pair:

```
Modules/<Name>/Modules.<Name>                (Domain + Features + Contracts + Persistence ports)
Modules/<Name>/Modules.<Name>.Infrastructure  (Dapper repositories + services + DI)
BuildingBlocks/BuildingBlocks.Abstractions
BuildingBlocks/BuildingBlocks.Infrastructure
```

The frontend and the database project keep their existing locations.

**Consequences.** The compiler enforces boundaries. The repository grows project-by-project rather
than layer-by-layer. A module can be read as a unit.

---

## ADR-002 — Module public surface is `Contracts/`

**Context.** Modules must be independently changeable, so their internals must not leak.

**Decision.** The only public surface of a module is its `Contracts/` folder: DTOs plus the
commands/queries other code may send. The Host may reference `Modules.X.Contracts.*` and the
`AddXModule` DI extension, nothing else from the module.

**Consequences.** Cross-module and Host code compiles against stable DTOs. `Domain`, `Features` and
`Persistence` can be refactored freely. The rule is documented in `MODULE_BOUNDARIES.md` and checked
by architecture tests (assembly level).

---

## ADR-003 — One `BuildingBlocks.Infrastructure`

**Context.** A tempting design is one infrastructure project per concern (caching, jobs,
observability). That multiplies projects without adding boundaries.

**Decision.** Keep a single `BuildingBlocks.Infrastructure` for the mediator implementation, pipeline
behaviors, Dapper/Redis primitives and health checks. It never references a module and contains no
business logic.

**Consequences.** Fewer projects to maintain; the seam that matters (modules vs. shared tech) is still
explicit.

---

## ADR-004 — First-party mediator replaces MediatR

**Context.** MediatR 14 introduced a commercial licence. The project only needs commands, queries,
handlers, pipeline behaviors, validation, logging, caching, resilience, `CancellationToken` and async
execution.

**Decision.** Implement a small first-party mediator in `BuildingBlocks`:
`IRequest<T>`, `ICommand<T>`, `IQuery<T>`, `IRequestHandler<TRequest,TResponse>`,
`IPipelineBehavior<TRequest,TResponse>` and `ISender`. The wrapper is registered **scoped** because it
captures `IServiceProvider` and must resolve scoped handlers.

**Consequences.** No licence dependency and full control of the pipeline. The behavior order is
explicit: Validation → Diagnostics → Logging → Resilience → CacheInvalidation. Reintroducing MediatR would require
updating handlers to its interfaces.

---

## ADR-005 — Explicit read-through caching

**Context.** The old `CachingBehavior` attempted to cache `Result<T>`. `Result<T>` is a readonly struct
without public setters and does not round-trip through a serializer, so either the cache never hit or
the handler ran anyway.

**Decision.** Remove the caching behavior. Cache only successful payloads through an explicit helper,
`QueryCachingExtensions.GetOrSetAsync`, used by query handlers. Invalidate through
`ICacheInvalidatingRequest` on the write commands that own the affected keys.

**Consequences.** Correct and predictable caching. Queries opt in; writes declare exactly what they
evict. `Result<T>` stays un-serialized.

---

## ADR-006 — Preserve error body and status mapping

**Status: superseded by ADR-010.** The original decision kept a host-local `{ code, message, details }`
body. ADR-010 replaces it with RFC 9457 ProblemDetails from `ResulTus.AspNetCore`.

**Context.** The frontend reads `error.message`; the previous API returned
`{ code, message, details }`. `ResulTus.AspNetCore.ToActionResult` emits RFC 9457 ProblemDetails, which
would break the frontend.

**Decision (historical).** Keep a Host-local mapper, `ResultHttpExtensions`, that emits `ErrorResponse`
(`{ code, message, details }`). Legacy codes keep their historical status; other errors map from
`ErrorType`. `ErrorType.Failure` maps to 400 to preserve the old default for `DATABASE_ERROR`.

**Consequences.** No frontend change at the time. The HTTP contract was documented in
`ENDPOINT_INVENTORY.md`. This decision was later reversed in ADR-010.

---

## ADR-007 — Fix pre-existing defects as part of the move

**Context.** The audit found defects that would otherwise be copied into the new structure.

**Decision.** Fix them while moving the code:

- cache HIT path no longer runs the handler;
- cache invalidation scoped to the Weather write commands;
- resilience retries only idempotent requests (`IResilientRequest`);
- DataTable user id read from `sub` (the JWT never emitted `userId`);
- no hardcoded JWT fallback secret — `Jwt:Key` is mandatory;
- Hangfire Weather jobs owned by the Weather module;
- `Application → Persistence` and `Domain → ASP.NET Core` dependencies removed.

**Consequences.** The migrated code is correct on day one. Each fix is covered by the test suite where
deterministic.

---

## ADR-008 — Missing `sp_DeleteUserTableConfig` documented, later added

**Context.** `DataTableRepository.ResetUserConfigAsync` calls `sp_DeleteUserTableConfig`, which did not
exist in `Arquitectura.Database`. The SQL project requires SSDT/Visual Studio to build and deploy.

**Decision (initial).** Document the gap in `TECHNICAL_DEBT.md` rather than fabricate the procedure
during a structural migration. The repository maps the failure to a `Result` failure instead of crashing.

**Resolution.** `sp_DeleteUserTableConfig.sql` was added to `dbo/Stored Procedures`, registered in the
SQL project, and follows the same audit pattern as `sp_SaveUserTableConfig`: it records the removed
values in `UserTablePreferencesHistory` with `ChangeType = 'DELETE'` before deleting the row.

**Consequences.** `DELETE /api/datatable/{tableKey}/config` works once the database is deployed. The
procedure still requires a SQL deployment (Visual Studio / `sqlpackage`); it is excluded from the CLI
solution filter.

---

## ADR-009 — Minimal API endpoints owned by each module

**Context.** The first iteration hosted MVC controllers in `Arquitectura.Host`. That kept the modules
framework-free, but it concentrated all routing in the Host and required `IActionResult` mapping that
only the Host could use. The team wants Minimal API and wants each module to own its HTTP surface.

**Decision.** Add a `Modules.X.Api` project per module. It references its own module,
`BuildingBlocks.Abstractions` and a new `BuildingBlocks.AspNetCore` project that maps
`Result`/`Error` to `IResult` while preserving `{ code, message, details }`. Each `Api` project exposes
`MapXEndpoints(this IEndpointRouteBuilder)`; the Host only calls the three maps. Controllers and the
Host-local mapper were removed.

**Consequences.**

- The HTTP surface lives next to the module that owns it; the Host stays a thin composition root.
- Module boundary tests now also assert that `Modules.*.Api` assemblies never reference another module.
- Minimal API binding is explicit (`[FromQuery]`, nullable query parameters with defaults); there are no
  MVC conventions to rely on.
- OpenAPI/Scalar continue to work through `AddOpenApi()`/`MapOpenApi()`, with `.Produces<T>()` metadata.
- The error body and status mapping moved to `BuildingBlocks.AspNetCore`; ADR-010 later switched the
  body to RFC 9457 ProblemDetails.

---

## ADR-010 — Dogfood the full ResulTus suite

**Context.** The author of ResulTus owns this repository and uses it as a real test bed for the
package family. The goal is to exercise the packages in production-shaped code, not only the core
`Result` type.

**Decision.** Adopt the whole suite:

| Package | Use |
|---|---|
| `ResulTus` | Core result types (already in use) |
| `ResulTus.Extensions` | `Ensure`/`Map`/`Bind` in handlers (`LoginCommandHandler`) |
| `ResulTus.AspNetCore` | `ToHttpResult`/problem results; RFC 9457 ProblemDetails |
| `ResulTus.Validation` | `ValidationErrors`/`ValidationIssue` for structured failures |
| `ResulTus.Contracts` | `ContractValidator<T>` fluent validators and generated `[Contract]` validators |
| `ResulTus.Contracts.Mediator` | `ContractValidationBehavior` and the typed-result failure bridge |
| `ResulTus.SourceGenerators` | `[ResultErrors]`/`[ErrorFactory]` error factories per module |
| `ResulTus.Logging` | `LogAll` in `LoggingBehavior` through `IResultOutcome` |
| `ResulTus.Resilience` | Result-aware retry policy in `ResilienceBehavior` (replaces Polly) |
| `ResulTus.Testing` | `ShouldSucceed`/`ShouldFail` in handler tests |
| `ResulTus.Analyzers` | `RESULT001..009` as build-time warnings on every project |

**Consequences.**

- The error body is RFC 9457 ProblemDetails: `{ type, title, status, detail, code }` and validation
  failures carry `errors` per field. The frontend was updated to read `detail`/`errors`
  (`src/lib/problem.ts`).
- `ResultStatus.Map` keeps the legacy status codes (including `Failure` → 400) and delegates the rest to
  `ResultHttpStatus.GetStatusCode`.
- Validation runs before logging and short-circuits with a failed `Result<TResponse, RequestError>`
  carrying `ValidationErrors`; the host renders it through `ResulTus.AspNetCore`'s validation conversion.
  Validators derive from `ContractValidator<T>` (FluentValidation was removed in the Contracts
  migration) and are registered explicitly with `AddContractRequestValidation`; the rejection log keeps
  the request name and rejected field names.
- Error codes and messages live in generated factories (`CommonErrors`, `AuthErrors`, `WeatherErrors`,
  `DataTableErrors`) instead of inline `Error.X("CODE", ...)` calls.
- `ResulTus.Logging` logs every result inside `LoggingBehavior` through the non-generic
  `IResultOutcome` view added in ResulTus 1.4.0.

---

## ADR-011 — Railway-oriented handlers, no exceptions in the application layer

**Context.** After the ResulTus migration, the HTTP edges were railway-oriented but the Auth handlers
still used `TryGetValue`/`IsFailure`/early returns, the repositories caught every exception to build a
`Result`, and `IJwtTokenService.ValidateToken` returned a nullable tuple. The owner asked for ROP
through the application layer, and later for the last exception (request validation) to become data.

**Decision.** Handlers compose `Result` with `Bind`/`Ensure`/`Map`/`MapError`; they do not inspect
`IsSuccess` or `TryGetValue` in the middle of a flow. Repositories use `Result.TryAsync` and map the
captured exception to the module error (`CommonErrors.Database`, `DataTableErrors.*` — since ADR-013
through the mapper overload and `SqlErrorClassification`), so no `try/catch` remains in persistence.
`IJwtTokenService.ValidateToken` returns `Result<TokenIdentity>`.

The mediator contract carries the validation payload: `IRequestHandler<TRequest,TResponse>` returns
`Task<Result<TResponse, RequestError>>`, where `RequestError` pairs an `Error` with the optional
`ValidationErrors`. The contract validation behavior returns that failure instead of throwing
`RequestValidationException`, which was deleted together with its host mapping. `CurrentUser` exposes
`Result<int> UserIdResult`; endpoints compose it with `Match`.

Handlers keep composing the single-error `Result<T>` tier internally and cross into the mediator tier
once through `ToRequestResult`/`ToUnitRequestResult`, so the validation payload only exists at the
pipeline boundary.

**Consequences.** The application layer has a single failure path and no exception at all: validation,
identity, persistence and business errors arrive as results. The RFC 9457 `errors` member keeps its
shape because `BuildingBlocks.AspNetCore` renders `RequestError.ValidationErrors` through
`ResulTus.AspNetCore`. `BuildingBlocks.Abstractions` references `ResulTus.Validation` for that payload.
`ResilienceBehavior` inspects results instead of exceptions, so it retries only infrastructure
categories; its previous per-scope circuit breaker was removed because a scoped behavior cannot
accumulate failures across requests, so it never actually opened. The category is not the whole answer:
a database fault whose cause is the deployed schema or a missing grant is permanent, and
`SqlErrorClassification.IsPermanent` names those codes so the policy answers immediately instead of
repeating an attempt that cannot succeed (ADR-013). An unknown code is still retried, because guessing
"permanent" would hide a failure a second attempt could survive.

**Supersedes.** None. Complements ADR-010.

---

## ADR-012 - Result diagnostics, and logs that never carry a credential

**Context.** The mediator logged through `ResulTus.Logging` only: no span, no metric, and no way to
tell which handler a slow request spent its time in. Traces stopped at the HTTP span because the data
providers' activity sources were never subscribed. The request/response middleware logged full bodies,
which wrote login passwords and issued tokens to the log sink in clear text, and the correlation
identifier was returned to the client but never entered a log scope.

**Decision.** Adopt `ResulTus.Diagnostics`: `DiagnosticsBehavior` is the outermost pipeline behavior
and publishes one span plus one `ResultMetrics.Record` measurement per request. ServiceDefaults
subscribes to the `ResulTus` source and meter, and to the `Microsoft.Data.SqlClient` and
`StackExchange.Redis` sources, so a trace decomposes HTTP -> mediator -> query. Body logging moves to
`Debug` and passes through `LogBodyRedactor`, which masks credential-shaped members and omits non-JSON
bodies. TD-002 subsequently restricts body diagnostics to Development, excludes authentication,
jobs and machine-key requests, and omits raw query strings. `CorrelationIdMiddleware` pushes `CorrelationId`, `TraceId` and `SpanId` into a log scope, and
`LoggingBehavior` names the failing fields on a validation rejection. Logs travel over
`Serilog.Sinks.Seq` (CLEF over HTTP): Seq's OTLP ingest aborted the OTLP sink's batches, so only
traces and metrics use OTLP.

**Consequences.** A slow request is decomposable in Jaeger and its outcome is countable in Prometheus
without parsing logs. `Measure`/`MeasureAsync` do not cover `Result<TResponse, RequestError>`, so the
behavior composes `ActivitySource` + `ResultMetrics.Record`, the two primitives `Measure` composes
internally; typed-tier overloads upstream would let it call the helper instead. Raising the log level
of bodies is a deliberate loss: bodies are a debugging aid, and the audit trail already records method,
path, status, duration and user at Information. The ResulTus analyzers are pinned to `error` in
`.editorconfig`, so a dropped failure path fails the build.

**Supersedes.** None. Complements ADR-010 and ADR-011.

---

## ADR-013 - Classify SQL failures by their error number

**Context.** Every repository wrapped its work in `Result.TryAsync` and then wrote
`.MapError(error => CommonErrors.Database(error.Message))`. Two problems came with that. The client
received the SQL Server message, which names tables and constraints; and every failure collapsed into
the same `DATABASE_ERROR` code, so a missing stored procedure, an invalid column and a broken unique
key were indistinguishable from the outside — and from the logs, because nothing recorded the
exception either.

**Decision.** ResulTus 1.5.0 adds `Func<Exception, Error>` overloads to `Result.TryAsync` and
`Result.TryValueTaskAsync`, so the mapper now receives the exception instance instead of its message.
`SqlErrorClassification` (`BuildingBlocks.Infrastructure/Persistence`) reads `SqlException.Number` and
returns a stable code:

| Code | Numbers | Type | HTTP |
|------|---------|------|------|
| `DATABASE_PROCEDURE_MISSING` | 2812 | `Unexpected` | 500 |
| `DATABASE_COLUMN_MISSING` | 207 | `Unexpected` | 500 |
| `DATABASE_OBJECT_MISSING` | 208 | `Unexpected` | 500 |
| `DATABASE_QUERY_INVALID` | 102, 105, 156, 201, 206, 213, 4104, 8144, 8145 | `Unexpected` | 500 |
| `DATABASE_PERMISSION_DENIED` | 229, 230, 262, 300, 916, 15151, 15247 | `Unexpected` | 500 |
| `DATABASE_UNAVAILABLE` | 20, 40, 53, 64, 233, 622, 623, 701, 824, 825, 926, 945, 997, 1204, 4060, 4221, 9001, 9002, 10053, 10054, 10060, 10928, 10929, 11001, 18401, 18452, 18456, 18487, 18488, 40143, 40197, 40501, 40540, 40613, 42108, 42109, 49918, 49919, 49920 | `Unexpected` | 500 |
| `DATABASE_DEADLOCK` | 1205 | `Unexpected` | 500 |
| `DATABASE_CONSTRAINT_VIOLATION` | 2627, 2601, 547, 3960 | `Conflict` | 409 |
| `DATABASE_DATA_INVALID` | 241, 242, 245, 515, 2628, 8114, 8115, 8152 | `Validation` | 400 |
| `DATABASE_TIMEOUT` | -2, 1222 | `Timeout` | 504 |
| the caller's fallback | anything else | module-defined | 400 |

The table is a pure function of the number, held in a `FrozenDictionary` so a new failure is a
one-line change. Severity (`SqlException.Class`) is deliberately not consulted: it cannot be reproduced
in a unit test, and an unknown failure is better reported by the module that knows its own domain. Every
number in `SqlConfigurableRetryFactory.BaselineTransientErrors` of the referenced
Microsoft.Data.SqlClient resolves to a code, and a test enforces that invariant, so a failure the driver
would retry is never anonymous.

Faults the client cannot fix are `Unexpected` (500). Only a rule that the request itself broke is a
4xx: a constraint or snapshot conflict is 409, and a value the server cannot store is 400 — the status
those failures already had as `DATABASE_ERROR`, now with a code that names the cause. A timeout is 504,
and being `Timeout` it is retried by `ResilienceBehavior`. Each repository logs the exception with its
stack trace before classifying, and `CommonErrors.Database(string)` is gone, so no server text can reach
a problem detail. A module that needs its own code (`DataTableErrors.ConfigError`, ...) passes the
parameterless factory as the fallback.

**Consequences.** A deployment fault now answers 500 and names the missing object in the code, while a
duplicate key answers 409 and is no longer retried by `ResilienceBehavior`. The legacy
`DATABASE_ERROR` → 400 mapping is untouched: an unrecognized failure keeps the code and the status it
had before this change, so no existing client sees a different body for it. The classification is
pinned by tests, including the projection to HTTP, the absence of server text, and the driver's
transient list.

**Supersedes.** None. Complements ADR-011.

---

## ADR-014 - ResulTus.Mediator replaces the first-party mediator

**Context.** The first-party mediator dispatched requests through `MakeGenericType` over request
handler wrappers and discovered handlers by scanning module assemblies. ResulTus.Mediator 1.8.0
added wrapped-response behavior and decorator templates, so an open generic behavior over
`(TRequest, TSuccess, TError)` can target `Result<TResponse, RequestError>` without reflection.

**Decision.** Reference `ResulTus.Mediator` and `ResulTus.Mediator.SourceGenerators` (current
versions 1.9.0 and 1.10.0). `BuildingBlocks.Abstractions` maps `IRequest<T>`, `IRequestHandler<,>` and
`IPipelineBehavior<,>` onto the ResulTus mediator contracts with `Result<T, RequestError>`; handlers
return `ValueTask<Result<TResponse, RequestError>>`. The generator runs in `Arquitectura.Host` and
emits one closed dispatcher covering the public module handlers and behaviors. Behaviors keep their
order through `[PipelineBehavior]` (`ContractValidation -1000` from `ResulTus.Contracts.Mediator`,
`Diagnostics 0`, `Logging 20`, `Resilience 30`, `CacheInvalidation 40`). `ISender` remains as a thin
adapter over the generated `IMediator`; the custom mediator, handler wrapper and assembly scanning
are removed. Module DI extensions register contract validators and services explicitly; `Host` calls
`AddResulTusMediator()`.

**Consequences.** Request dispatch is compile-time generated and reflection-free, with the typed
`RequestError` and structured `ValidationErrors` intact. Adding a request still adds its contract and
handler in the module; the composition root regenerates the dispatcher at build time. Tests pin the
handler/behavior coverage, behavior ordering and the existing HTTP contracts.
