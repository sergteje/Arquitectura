# ResulTus adoption slices

Objective: adopt the published ResulTus packages in Arquitectura slice by slice, removing the
workarounds each package replaces.
Branch: feat/resultus-adoption-logging-validation (slice 1; later slices get their own branches/PRs)
Delivery strategy: ask-on-risk
Test runner: `dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release`; frontend `npm run test:run` in `Arquitectura.Client`

## Specs

### S1 - Ordered adoption plan

User request (verbatim): "Vamos en orden. GO"

Approved order (one PR per slice, each bumping only its packages and updating docs/tests):
1. Logging 1.8.0 + Validation.FluentValidation 1.8.0 + Testing 1.8.0 (this slice).
2. AspNetCore 1.9.0.
3. Diagnostics 1.9.0.
4. Resilience 1.0.0 + Resilience.DependencyInjection 1.0.0.
5. Mapper 1.0.0 + Mapper.SourceGenerators 1.0.0 (remove Mapster).
6. SourceGenerators 1.8.0 + Analyzers 1.8.0 + Mediator.SourceGenerators 1.9.0.

Contracts 0.2.0 was initially left out of that pass; it was adopted later in Contracts 1.1.0 through
`feat/contracts-migration` (see `odd/tasks/contracts-migration.md`), which replaced FluentValidation
across Weather, Auth and DataTable. P3 packages stay out until real use.
Each slice updates central package versions, removes the corresponding workaround, runs Release build,
full backend tests and frontend CI (test/lint/build).

### S2 - Logging behavior uses typed logging overloads

- `Directory.Packages.props`: `ResulTus.Logging` 1.8.0.
- `LoggingBehavior` logs the typed `Result<TResponse, RequestError>` failure directly through
  `LogAll(logger, requestError => requestError.Error, levelSelector)`; no `Result.Failure(...)`
  projection. Success debug line, cancellation/exception logs and failure alert enqueueing stay
  unchanged.

### S3 - Validation behavior aggregates through the package

- `Directory.Packages.props`: `ResulTus.Validation.FluentValidation` 1.8.0, `ResulTus.Testing` 1.8.0.
- `ValidationBehavior` calls `request.ValidateAllValueTaskAsync(validators, cancellationToken)` instead
  of iterating validators manually; failure log (field names only), `RequestError` with
  `CommonErrors.ValidationError()` and `ValidationErrors` stay unchanged.

### S4 - Tests and docs

- Tests cover typed logging behavior and multi-validator aggregation/order without changing existing
  outcomes.
- `ROADMAP.md` records slice 1 delivered and keeps the remaining slices; this document records commands
  and evidence.

## Tasks

| ID | Spec | Route | Status | Commit |
| --- | --- | --- | --- | --- |
| T1 | S1-S4 (slice 1: Logging/Validation/Testing bump, behaviors, tests, docs) | inline | done | `9e8cf54` |
| T2 | S1 slice 2 (AspNetCore 1.9.0) | inline | done | `7f97394` |
| T3 | S1 slice 3 (Diagnostics 1.9.0) | inline | done | `58e2f32` |
| T4 | S1 slice 4 (Resilience 1.0.0 + DI 1.0.0) | inline | done | `6057309` |
| T5 | S1 slice 5 (Mapper 1.0.0, remove Mapster) | inline | done | `e506799` |
| T6 | S1 slice 6 (SourceGenerators/Analyzers 1.8.0 + Mediator.SourceGenerators 1.9.0) | inline | done | slice 6 commit on `feat/resultus-adoption-generators-analyzers` |

## Log

### L1 - user request (2026-12-23)

> Vamos en orden. GO

Context: after the owner published all ResulTus packages needed by Arquitectura and approved the
slice plan in order, slice 1 = Logging 1.8.0 + Validation.FluentValidation 1.8.0 + Testing 1.8.0.

### L2 - slice 1 implementation and verification (2026-12-23)

- Bumped `ResulTus.Logging`, `ResulTus.Validation.FluentValidation` and `ResulTus.Testing` to 1.8.0;
  left every other package on its current version for its own slice.
- `LoggingBehavior` calls typed `response.LogAll(logger, static requestError => requestError.Error, levelSelector)`
  instead of projecting `Result.Failure`; success debug line, cancellation/exception logs and failure
  alert enqueueing are unchanged.
