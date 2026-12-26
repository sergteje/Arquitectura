# Arquitectura

> **Work in progress.** A production-minded reference application that demonstrates a **modular monolith** on **.NET 11**, with a React 19 frontend.

## Tech Stack

### Backend
- .NET 11 (ASP.NET Core Minimal API) + Aspire for local orchestration
- Modular monolith: `Auth`, `Weather`, `DataTable` modules over shared `BuildingBlocks`
- ResulTus.Mediator 1.9.0 (source-generated mediator: commands, queries, pipeline behaviors)
- [ResulTus 1.8.0](https://www.nuget.org/packages/ResulTus) result pattern
- Dapper + SQL Server (stored procedures)
- JWT bearer authentication with PBKDF2 password hashing
- Redis distributed cache
- ResulTus contracts validation, resilience and Mapper
- Hangfire background jobs
- OpenTelemetry, health checks, Serilog
- OpenAPI + Scalar API reference

### Frontend
- React 19, Vite, TypeScript
- Zustand, TanStack Query, TanStack Table v9, TanStack Virtual
- shadcn/ui
- Reusable DataGrid (`src/components/data-grid/`) with renderer registry and cache-first persistence

### Infrastructure
- Docker + Docker Compose
- SQL Server, Redis
- Jaeger (tracing), Seq (logs), Prometheus + Grafana

## Getting Started

### Prerequisites

- [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)
- [Node.js 26+](https://nodejs.org/)
- [Docker Desktop](https://www.docker.com/products/docker-desktop)

### Quick Start (Docker)

```bash
cp .env.example .env
# Fill SA_PASSWORD, JWT_KEY, and GF_SECURITY_ADMIN_PASSWORD.
# Build/copy the current DACPAC into .db-artifacts first (see DEPLOYMENT.md).
docker compose up -d --build
```

| Service | URL |
|---------|-----|
| API | http://localhost:8080 |
| Scalar UI | http://localhost:8080/scalar |
| OpenAPI document | http://localhost:8080/openapi/v1.json |
| Frontend | http://localhost:5173 |
| Seq (UI) | http://localhost:5342 |
| Jaeger | http://localhost:16686 |
| Grafana | http://localhost:3000 (admin / configured password) |

### Local Development (no Docker)

```bash
# Backend (CLI solution filter excludes the SQL project and the frontend esproj)
dotnet build Arquitectura.Cli.slnf
dotnet run --project Arquitectura.Host --launch-profile https
# API: https://localhost:44358 (Scalar at /scalar)

# Frontend
cd Arquitectura.Client
npm install
npm run dev
```

The client reads `VITE_API_URL` and falls back to `http://localhost:8080`; set
`VITE_API_URL=https://localhost:44358` in `Arquitectura.Client/.env.local` (or `.env`) when using
the HTTPS launch profile.

### Configuration / User Secrets

Secrets are never hardcoded. Configure them through `appsettings`, environment variables or user secrets:

```bash
cd Arquitectura.Host
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<your local SQL connection string>"
dotnet user-secrets set "Jwt:Key" "<your unique randomly generated key of at least 32 bytes>"
dotnet user-secrets set "Jwt:Issuer" "Arquitectura"
dotnet user-secrets set "Jwt:Audience" "ArquitecturaClients"
```

`Jwt:Key` is mandatory: the host refuses to start without it. Browser-facing endpoints use JWT authentication. `ApiKey:Key` protects machine endpoints in Production; a separate `Jobs:Api:Key` is required when the jobs API is enabled.

## Project Structure

```
Arquitectura/
├── Directory.Build.props              # Shared TFM, Nullable, ImplicitUsings, LangVersion
├── Directory.Packages.props           # Central Package Management (single source of versions)
├── global.json                        # Pins SDK 11.0.101 and enables the MTP test runner
├── Arquitectura.Host/                 # Single ASP.NET Core entry point (composition root)
├── BuildingBlocks/
│   ├── BuildingBlocks.Abstractions/   # Shared technical contracts (mediator, persistence, caching, identity)
│   ├── BuildingBlocks.AspNetCore/     # Result → IResult mapping (RFC 9457 ProblemDetails)
│   └── BuildingBlocks.Infrastructure/ # Mediator, behaviors, Dapper/Redis primitives, health checks
├── Modules/
│   ├── Auth/                          # Modules.Auth + Modules.Auth.Api + Modules.Auth.Infrastructure
│   ├── Weather/                       # Modules.Weather + Modules.Weather.Api + Modules.Weather.Infrastructure
│   └── DataTable/                     # Modules.DataTable + Modules.DataTable.Api + Modules.DataTable.Infrastructure
├── Arquitectura.ServiceDefaults/      # Aspire defaults, OpenTelemetry, Serilog, health
├── Arquitectura.AppHost/              # Aspire orchestration → Arquitectura.Host
├── Arquitectura.Database/             # SQL Server project (tables, stored procedures)
├── Arquitectura.Client/               # React frontend
├── Arquitectura.Tests/                # Unit, integration, architecture and endpoint tests
└── Arquitectura.Cli.slnf              # CLI solution filter (excludes SQL project + esproj)
```

See [ARCHITECTURE.md](ARCHITECTURE.md), [MODULE_BOUNDARIES.md](MODULE_BOUNDARIES.md) and [ADR/](ADR/) for the design rationale. The [Nexara laboratory roadmap](docs/laboratorio-nexara.md) defines the reusable platform work; the ERP itself is out of scope.

## Build & Packages

- **Central Package Management**: all NuGet versions live in `Directory.Packages.props`. Project files
  contain `<PackageReference Include="X" />` without a `Version`.
- **`Directory.Build.props`** sets `net11.0`, `Nullable`, `ImplicitUsings` and `LangVersion` once for
  every C# project.
- **`global.json`** pins the SDK and enables `Microsoft.Testing.Platform` (xunit v3 4.x).
- **Solution folders** in `Arquitectura.slnx` group the projects (`Backend/Host`,
  `Backend/BuildingBlocks`, `Backend/Modules/*`, `Backend/Tests`, `Infrastructure`, `Frontend`).
  They are a Visual Studio organization aid only; they do not move DLLs or change deployment.
- **Agent skills**: ResulTus packages ship consumer-facing skills; run
  `dotnet-package-skills install` from the repository root to copy the skills for the referenced
  packages into `.agents/skills/` (gitignored). The tool is installed with
  `dotnet tool install -g dotnet-package-skills --prerelease`.
- In a modular monolith you deploy **one** artifact: `dotnet publish Arquitectura.Host` (or the Docker
  image). Module assemblies travel inside that publish folder; they are not deployed individually.

## Architecture Notes

- **Modular monolith**: one deployable, modules with hard boundaries and their own persistence.
- **CQRS via ResulTus.Mediator**: source-generated commands and queries, with pipeline behaviors for diagnostics, contract validation, logging, resilience and cache invalidation.
- **Persistence**: Dapper over stored procedures; modules own their SQL.
- **Results**: `ResulTus` `Result`/`Result<T>` with a typed `Error`; the HTTP mapping is RFC 9457 ProblemDetails (`detail`, `code`, validation `errors`).
- **Validation**: validators derive from `ResulTus.Contracts.ContractValidator<T>` and run through `ContractValidationBehavior`; rejection logs carry the request name and rejected field names.
- **Caching**: explicit read-through (`QueryCachingExtensions.GetOrSetAsync`) instead of a behavior, because `Result<T>` is not serializable.
- **API docs**: native OpenAPI + Scalar (`/openapi/v1.json`, `/scalar`).
- **DataGrid**: backend-defined definitions, providers, preferences, personal and shared views, nested filters, multi-level grouping with configurable aggregates and leaf detail rows, and async CSV and Excel (.xlsx) export through `IExportFileStorage`; see [docs/datagrid.md](docs/datagrid.md) for the frontend API, renderers and persistence.

## API Endpoints

See [ENDPOINT_INVENTORY.md](ENDPOINT_INVENTORY.md) for the full, authoritative list.

## Testing

```bash
dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj

cd Arquitectura.Client
npm run test:run   # Vitest + RTL
npm run lint
npm run build
npm run test:e2e   # Playwright (requires SQL Server and the API at the URL configured for the client: local .env uses https://localhost:44358, fallback http://localhost:8080; start the API with policy-specific RateLimiting__auth__PermitLimit, RateLimiting__read__PermitLimit, RateLimiting__write__PermitLimit and RateLimiting__export__PermitLimit overrides (e.g. 1000) for test bursts)
```

Backend tests cover handlers, validators, hashing, caching, result mapping, DataTable SQL/provider
contracts, architecture isolation and endpoint smoke tests. Frontend tests cover the DataGrid engine,
renderers, query hooks, persistence/sync, components and WeatherList.

## Deployment

See [DEPLOYMENT.md](DEPLOYMENT.md). Known technical debt is tracked in [TECHNICAL_DEBT.md](TECHNICAL_DEBT.md).

## License

MIT
