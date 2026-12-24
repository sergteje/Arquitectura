# ResulTus contracts migration

Objective: replace FluentValidation with `ResulTus.Contracts` and `ResulTus.Contracts.Mediator` across the Weather, Auth and DataTable modules, following the ResulTus migration guide, and remove every FluentValidation dependency.
Branch: `feat/contracts-migration` from `master`; delivery: `ask-on-risk`; forecast: approximately 700–900 authored changed lines.
Runners: Release .NET build and test project, frontend `test:run`, `lint` and `build` (unchanged frontend, regression gate).

## Specs

- **S1 — User request (verbatim):** “Pues ResulTus ya está actualizado docs/contracts-migration.md además todos los paquetes han subido de versión por qué ahora incorporan skills”.
- **S2 — Validators (CV-70):** every production validator (3 Weather, 3 Auth, 15 DataTable) derives from `ContractValidator<T>`; validation runs through `ResulTus.Contracts.Mediator`'s `ContractValidationBehavior` registered via the typed-result bridge.
- **S3 — RequestError bridge (CV-71):** validation failures map through the consumer-side factory `errors => new RequestError(CommonErrors.ValidationError(), errors)`; `ResulTus.Contracts` stays independent of `RequestError`/`CommonErrors`.
- **S4 — Golden comparison (CV-72):** representative invalid requests for each validator compare field paths, messages, codes and issue order before and after; intentional differences are documented below.
- **S5 — Removal and guards (CV-73, CV-74, CV-75):** remove `FluentValidation`, `FluentValidation.DependencyInjectionExtensions` and `ResulTus.Validation.FluentValidation`; register validators explicitly (no assembly scanning); keep rejection logging (request name and distinct field names); add architecture tests that fail if FluentValidation is reintroduced.
- **S6 — Compatibility:** HTTP contract, validation error messages, field paths, status codes and `errors` map shape stay unchanged; only internal `ValidationErrors` issue codes switch to `Contract.*`.

## Tasks

- T1 | S1–S6 | inline | done | validators, DI registrations, logging mapper, Golden test, architecture guard, docs/tests | Risk: item 3 (observable `ValidationErrors` field paths/codes for invalid DataTable GroupBy requests).

## Log

### L1 — User request

> Pues ResulTus ya está actualizado docs/contracts-migration.md además todos los paquetes han subido de versión por qué ahora incorporan skills

