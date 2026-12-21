# Technical Debt

Tracked known issues, ordered by impact. Each item names the affected area and the intended fix.

## Open

### 1. Legacy password hashes are upgraded lazily
- **Where**: `Modules/Auth/Modules.Auth/Features/Auth/PasswordHasher.cs`,
  `Features/Auth/Handlers/AuthHandlers.cs`.
- **Context**: new hashes use PBKDF2-HMAC-SHA256 with a random salt. Existing unsalted SHA-256 hashes
  still verify and are rehashed automatically on the next successful login.
- **Impact**: accounts that never log in again keep the legacy hash indefinitely.
- **Fix**: optionally add a one-off background migration that rehashes known credentials, or force a
  password reset for dormant accounts.

### 2. `DatabaseHealthCheck` hardcodes the Weather table
- **Where**: `Arquitectura.Host/Web/HealthChecks/DatabaseHealthCheck.cs`.
- **Impact**: a database check coupled to one module's table.
- **Fix**: replace with a generic `SELECT 1` connectivity check (the existing `SqlServerHealthCheck`
  already covers this), or move the table-specific check into the Weather module.

### 3. Health endpoints are public
- **Where**: `Arquitectura.ServiceDefaults/Extensions.cs`.
- **Impact**: `/health` and `/alive` are anonymous in every environment. They expose only the aggregate
  status, never check details, but are reachable.
- **Fix**: restrict at the network/gateway layer if the deployment requires it.

## Resolved

- **`RedisCacheService` used Newtonsoft.Json** — `RedisCacheService` now serializes with
  `System.Text.Json` and no project references `Newtonsoft.Json` directly. `Hangfire.Core` still
  requires it transitively, so it stays centrally pinned at `13.0.4` to keep the NU1903 advisory
  closed. Cached payloads keep the same JSON shape (`WeatherForecastDto`, `PaginatedResponse<T>`).
  Pinned by `Arquitectura.Tests/Caching/RedisCacheServiceTests.cs`.
- **Unhandled exception details exposed to clients** — `GlobalExceptionHandler` answered
  `exception.Message` in the `detail` of every problem response. The 500 fallback now returns
  `An unexpected error occurred.`; the message still reaches the log through `LogError(exception, ...)`.
  The exceptions mapped to a 4xx keep their message, because that detail is deliberate API feedback.
- **Database error details exposed to clients** — `CommonErrors.Database(string detail)` is gone.
  `SqlErrorClassification` (`BuildingBlocks.Infrastructure/Persistence`) picks a stable code from the
  SQL Server error number: `DATABASE_PROCEDURE_MISSING` (2812), `DATABASE_COLUMN_MISSING` (207),
  `DATABASE_OBJECT_MISSING` (208), `DATABASE_CONSTRAINT_VIOLATION` (2627, 2601 → 409),
  `DATABASE_UNAVAILABLE` (53, 4060, 18456) and `DATABASE_ERROR` as the fallback. The repositories log
  the exception with its stack trace and return a fixed message, so no server text reaches the client.
- **Legacy DataTable config/data surface** — the legacy `/config` and data routes, their handlers and
  the legacy config/`sp_GetTableData` procedures were retired in T12; preferences, views, definitions,
  grid data and export now use the stored-procedure-backed DataTable module and the React DataGrid.
- **Unsalted SHA-256 password hashing** — replaced by salted PBKDF2-HMAC-SHA256 (210k iterations) with
  transparent rehash on successful login; legacy hashes still verify.
- **Duplicate Redis connections** — the distributed cache now runs on the single shared
  `IConnectionMultiplexer`; `Microsoft.Extensions.Caching.StackExchangeRedis` was removed.
- **Health endpoints Development-only** — `/health` and `/alive` are mapped in every environment.
- **`MessagePack` advisory (NU1902)** — upgraded to 3.1.12.
- **Legacy projects on disk** — `Arquitectura.Api`, `Application`, `Domain`, `Infrastructure` and
  `Persistence` were deleted; the solution only contains the modular monolith.
- **`.sqlproj` not buildable from the dotnet CLI** — `Arquitectura.Cli.slnf` excludes the SQL project
  and the frontend esproj, so `dotnet build Arquitectura.Cli.slnf` works; use Visual Studio / SSDT or
  `sqlpackage` to build and deploy `Arquitectura.Database`.
- **Hand-rolled result pattern** — replaced by ResulTus 1.3.0.
- **MediatR** — replaced by a first-party mediator.
- **Caching behavior that still ran the handler on a hit** — replaced by explicit read-through caching.
- **Cache invalidation on every non-query** — scoped to the Weather write commands.
- **Retries on non-idempotent commands** — limited to `IResilientRequest`.
- **DataTable user id read from `userId`** — now read from the `sub` claim.
- **Hardcoded JWT fallback secret** — removed; `Jwt:Key` is mandatory.
- **`Application → Persistence` and `Domain → ASP.NET Core` dependencies** — eliminated.
