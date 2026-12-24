# Deployment

## Container image

The root `Dockerfile` builds and publishes `Arquitectura.Host` on .NET 11 and runs it as a non-root
user on port 8080.

```bash
docker build -t arquitectura .
docker run --rm -p 8080:8080 \
  -e ConnectionStrings__DefaultConnection="Server=host.docker.internal,1433;Database=Arquitectura;User Id=sa;Password=YOUR_PASSWORD;TrustServerCertificate=True" \
  -e Redis__Connection="host.docker.internal:6379" \
  -e Jwt__Key="your-super-secret-key-min-32-chars-long!" \
  arquitectura
```

## Docker Compose

```bash
cp .env.example .env
docker compose up -d
```

Services: `api` (Host), `frontend`, `sqlserver`, `redis`, `jaeger`, `seq`, `grafana`, `prometheus`.

The `api` service sets `ASPNETCORE_ENVIRONMENT=Development`, so Scalar and the Hangfire dashboard are
available. For a production environment, set `ASPNETCORE_ENVIRONMENT=Production` and provide
`ApiKey__Key`. Health endpoints (`/health`, `/alive`) are mapped in every environment, so the container
health check keeps working in production; they expose only the aggregate status, never check details.
Set `Health__RequireApiKey=true` to make `/health` require the `X-API-Key` header in Production
(`/alive` stays anonymous for liveness probes).

## Required configuration

| Key | Required | Notes |
|-----|----------|-------|
| `ConnectionStrings:DefaultConnection` | yes | SQL Server. Also enables Hangfire. |
| `Redis:Connection` | yes | Redis endpoint. |
| `Jwt:Key` | yes | Symmetric signing key (min 32 chars). Host refuses to start without it. |
| `Jwt:Issuer` | no | Defaults to `Arquitectura`. |
| `Jwt:Audience` | no | Defaults to `ArquitecturaClients`. |
| `ApiKey:Key` | production | Required by `ApiKeyMiddleware` in Production. |
| `Health:RequireApiKey` | no | `true` makes `/health` require `X-API-Key` in Production; `/alive` stays anonymous. Defaults to `false`. |
| `RateLimiting:PermitLimit` / `WindowSeconds` / `QueueLimit` | no | Fixed-window limiter applied to every API group. Defaults: `100` requests per `60` seconds, queue `10`. Raise `PermitLimit` (for example `1000`) for automated end-to-end bursts. |
| `Jobs:Api:Enabled` | no | `true` maps the `/api/jobs` admin surface (default `false`, routes are 404). Production requires `X-API-Key`; non-Production is loopback-only. |
| `Notifications:Email:Enabled` | no | Kill switch for notification emails. Default `false`: nothing is enqueued or sent. |
| `Notifications:Email:Host` / `Port` | when enabled | SMTP endpoint. Port defaults to `587`; MailKit uses `SecureSocketOptions.Auto`. |
| `Notifications:Email:UserName` / `Password` | no | SMTP credentials when the relay requires authentication. Keep them in environment variables/user secrets, never in `appsettings.json`. |
| `Notifications:Email:From` / `Recipients` | when enabled | Sender address and default recipient list (`Notifications__Email__Recipients__0`, `...__1`, ...). |
| `Notifications:Email:EventRecipients:FailureAlert` / `JobSucceeded` / `JobFailed` | no | Optional per-event recipient lists; `null`/omitted falls back to `Recipients`; an explicitly empty list disables that event type. |
| `Notifications:Email:DeduplicationWindowMinutes` | no | Deduplication window per `(Error.Code, first stack frame)` in minutes. Default `15`; suppressed occurrences are reported on the next alert. |
| `Notifications:Email:JobEventWindowMinutes` | no | Digest window per `(JobType, Method, Outcome)` in minutes. Default `60`; suppressed occurrences are reported on the next alert. |
| `Notifications:Email:UseSharedDeduplication` | no | `true` uses the Redis shared deduplication store (`arquitectura:notifications:dedup:`), required for multiple API instances; Redis failures log and fall back to the in-memory store. Default `false`. |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | no | OTLP endpoint for traces and metrics (`http://jaeger:4317`). |
| `Seq:Url` | no | Enables the Serilog Seq sink. Uses Seq's ingestion URL (`http://seq:5341`), not the UI (`5342`). |
| `OTEL_TRACES_ENDPOINT` / `SEQ_OTLP_ENDPOINT` | no | Compose-only overrides for the two values above. |

