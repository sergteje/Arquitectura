# AGENTS.md — Arquitectura

## Solution Structure (modular monolith, .NET 11)

```
Arquitectura.slnx
├── Backend (.NET 11)
│   ├── Arquitectura.Host                  # Single entry point: middleware, DI composition, endpoint maps
│   ├── BuildingBlocks/
│   │   ├── BuildingBlocks.Abstractions    # ResulTus.Mediator contracts, jobs abstraction, IDbConnectionFactory, IUnitOfWork,
│   │   │                                  # IDistributedCacheService, ICurrentUser, Entity, Specification
│   │   ├── BuildingBlocks.AspNetCore      # Result → RFC 9457 ProblemDetails mapping
│   │   └── BuildingBlocks.Infrastructure  # Mediator adapter, behaviors, Hangfire jobs, Dapper/Redis primitives, notifications, health checks
│   ├── Modules/Auth/                      # Modules.Auth + .Api + .Infrastructure
│   ├── Modules/Weather/                   # Modules.Weather + .Api + .Infrastructure
│   ├── Modules/DataTable/                 # Modules.DataTable + .Api + .Infrastructure
│   ├── Arquitectura.ServiceDefaults       # OpenTelemetry, Serilog, health checks, service discovery
│   ├── Arquitectura.Tests                 # xUnit v3: unit, architecture, endpoint
│   └── Arquitectura.Database              # SQL Server project (tables + stored procedures)
├── Frontend (React 19)
│   └── Arquitectura.Client                # Vite + React 19 + Zustand + TanStack Query
└── Arquitectura.AppHost                   # Aspire orchestration → Arquitectura.Host
```

The legacy layered projects (`Arquitectura.Api`, `Arquitectura.Application`, `Arquitectura.Domain`,
`Arquitectura.Infrastructure`, `Arquitectura.Persistence`) were removed. The solution only contains the
modular monolith above.

## Developer Commands

### Backend
```powershell
dotnet build Arquitectura.Cli.slnf                # CLI build (excludes SQL project + esproj)
dotnet build Arquitectura.Host/Arquitectura.Host.csproj
dotnet run --project Arquitectura.Host --launch-profile https   # https://localhost:44358, Scalar at /scalar
dotnet run --project Arquitectura.AppHost        # Aspire dashboard, orchestrates Host + Client
```

### Frontend
```powershell
cd Arquitectura.Client
npm run dev      # Vite dev server, port 5173
npm run build    # TypeScript build + Vite production
npm run lint     # ESLint
```

### Testing
```powershell
dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj
cd Arquitectura.Client
npm run test:run
npm run test:e2e -- weather.spec.ts   # focused registration/login and Weather CRUD smoke
npm run test:e2e   # needs SQL Server and the API matching VITE_API_URL (local .env: https://localhost:44358; fallback http://localhost:8080); use policy-specific RateLimiting__auth__PermitLimit, RateLimiting__read__PermitLimit, RateLimiting__write__PermitLimit and RateLimiting__export__PermitLimit overrides (e.g. 1000) for test bursts
```

The automated .NET and Playwright suites are the primary verification path. The live SQL/Redis and
Auth tests are exercised by disposable CI. `test-api.ps1` and `test-auth.ps1` remain optional manual
smoke scripts for an already running disposable local development API (HTTPS localhost:44358), not
automated test gates or replacements for the suites above. `test-quick.ps1` is a deprecated one-off
registration helper retained for backwards convenience, not used by CI. Do not run these scripts
against production or external environments.

CI (`.github/workflows/build.yml`) runs `dotnet build Arquitectura.Cli.slnf -c Release` and the test
project on every push and pull request to `master`, plus a `frontend` job on Node 26 that runs
`npm ci`, `npm run lint`, `npm run test:run` and `npm run build` in `Arquitectura.Client`. The
Integration workflow orchestrates the core Integration, Deployment smoke, Auth lifecycle and Grid
benchmark checks on exact `master` pushes and PRs; they share one same-run candidate DACPAC, with a
separate upgrade baseline. Only the Grid matrix is omitted on positively classified docs-only
changes; unrecognized or uncertain changes run both sizes. All other gates remain unchanged, and
the standalone manual Grid workflow remains available (see [Grid benchmark](docs/grid-benchmark.md)). The SQL
project is built with Windows SSDT and deployed only to disposable SQL Server in CI; live Redis,
Playwright, provenance-bound ordinary/live module coverage gates, high-cardinality SQL benchmarks and
fixable high/critical image vulnerability gates are part of CI. Dependency Security audits the full
NuGet/npm graphs and PR dependencies; image scans also run weekly. The temporary, exact upstream
Caddy binary advisory exceptions and their expiry are documented in `docs/ci-integration.md`.
No workflow deploys a real environment. See `docs/ci-integration.md`.
Follow [the performance testing contract](docs/performance-testing.md) for risk-based acceptance of
high-volume queries, persistence, concurrency and background work in this laboratory and future ERP modules.
Heavy profiles are explicit opt-in; preserve exact CI evidence, representative scope and fixtures, SQL/HTTP
failure categories and reproducible baselines. Do not invent a production SLO or weaken ordinary gates.

