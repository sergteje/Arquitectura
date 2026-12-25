# Deployment

## Container image

The root `Dockerfile` builds and publishes `Arquitectura.Host` on .NET 11 and runs it as a non-root
user on port 8080.

```bash
docker build -t arquitectura .
docker run --rm -p 127.0.0.1:8080:8080 \
  -e ASPNETCORE_ENVIRONMENT=Development \
  -e ConnectionStrings__DefaultConnection="Server=host.docker.internal,1433;Database=Arquitectura;User Id=sa;Password=YOUR_PASSWORD;TrustServerCertificate=True" \
  -e Redis__Connection="host.docker.internal:6379" \
  -e Jwt__Key="$JWT_KEY" \
  arquitectura
```

## Docker Compose

```bash
# Windows Developer PowerShell / SSDT, from a clean checkout:
msbuild Arquitectura.Database/Arquitectura.Database.sqlproj /p:Configuration=Release
mkdir .db-artifacts
cp Arquitectura.Database/bin/Release/Arquitectura.Database.dacpac .db-artifacts/

# Configure unique local-development credentials in .env.
cp .env.example .env
# Fill SA_PASSWORD, JWT_KEY (at least 32 chars), GF_SECURITY_ADMIN_PASSWORD.
docker compose up -d --build
```

The DACPAC can alternatively come from the Integration workflow artifact built for the same commit.
Compose publishes it before starting the API and runs the idempotent metadata seed. Failed schema
publication or seeding prevents the API from starting. Existing data is not deleted automatically. When reusing an existing SQL volume, supply its current administrator password; changing the environment variable does not rotate the database login.

The development stack uses SQL Server 2025, Redis 8 and Seq 2026. Before upgrading an existing local stack from SQL Server 2022, Redis 7 or Seq 2024.3, make restorable backups of SQL databases and the stopped persistent Redis/Seq volumes (including Seq's encryption key, stored securely). These are supported forward upgrades ([SQL Server](https://learn.microsoft.com/en-us/sql/database-engine/install-windows/supported-version-and-edition-upgrades-2025), [Redis](https://redis.io/docs/latest/operate/oss_and_stack/install/upgrade/standalone/), [Seq](https://datalust.co/docs/upgrading)). Never downgrade the already-upgraded volumes or run `docker compose down --volumes` on local data you want to keep. Restore the pre-upgrade backups if rollback is necessary. CI uses disposable data; no real environment or existing local volume is modified by CI. The database project retains SQL Server 2022 compatibility level 160.

Services: `api` (Host), `frontend`, `sqlserver`, `redis`, `jaeger`, `seq`, `grafana`, `prometheus`.

The `api` service sets `ASPNETCORE_ENVIRONMENT=Development`, so Scalar and the Hangfire dashboard are
available. For a production environment, set `ASPNETCORE_ENVIRONMENT=Production` and provide
`ApiKey__Key`. Health endpoints (`/health`, `/alive`) are mapped in every environment, so the container
health check keeps working in production; they expose only the aggregate status, never check details.
Set `Health__RequireApiKey=true` to make `/health` require the `X-API-Key` header in Production
(`/alive` stays anonymous for liveness probes).

## Production profile

Use the separate `docker-compose.production.yml` file, never the development stack. This profile
builds the Vite frontend once, serves the static output through Caddy, and routes requests to the API
on the private Compose network. Only ports 80 and 443 are published; SQL and Redis are externally
managed services with certificate-validated TLS. The public DNS hostname must resolve to this host for
Caddy to acquire and renew certificates. Production browser authentication relies on TD-002. The API trusts forwarded addresses from the Caddy service only: `PROD_PROXY_IP` is its static address on `PROD_APP_SUBNET`. The dynamic allocation range `PROD_APP_DYNAMIC_RANGE` must be within `PROD_APP_SUBNET`, and the trusted static `PROD_PROXY_IP` must be outside it so dynamic containers cannot take the proxy address. Change all three together if the default private subnet conflicts with your network.

Provision the external database with the approved DACPAC and metadata seed using an administrative
deployment identity. Provide a **separate application login**, granted only the stored-procedure
execution and Hangfire permissions needed by the application; do not use sa or reuse the deployer.
The secure deployment startup checks reject sa, unencrypted or certificate-unvalidated SQL, unauthenticated
Redis, and weak JWT/machine credentials. SQL permissions still require review by the database administrator.

Put each secret in a separate file provisioned by your secret manager, outside the Git repository
(or under the gitignored .deployment-secrets directory). The non-root API container must be able to
read the mounted files; restrict their host permissions to the intended service identity. Do not copy
them into the image or put credentials in the frontend. The SQL file contains the connection string
with Encrypt=True and TrustServerCertificate=False, the Redis file contains its TLS connection string, 
and the two key files contain independent random keys of at least 32 bytes. The jobs API remains disabled in this profile.

```bash
cp .env.production.example .env.production
# Set the public hostname and secret file paths.
docker compose --env-file .env.production -f docker-compose.production.yml up -d --build
```

This production profile requires a deployment-level smoke test against the intended SQL, Redis and DNS
environment before release.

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
| `RateLimiting:<policy>:PermitLimit` / `WindowSeconds` | no | Separate scoped fixed-window policies, no queue. For automated E2E bursts use policy-specific overrides; see [rate limiting](docs/rate-limiting.md). |
| `Jobs:Api:Enabled` | no | `true` maps the `/api/jobs` admin surface (default `false`, routes are 404). Production requires a distinct `Jobs:Api:Key` supplied via `X-API-Key`; non-Production is loopback-only. |
| `Notifications:Email:Enabled` | no | Kill switch for notification emails. Default `false`: nothing is enqueued or sent. |
| `Notifications:Email:Host` / `Port` | when enabled | SMTP endpoint. Port defaults to `587` (mandatory STARTTLS); port `465` uses implicit TLS. Relays without TLS or with invalid certificates are rejected before authentication or message delivery. |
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
`20261224_WeatherForecast_TemperatureC_AggregateMetadata`,
`20261225_ExportRequests_DurableDispatch`).

## Export storage and recovery

Both Compose configurations mount the dedicated `export-data` volume at `/app/exports`, writable by the non-root API user. Keep this volume when replacing or restarting containers: SQL records contain references to these files. Do not mount it into public web roots or remove it while requests remain downloadable. Deploy the export SQL migration/procedures before restarting updated workers, and drain old workers first. For multi-host replicas, use a shared, persistent volume mounted at the same path on every worker/reader; a standalone Docker named volume is scoped to one host. See [export reliability](docs/export-reliability.md) for quotas, lease recovery and cleanup policy.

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