Context: ResulTus `main` (commit `a335dc3`) ships `docs/contracts-migration.md` and released the 25-package skill wave on NuGet. `feat/resultus-skills-bump` (PR #49) bumped every ResulTus package to the published versions before this migration branch.

### L2 — Implementation

- Packages: added `ResulTus.Contracts` and `ResulTus.Contracts.Mediator` 1.1.0; removed `FluentValidation`, `FluentValidation.DependencyInjectionExtensions` and `ResulTus.Validation.FluentValidation` from central versions and every project. Modules reference `ResulTus.Contracts`; `BuildingBlocks.Infrastructure` and `Arquitectura.Host` reference `ResulTus.Contracts.Mediator`.
- Validators: all 21 production validators derive from `ContractValidator<T>`. `DataTableValidators` keeps validator-level `When`, `RuleForEach(...).ChildRules(...)` and `SetValidator(new DataTableViewRequestShapeValidator())`; primitive `GroupBy` string element rules use a `Custom` rule that reports `GroupBy[i]` relative failures, preserving the indexed field paths and messages.
- Pipeline: removed `ValidationBehavior`; `ContractValidationBehavior` from `ResulTus.Contracts.Mediator` is auto-discovered by the mediator generator at order `-1000`. `AddContractRequestValidation<TRequest, TSuccess>` (plus async variant) registers the validator through `AddContractTypedResultValidation` and swaps in `LoggingContractValidationFailureMapper`, which preserves the rejection log (`RequestName`, distinct field names) and builds `RequestError` from `CommonErrors.ValidationError()`.
- Registrations: Weather (3), Auth (3) and DataTable (15) register validators explicitly with their response types; `AddValidatorsFromAssembly` is gone.
- Removed `FluentValidation.ValidationException` arms from `GlobalExceptionHandler` (validation is data and never throws `ValidationException`); updated its tests.
- Tests: `ValidationBehaviorTests` now exercises `ContractValidationBehavior` + our registration/mapper (invalid, valid, multiple rules, async validator, no validator, logging, `ResulTus.Testing` assertions). Existing validator tests switched to `ResulTus.Testing` `TestValidate`/`WithMessage`. Added `ContractValidationGoldenTests` and `ValidationPackageBoundaryTests`.

### L3 — Golden comparison (before → after)

Captured with representative invalid requests for every validator before the migration (FluentValidation) and after (`ContractValidator<T>`):

- Messages: identical for every rule (all rules declare explicit `WithMessage`).
- Issue order: identical (rules remain in declaration order; nested collection children preserve index order).
- Fields: identical for every validator, including indexed `Request.GroupBy[0]`, `Request.GroupBy[1]` and `Configuration.GroupBy[0]` paths.
- Codes: changed from FluentValidation validator names (`NotEmptyValidator`, `MaximumLengthValidator`, `PredicateValidator`, `GreaterThanValidator`, `InclusiveBetweenValidator`, `EmailValidator`, `MinimumLengthValidator`, `EqualValidator`, `GreaterThanOrEqualValidator`, `NotNullValidator`) to ResulTus default codes (`Contract.NotEmpty`, `Contract.MaximumLength`, `Contract.Must`, `Contract.GreaterThan`, `Contract.InclusiveBetween`, `Contract.EmailAddress`, `Contract.MinimumLength`, `Contract.Equal`, `Contract.GreaterThanOrEqualTo`, `Contract.NotNull`). The HTTP `errors` map does not expose codes; messages and fields are unchanged.

### L4 — Verification

- `dotnet build Arquitectura.Cli.slnf -c Release`: 0 warnings / 0 errors.
- Backend tests: 532/532 (includes golden comparison for all 21 validators and the FluentValidation boundary guard).
- Frontend: unchanged; `npm run test:run` 90/90, `npm run lint` clean, `npm run build` OK.
- Risk: item 3 (internal ValidationErrors issue codes changed from FluentValidation validator names to `Contract.*`; messages, fields, order, HTTP status and `errors` map unchanged).

### L5 — Delivery and native review

- PR #50 merged into `master` at `67fdb75` (commit `6ea5efb`).
- Native review lineage `review-e272089d7c0a29d5` (risk, readability, reliability): approved and acknowledged (`authority: burned`). Informational advisories: R2-1 duplicated GroupBy `Custom` rule in DataTable validators, R2-2 duplicated registration bridge/mapper body, R3-wiring-dispatch test coverage, R3-boundary-brittleness guard lookup, R3-mojibake-fixtures pre-existing test data. None blocks delivery; they are follow-up candidates.

### L6 — Review advisories addressed (2026-12-24)

- R2-1: extracted `DataTableGroupByRules` and `DataTableLimits.MaxGroupByColumnLength`; both validators call the shared helper.
- R2-2: deduplicated validator/mapper registration in `ContractValidationServiceCollectionExtensions` and centralized `RequestError` construction in `ValidationFailureErrors`.
- R3-wiring-dispatch: added a generated-mediator dispatch test (`GeneratedMediator_DispatchesInvalidRequestThroughContractValidation`) sending `LoginCommand` through `ISender` and asserting the validation failure fields.
- R3-boundary-brittleness: `ValidationPackageBoundaryTests` now locates the repo via `Directory.Packages.props` + `Arquitectura.slnx`, skips with a clear reason outside a source checkout, and scans the output directory recursively for `FluentValidation*.dll`.
- R3-mojibake-fixtures: corrected the Spanish `Pronósticos` titles in the DataTable test fixtures; repository mojibake scan is clean.
- Verification: Release build 0 warnings/0 errors; backend 533/533.