### Docker
```powershell
docker compose up -d --build   # configure .env and build DACPAC first (see DEPLOYMENT.md)
```

## Build & Packages

- `Directory.Build.props` centralizes `TargetFramework` (net11.0), `Nullable`, `ImplicitUsings`,
  `LangVersion`, deterministic builds, `TreatWarningsAsErrors` and `Features` `runtime-async=on` for
  every C# project; builds must stay warning-free. `Directory.Packages.props` also enables central
  transitive pinning for patched transitive packages (for example `Microsoft.Bcl.Cryptography`,
  `Newtonsoft.Json` required by `Hangfire.Core`, and `YamlDotNet` required by Aspire).
- `Directory.Packages.props` enables **Central Package Management**. Never add a `Version` to a
  `PackageReference`; update the version in the central file instead.
- `global.json` pins SDK `11.0.101` and enables the `Microsoft.Testing.Platform` runner (xunit v3 4.x).
- Host and AppHost executable dependency graphs have committed `packages.lock.json` files; CI and the
  Host container restore in locked mode. On intentional dependency changes, regenerate and review the
  lockfiles using `docs/nuget-locks.md`. Do not bypass locked mode in ordinary CI.
- `Arquitectura.slnx` groups projects into solution folders (`Backend/Host`, `Backend/BuildingBlocks`,
  `Backend/Modules/*`, `Backend/Tests`, `Infrastructure`, `Frontend`). This is Visual Studio
  organization only; it does not move DLLs or change deployment.

## Architecture Rules

1. **One entry point**: only `Arquitectura.Host` composes modules. It may use `Modules.*.Contracts.*`,
   `Modules.*.Api` (`MapXEndpoints`), the `AddXModule` DI extensions and the module `Infrastructure`
   project for composition only.
2. **Contract boundary**: a module exposes DTOs and commands/queries in `Modules.X.Contracts` and its
   Minimal API map in `Modules.X.Api`. Other modules and the Host must not touch a module's `Domain`,
   `Features` or `Persistence`.
3. **Minimal API**: endpoints live in `Modules.X.Api`, are grouped with `MapGroup`, and use
   `BuildingBlocks.AspNetCore` (`ResultStatus`, `ToHttpResult`, `ToNoContentResult`); errors are RFC 9457 ProblemDetails. Do not
   reintroduce MVC controllers.
4. **No shared domain**: each module owns its entities and repositories. No cross-module entity reuse.
5. **No circular dependencies**: modules never reference each other; communication is through contracts
   or `BuildingBlocks` abstractions.
6. **BuildingBlocks is business-free**: `Abstractions` has no package dependencies beyond the ResulTus
   suite (core, pure Result extensions, validation and mediator);
   `Infrastructure` never references a module.
7. **Results**: use the full ResulTus suite. Errors come from generated `[ResultErrors]` factories, not
   inline `Error.X("CODE", ...)`. HTTP bodies are RFC 9457 ProblemDetails (`detail`, `code`, validation
   `errors`). Do not reintroduce a custom result type or error body.
8. **Caching**: explicit read-through via `QueryCachingExtensions.GetOrSetAsync`; never cache
   non-round-trippable results.
9. **Resilience**: only idempotent requests implement `IResilientRequest`.
10. **Configuration**: Options-based, no hardcoded secrets. `Jwt:Key` is mandatory. Local secrets live in
    **user secrets** (`Arquitectura.Host` carries a `UserSecretsId`): `appsettings.json` ships no key and
    no connection string, so a fresh clone must run
    `dotnet user-secrets set "Jwt:Key" "<value>" --project Arquitectura.Host` and set
    `ConnectionStrings:DefaultConnection` the same way. Docker compose reads the untracked `.env`, whose
    template is `.env.example`.
11. **API docs**: OpenAPI at `/openapi/v1.json`, Scalar UI at `/scalar`. Do not reintroduce Swashbuckle.
12. **ROP in application code**: handlers compose with `Bind`/`Ensure`/`Map`/`MapError`; repositories
    use `Result.TryAsync`, never `try/catch`. Validation is data, not an exception: validators derive
    from `ResulTus.Contracts.ContractValidator<T>` and are registered explicitly via
    `AddContractRequestValidation`; the contract validation behavior short-circuits with
    `ValidationErrors`. Do not reintroduce FluentValidation. `CurrentUser` exposes
    `Result<int> UserIdResult`. Use native `Ensure` (lazy predicates/error factories), `Bind` and
    `Map` for sequential validation and result propagation. Checking authentication and positive actor
    remains explicit where required; preserve the first failure, cancellation and authorization order.
    `if` is appropriate for real branches and resource/stream/job lifecycle decisions.
    See `odd/tasks/rop-review.md` for the cross-cutting audit and rationale.

## Persistence

- Dapper + stored procedures; each module owns its repository implementations in
  `Modules.X.Infrastructure/Persistence`.