- `ValidationBehavior` replaces the manual validator loop with
  `request.ValidateAllValueTaskAsync(validators, cancellationToken)`; field-only rejection log,
  `VALIDATION_ERROR` `RequestError` and `ValidationErrors` payload are unchanged.
- Added tests for typed error logging and for multi-validator aggregation plus async validator
  execution. Updated `ROADMAP.md` follow-up context/Contracts decision and `ARCHITECTURE.md` logging
  wording.
- Checks: `dotnet build Arquitectura.Cli.slnf -c Release` 0 warnings/0 errors; backend 480/480;
  frontend 80/80, `npm run lint` clean, `npm run build` OK.
- Risk: none (package bump and behavior-preserving adoption; mediator log/validation contract tests).

### L3 - slice 2 AspNetCore implementation and verification (2026-12-23)

- Bumped `ResulTus.AspNetCore` to 1.9.0.
- `RequestResultHttpResults` now delegates to typed `ResulTus.AspNetCore` conversions with the
  `RequestError` projector, validation selector and legacy `ResultStatus.Map` selector in `ToHttpResult`,
  `ToNoContentHttpResult`, `ToCreatedHttpResult` (fixed and value-driven location) and
  `ToAcceptedHttpResult`; `RequestError.ToProblemHttpResult` uses the new `ValidationErrors` problem
  helper instead of the object-result workaround.
- `ResultHttpResults` single-error wrappers delegate to the package with `ResultStatus.Map`;
  `ResultStatus.ToProblemHttpResult` uses the package's status-selector overload. Legacy status
  mapping remains unchanged.
- Added tests for validation-aware 204/202 success shapes, value-driven `Created` location, the
  `RequestError` validation problem helper and preserved legacy failure mapping; updated ROADMAP.
- Checks: Release build 0 warnings/0 errors; backend 485/485; frontend 80/80, lint clean, build OK.
- Risk: none (HTTP mapping delegates to the published package; existing status/problem details pinned).

### L4 - slice 3 Diagnostics implementation and verification (2026-12-23)

- Bumped `ResulTus.Diagnostics` to 1.9.0.
- `DiagnosticsBehavior` now calls typed `MeasureValueTaskAsync` with a per-closed-request
  `ResultDiagnosticsOptions` carrying `ActivityKind.Internal` and the `mediator.request` tag; it
  returns `timed.Result` and removes the manual `Activity`/`Stopwatch`/`ResultMetrics.Record` wiring.
- Added `DiagnosticsBehaviorTests` for the success and failure span tags; updated ROADMAP.
- Checks: Release build 0 warnings/0 errors; backend 487/487; frontend 80/80, lint clean, build OK.
- Risk: none (telemetry behavior delegated to the package with tag parity pinned by tests).

### L5 - slice 4 Resilience implementation and verification (2026-12-23)

- Bumped `ResulTus.Resilience` and added `ResulTus.Resilience.DependencyInjection` at 1.0.0; added the
  package reference to `BuildingBlocks.Infrastructure`.
- Added `MediatorResiliencePolicy` (configuration section `Resilience:Mediator` bound to
  `ResilienceOptions` with 3 attempts / 400 ms / factor 2 defaults, shared transient classifier and
  typed `OnRetry<RequestError>` warning log), `AddMediatorResilience` default registration and
  `AddMediatorResilience<TRequest>` keyed registration.
- `ResilienceBehavior` resolves the keyed policy for its request type with the default fallback,
  removes hardcoded retry constants and the manual attempt counter, and keeps exhaustion logging.
  Weather registers keyed policies for `GetWeatherForecastQuery` and `GetWeatherForecastByIdQuery`.
- Added `Resilience:Mediator` defaults to `appsettings.json`; updated ROADMAP and feature tracking.
- Checks: Release build 0 warnings/0 errors; backend 489/489; frontend 80/80, lint clean, build OK.
- Risk: medium before tests (retry/config/circuit path); covered by existing behavior tests plus
  configured-attempts and keyed-policy tests.

### L6 - slice 5 Mapper implementation and verification (2026-12-23)

- Added `ResulTus.Mapper` and `ResulTus.Mapper.SourceGenerators` 1.0.0 to central packages and the
  Weather module; removed `Mapster` from central packages, the Weather csproj, handlers and README.