Use environment variables (`Jwt__Key`, `ConnectionStrings__DefaultConnection`, …), user secrets, or a
secret manager. Never commit secrets.

## Build

```bash
# CLI build: excludes the SQL project and the frontend esproj
dotnet build Arquitectura.Cli.slnf -c Release

# Tests (xunit v3 4.x runs on Microsoft.Testing.Platform via global.json)
dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release
```

Package versions are centralized in `Directory.Packages.props` (Central Package Management) and the
SDK is pinned in `global.json`. Deploy **one** artifact: the `Arquitectura.Host` publish output or the
container image; the module assemblies ship inside it.

`Arquitectura.slnx` is the full Visual Studio solution and includes `Arquitectura.Database.sqlproj`,
which requires SSDT. Use `Arquitectura.Cli.slnf` on machines without Visual Studio.

## Aspire (local development)

```bash
dotnet run --project Arquitectura.AppHost
```

The AppHost orchestrates `Arquitectura.Host` (health checked at `/health`) and the Vite frontend.

## Database

`Arquitectura.Database` is a SQL Server project (`.sqlproj`) that must be built with Visual Studio /
MSBuild SSDT — `dotnet build` on the CLI cannot import `Microsoft.Data.Tools.Schema.SqlTasks.targets`.
Deploy it with `sqlpackage` or through Visual Studio. It includes the application tables, the
`sp_User_*`, `WeatherForecast_*` and DataTable stored procedures (for example `sp_GetTableDefinitions`,
`sp_WeatherForecast_GridData`, `sp_CreateExportRequest` and `sp_CompleteExportRequest`). Existing
databases must apply the idempotent scripts in `Arquitectura.Database/Migrations`
(`20261219_UserTablePreferences_ToJson`, `20261221_ExportRequests_ExtendedColumns`,
`20261224_WeatherForecast_TemperatureC_AggregateMetadata`).

## Notification emails

With `Notifications:Email:Enabled=true`, two event families are delivered through Hangfire jobs that
render embedded HTML/text templates and send through MailKit (`IEmailSender`):

- **Failure alerts.** Actionable failures (mediator results with `ErrorType` `Failure`, `Timeout` or
  `Unexpected`, and unhandled exceptions that answer 5xx) enqueue `SendFailureAlertJob`. The
  request/logging path only enqueues: an enqueue failure is logged and swallowed. Alerts are
  deduplicated per `(Error.Code, first stack frame)` (request name/HTTP source when no stack frame
  exists) over `Notifications:Email:DeduplicationWindowMinutes`; duplicates are suppressed and
  their count is reported on the next alert. The email carries structured metadata only (code, type,
  source, first stack frame, HTTP method/path, user id, correlation id, trace id, timestamp,
  occurrence count) and never request/response bodies, tokens or exception messages.
- **Job lifecycle events.** The Host's Hangfire `IApplyStateFilter` observes succeeded and failed
  background jobs and enqueues `SendJobLifecycleEventJob` with job id, type, method, queue, outcome,
  timestamp, succeeded duration and failed exception type only; it never carries arguments, payloads,
  exception messages or stack traces. Notification jobs are excluded with
  `[BackgroundJobEventExcluded]`. Events are digested per `(JobType, Method, Outcome)` over
  `Notifications:Email:JobEventWindowMinutes` using the same immediate-first/suppressed-count
  semantics as failure alerts.

`Recipients` is the default list; `EventRecipients:FailureAlert`, `EventRecipients:JobSucceeded` and
`EventRecipients:JobFailed` override it per event type (an explicitly empty list disables that event).
Deduplication is in-memory per process by default; set `UseSharedDeduplication=true` to use the Redis
store shared across instances (Redis failures log and fall back to the in-memory store).

## Health checks

`GET /health` runs the `self` check plus `sqlserver`, `hangfire` and `redis` checks; `GET /alive` runs the `live`-tagged
self check. Both are mapped in every environment and return the aggregate status only. With
`Health:RequireApiKey=true`, `/health` requires the API key in Production.
