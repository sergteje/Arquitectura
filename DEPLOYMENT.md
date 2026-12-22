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
| `Notifications:Email:Enabled` | no | Kill switch for failure alert emails. Default `false`: nothing is enqueued or sent. |
| `Notifications:Email:Host` / `Port` | when enabled | SMTP endpoint. Port defaults to `587`; MailKit uses `SecureSocketOptions.Auto`. |
| `Notifications:Email:UserName` / `Password` | no | SMTP credentials when the relay requires authentication. Keep them in environment variables/user secrets, never in `appsettings.json`. |
| `Notifications:Email:From` / `Recipients` | when enabled | Sender address and recipient list (`Notifications__Email__Recipients__0`, `...__1`, ...). |
| `Notifications:Email:DeduplicationWindowMinutes` | no | Deduplication window per `(Error.Code, first stack frame)` in minutes. Default `15`; suppressed occurrences are reported on the next alert. |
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
`sp_User_*`, `WeatherForecast_*` and DataTable stored procedures (including `sp_DeleteUserTableConfig`).

## Failure alert emails

With `Notifications:Email:Enabled=true`, actionable failures (mediator results with `ErrorType`
`Failure`, `Timeout` or `Unexpected`, and unhandled exceptions that answer 5xx) enqueue a Hangfire
job (`SendFailureAlertJob`) that renders the embedded HTML and text templates and sends them through
MailKit. The request/logging path only enqueues: an enqueue failure is logged and swallowed. Alerts
are deduplicated per `(Error.Code, first stack frame)` — result failures without a stack use the
request name/HTTP source — within `DeduplicationWindowMinutes`; later occurrences are suppressed and
their count is reported on the next alert. The email carries structured metadata only (code, type,
source, first stack frame, HTTP method/path, user id, correlation id, trace id, timestamp,
occurrence count) and never request/response bodies, tokens or exception messages. Deduplication is
in-memory per process (single-instance MVP).

## Health checks

`GET /health` runs the `self` check plus `sqlserver`, `hangfire` and `redis` checks; `GET /alive` runs the `live`-tagged
self check. Both are mapped in every environment and return the aggregate status only. With
`Health:RequireApiKey=true`, `/health` requires the API key in Production.