- Added generated `WeatherForecastMapper` (`ToDto(CreateWeatherForecastRequest)`) with `Id` ignored
  (the read-only computed `TemperatureF` is not mapped by the generator); create/update handlers use
  `WeatherForecastMapper.Instance` and keep their identity assignment. Added mapper unit test.
- Updated ROADMAP/feature tracking and README wording.
- Checks: Release build 0 warnings/0 errors; backend 490/490; frontend 80/80, lint clean, build OK.
- Risk: none (compile-time mapping replaces two Mapster calls; create/update tests pin behavior).

### L8 - package skill wave version bump (2026-12-24)

- Bumped every ResulTus package in `Directory.Packages.props` to the published skill-wave versions
  verified on NuGet: `ResulTus`/`Extensions` 1.8.0, `Logging` 1.9.0, `Validation` 1.8.0,
  `Validation.FluentValidation` 1.9.0, `Testing` 1.10.0, `AspNetCore` 1.10.0, `Diagnostics` 1.10.0,
  `Resilience`/`Resilience.DependencyInjection` 1.1.0, `Mapper`/`Mapper.SourceGenerators` 1.1.0,
  `SourceGenerators` 1.9.0, `Analyzers` 1.9.0, `Mediator` 1.9.0, `Mediator.SourceGenerators` 1.10.0.
- Checks: `dotnet build Arquitectura.Cli.slnf -c Release` 0 warnings/0 errors; backend 528/528.
- Risk: none (published minor package bump; behavior pinned by existing tests).

### L7 - slice 6 generators/analyzers implementation and verification (2026-12-23)

- Bumped `ResulTus.SourceGenerators` and `ResulTus.Analyzers` to 1.8.0 and
  `ResulTus.Mediator.SourceGenerators` to 1.9.0.
- Resolved `RESULTGEN003` duplicate error codes by splitting `USER_NOT_FOUND` into
  `USER_NOT_FOUND_BY_ID` (Auth) and `RECURRING_JOB_NOT_FOUND` (Jobs), updating the Jobs tests that
  asserted the recurring-job code.
- Enabled `RESULT009` only in production code via `.editorconfig`; suppressed it in the test project
  where tests intentionally construct arbitrary `Error` values for HTTP mapping/classification. Build
  remains warning-free; constraint-aware mediator closure compiles and the full suite passes.
- Checks: Release build 0 warnings/0 errors; backend 490/490; frontend 80/80, lint clean, build OK.
- Risk: none (generator/analyzer adoption; duplicate-code taxonomy made distinct).

### L8 - Package alignment after the ResulTus evolution release (2026-12-27; #206)

- ResulTus issue #276 closed; all 13 new packages published and independently verified at NuGet.org, and the post-release baselines and main CI are green (ResulTus main `681a2a2cd1adea26e34564bca4c32d21af5eec35`).
- Verified all 18 existing direct central package references against the official NuGet.org stable index. Updated 12: Core 1.9.0, Analyzers 1.9.1, AspNetCore 1.13.0, Contracts 1.2.0, Extensions 1.10.0, Mapper and Mapper.SourceGenerators 1.3.0, Mediator 1.11.0 and Mediator.SourceGenerators 1.12.0, SourceGenerators 1.9.3, Validation 1.9.0 and Workflow 0.4.0. The other six were already current. No new package, dependency family or feature change.
- Regenerated both executable lock files from the exact previous master `77f5e46ac883f98ceea055c35da07a3c7bf65a01` and this exact central version matrix using SDK 11.0.101 and the repository's NuGet.org-only audit configuration; isolated GitHub Actions run with contents:read permission [52023018576](https://github.com/sergteje/Arquitectura/actions/runs/52023018576) (no production or package publishing). Unlocked restore succeeded; the subsequent locked restore (`-p:CI=true`) succeeded and retained both exact hashes. Generated bytes recovered from artifact 17941042488, matching its SHA-256 digest and the independent log copy; no manual lock edits. Host still has 110 entries and AppHost 66; no added packages and no third-party package outside ResulTus changed. Project reference version ranges reflect only the updated ResulTus versions.
- Adoption of newly available APIs, Result/ROP simplification, and generator opt-ins remain separate work, so dependency compatibility is tested independently here. Full exact-commit CI (build, analyzers/generators, integration, coverage, security, locked restore and existing frontend tests) remains the merge gate.