- Stored procedures in use:
  - Auth: `sp_User_GetByEmail`, `sp_User_GetById`, `sp_User_Create`, `sp_User_Update`, `sp_User_Exists`
  - Weather: `dbo.WeatherForecast_GetAll|GetById|Create|Update|Delete`
  - DataTable: `sp_GetTableDefinitions`, `sp_GetTableDefinition`, `sp_GetUserTablePreferences`,
    `sp_SaveUserTablePreferences`, `sp_DeleteUserTablePreferences`, `sp_GetUserTableViews`,
    `sp_GetUserTableViewById`, `sp_CreateUserTableView`, `sp_UpdateUserTableView`,
    `sp_DeleteUserTableView`, `sp_SetDefaultUserTableView`, `sp_CreateExportRequest`,
    `sp_GetExportRequest`, `sp_CompleteExportRequest`, `sp_WeatherForecast_GridData`
- **Known gap**: none. DataTable persistence (including export) goes through stored procedures only;
  legacy config/data routes and `sp_GetTableData` were removed in T12.
- Failures are classified, not forwarded: each repository passes a mapper to `Result.TryAsync`, logs the
  exception with its stack trace, and returns `SqlErrorClassification.Classify(exception)`
  (`BuildingBlocks.Infrastructure/Persistence`). The table maps the SQL Server number to one of ten
  `DATABASE_*` codes (ADR-013); `exception.Message` never reaches a client.

## Infrastructure

| Service | Port | Notes |
|---------|------|-------|
| API (Host) | 8080/8081 | HTTP/HTTPS (container) / 44358 local HTTPS |
| Frontend | 5173 | Vite dev |
| SQL Server | 1433 | Docker (see `.env`) |
| Redis | 6379 | Docker |
| Seq (logs) | 5341 ingest / 5342 UI | Docker |
| Jaeger | 16686 | Docker |
| Grafana | 3000 | Docker (admin / configured password) |
| Hangfire | /hangfire | Development only |
| Scalar | /scalar | API reference UI |

## Frontend

Read [FRONTEND_ARCHITECTURE.md](FRONTEND_ARCHITECTURE.md) before any frontend change: it defines the
approved target architecture, migration boundaries, session/scope invariants, UI conventions and
acceptance criteria. Distinguish current structure from target; do not make a mass folder migration.


Mandatory for every UI change: follow the [25 enterprise visual design rules](FRONTEND_ARCHITECTURE.md#61-normas-de-diseño-visual-empresarial--fe-rules-454)
and the [visual acceptance gate](FRONTEND_ARCHITECTURE.md#111-gate-visual-obligatorio--fe-rules-454).
Reuse current tokens/components; use real functionality with safe fictional fixtures, never invented
features. Before completion, open the real application and individually review actual desktop,
tablet and mobile captures of relevant states, theme/locale, contrast and keyboard behavior.
Fix problems, recapture and review; link safe evidence on the PR when applicable. Code review or a
green CI alone is not visual acceptance. Documentation-only changes do not require a UI redesign.

```
src/components/data-grid/  src/components/  src/pages/  src/lib/constants.ts (API_BASE)
```
The frontend defaults to `API_BASE = http://localhost:8080` and reads `detail`/`errors` through `src/lib/problem.ts`.
HTTP contracts are frozen: see `ENDPOINT_INVENTORY.md`.

The reusable DataGrid lives in `src/components/data-grid/` (`core`, `engine`, `components`,
`adapters`, `renderers`, `hooks`, `persistence`, `types`, `utils`) and is exported from the public
barrel without TanStack Table types. `WeatherList` consumes it through
`<DataGrid tableKey="WeatherForecasts">`. Public API, renderer and persistence documentation is in
[docs/datagrid.md](docs/datagrid.md).

## Known Technical Debt

Repository-side audit remediations are closed in `TECHNICAL_DEBT.md`. The maintainer confirmed development and CI only when closing [#54](https://github.com/sergteje/Arquitectura/issues/54); review deployed logs and rotate affected credentials if applicable before a future production release (see `docs/authentication-deployment.md`). Accepted limitation: legacy password hashes are
rehashed lazily on the next successful login (`Arquitectura.Database/Maintenance/20261221_AuditLegacyPasswordHashes.sql`
lists dormant legacy accounts). `/health` runs `sqlserver`, `hangfire` and `redis` checks and can
require the API key in Production (`Health:RequireApiKey=true`).

## Project Skills

Project skills live in `.agents/skills/` (gitignored; indexed in `.atl/skill-registry.md`):
- `arquitectura-datagrid` — DataGrid/DataTable feature workflow across backend, SQL, React and docs.
- `resultus-adoption` — ordered ResulTus package adoption slices and analyzer handling.
- `sql-server-live-probe` — live SQL Server 2022 probe recipe for stored procedures.
- `gentle-ai-native-review` — native review lifecycle and recovery.

ResulTus packages also ship consumer skills (`resultus`, `resultus-contracts`,
`resultus-contracts-mediator`, `resultus-mediator`, `resultus-resilience`, `resultus-analyzers` and
the rest of the family). Install or refresh them from the repository root with
`dotnet-package-skills install` (tool: `dotnet tool install -g dotnet-package-skills --prerelease`).
