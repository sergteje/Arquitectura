# Technical Debt

Tracked known issues, ordered by impact. Each item names the affected area and the intended fix.

## Open

Second audit baseline: `master` at `749aa72` (2026-12-25), implementation starts after [PR #78](https://github.com/sergteje/Arquitectura/pull/78) refreshed the ResulTus dependencies. Verified cases and acceptance tests are linked below. P1 = high priority; P2 = correction or hardening; P3 = maintenance improvement. Move items to Resolved only after their correcting PR is integrated and verification evidence is recorded. Development and CI only; reassess operational credential/log verification before introducing a real deployment; see [authentication deployment checklist](docs/authentication-deployment.md).

- **A01 (P1) — Correct Hangfire retry and delete state transitions** ([#79](https://github.com/sergteje/Arquitectura/issues/79)).
- **A02 (P1) — Isolate frontend queries and synchronization by authenticated session** ([#80](https://github.com/sergteje/Arquitectura/issues/80)).
- **A03 (P1) — Prevent a stale preference sync from undoing reset** ([#81](https://github.com/sergteje/Arquitectura/issues/81)).
- **A04 (P1) — Require encryption for configured SMTP notifications** ([#82](https://github.com/sergteje/Arquitectura/issues/82)).
- **A05 (P2) — Separate DataGrid detail and normal page cache keys** ([#83](https://github.com/sergteje/Arquitectura/issues/83)).
- **A06 (P2) — Make grouped row identity and hierarchy ordering unambiguous** ([#84](https://github.com/sergteje/Arquitectura/issues/84)).
- **A07 (P2) — Use valid precise group drill-down filters and visible error states** ([#85](https://github.com/sergteje/Arquitectura/issues/85)).
- **A08 (P2) — Return correct Weather update/delete outcomes for missing rows** ([#86](https://github.com/sergteje/Arquitectura/issues/86)).
- **A09 (P2) — Prevent overflow in legacy Weather pagination** ([#87](https://github.com/sergteje/Arquitectura/issues/87)).
- **A10 (P2) — Prevent concurrent read-through from resurrecting stale cache entries** ([#88](https://github.com/sergteje/Arquitectura/issues/88)).
- **A11 (P2) — Make Redis and Hangfire readiness checks reliable** ([#89](https://github.com/sergteje/Arquitectura/issues/89)).
- **A12 (P2) — Include rejected authentication and rate-limit requests in audit trail** ([#90](https://github.com/sergteje/Arquitectura/issues/90)).
- **A13 (P2) — Clarify grouped export semantics and recover status polling failures** ([#91](https://github.com/sergteje/Arquitectura/issues/91)).
- **A14 (P2) — Bound DataGrid filter sizes and define literal pattern semantics** ([#92](https://github.com/sergteje/Arquitectura/issues/92)).
- **A15 (P2) — Avoid quadratic grouped-row rendering and default to bounded virtualization** ([#93](https://github.com/sergteje/Arquitectura/issues/93)).
- **A16 (P2) — Introduce measurable module coverage gates including live integration evidence** ([#94](https://github.com/sergteje/Arquitectura/issues/94)).
- **A17 (P2) — Harden reproducibility and scheduled dependency security scanning** ([#95](https://github.com/sergteje/Arquitectura/issues/95)).
- **A18 (P3) — Lock the application NuGet dependency graph for reproducible restoration** ([#96](https://github.com/sergteje/Arquitectura/issues/96)).
- **A19 (P3) — Validate complete integration guarantees for master and minimize duplicate SQL builds** ([#97](https://github.com/sergteje/Arquitectura/issues/97)).

## Resolved

- **TD-002 — Harden credential handling and authentication boundaries** ([#54](https://github.com/sergteje/Arquitectura/issues/54)) — [PR #70](https://github.com/sergteje/Arquitectura/pull/70) separates browser JWT and machine credentials, requires a dedicated jobs key and keeps machine secrets out of claims/audit output. Follow-up regression coverage restricts raw body diagnostics to Development, excludes authentication/jobs/machine traffic, omits query strings, masks additional credential aliases and exercises Production-configured login/read/jobs boundaries against disposable SQL/Redis. The maintainer confirmed development and CI only: deployed-log review and credential rotation are currently not applicable; follow `docs/authentication-deployment.md` before production. No live credentials have been accessed or rotated.

- **TD-001 — Complete the authentication session lifecycle** ([#53](https://github.com/sergteje/Arquitectura/issues/53)) — [PR #72](https://github.com/sergteje/Arquitectura/pull/72) implements independent refresh sessions, atomic rotation and logout revocation. [Live SQL/browser lifecycle](https://github.com/sergteje/Arquitectura/actions/runs/51777168510) and [full Integration](https://github.com/sergteje/Arquitectura/actions/runs/51777168505) passed. Existing account-wide refresh credentials are revoked by deployment migration; follow `docs/auth-session-migration.md`.
- **TD-003 — Make Docker startup reproducible and separate production deployment** ([#55](https://github.com/sergteje/Arquitectura/issues/55)) — [PR #64](https://github.com/sergteje/Arquitectura/pull/64) ensures provisioned development DB, same-origin API routing, managed production secrets and TLS reverse proxy. [Deployment smoke](https://github.com/sergteje/Arquitectura/actions/runs/51775755110) passed; actual external production environment still requires deployment-level validation.
- **TD-004 — Partition and tune API rate limiting** ([#56](https://github.com/sergteje/Arquitectura/issues/56)) — [PR #68](https://github.com/sergteje/Arquitectura/pull/68) separates per-user/trusted-IP request budgets without a queue; [Build and concurrent endpoint regression](https://github.com/sergteje/Arquitectura/actions/runs/51774312843) passed.
- **TD-005 — Make export dispatch and job outcomes reliable** ([#57](https://github.com/sergteje/Arquitectura/issues/57)) — [PR #73](https://github.com/sergteje/Arquitectura/pull/73) implements durable SQL dispatch, leases and fencing, atomic CSV publication, bounded quotas, expiry and cleanup, and a persistent container volume. [Integration](https://github.com/sergteje/Arquitectura/actions/runs/51780007864) and [Deployment smoke](https://github.com/sergteje/Arquitectura/actions/runs/51780007854) passed.
- **TD-006 — Extend CI to validate SQL, Redis and browser workflows** ([#58](https://github.com/sergteje/Arquitectura/issues/58)) — [PR #69](https://github.com/sergteje/Arquitectura/pull/69) validates SQL upgrades, real SQL/Redis contracts, Playwright, test/coverage reports, container build and critical-fixable vulnerabilities. [Integration](https://github.com/sergteje/Arquitectura/actions/runs/51776353084) passed 19/19 browser scenarios without flaky retries.
- **TD-007 — Define grid access control and safe export policy** ([#59](https://github.com/sergteje/Arquitectura/issues/59)) — [PR #71](https://github.com/sergteje/Arquitectura/pull/71) allows only the reviewed shared WeatherForecasts projection, gates definitions/grid/views/exports and preserves numeric values while neutralizing formula-like CSV text. [Build](https://github.com/sergteje/Arquitectura/actions/runs/51774955825) passed.
- **TD-008 — Enforce complete module boundaries** ([#60](https://github.com/sergteje/Arquitectura/issues/60)) — [PR #67](https://github.com/sergteje/Arquitectura/pull/67) discovers module projects dynamically, checks compiled assembly references and restricts Host/API use of implementation types with NetArchTest. Negative dependency tests and Coverlet-compatible metadata checks are verified by [Build](https://github.com/sergteje/Arquitectura/actions/runs/51777889625); final combined workflow evidence is recorded in the PR.

- **TD-009 — Align diagnostic coverage and HTTP error semantics** ([#61](https://github.com/sergteje/Arquitectura/issues/61)) — [PR #65](https://github.com/sergteje/Arquitectura/pull/65) aligns generated contract validation with outer diagnostic behavior, classifies unknown persistence errors as unexpected HTTP 500 failures, and documents compatibility. PR build and [master build](https://github.com/sergteje/Arquitectura/actions/runs/51774112848) passed.
- **TD-010 — Benchmark and bound grouped DataGrid queries** ([#62](https://github.com/sergteje/Arquitectura/issues/62)) — [PR #66](https://github.com/sergteje/Arquitectura/pull/66) and [PR #73](https://github.com/sergteje/Arquitectura/pull/73) enforce deterministic paging, a bounded grouped result and row, byte and time export quotas. The [real SQL Grid benchmark](https://github.com/sergteje/Arquitectura/actions/runs/51780007912) passed 8/8 at 100k and 250k rows. The static-data snapshot consistency limitation is documented.

- **Legacy password hashes are upgraded lazily** — a legacy unsalted SHA-256 hash cannot be rehashed
  without the plain-text password, so the login flow upgrades it on the next successful login
  (`PasswordHasher.NeedsRehash`). Dormant accounts that never log in again keep the legacy hash; the
  read-only maintenance query `Arquitectura.Database/Maintenance/20261221_AuditLegacyPasswordHashes.sql`
  lists them so operators can decide whether to force a reset once the deferred password-reset/email
  flow (ROADMAP item 2) exists. Accepted risk, documented instead of locking accounts out.
- **`DatabaseHealthCheck` hardcoded the Weather table** — the check was removed together with its
  `database` readiness entry; `SqlServerHealthCheck` already covers connectivity with `SELECT 1`.
  `/health` now runs `sqlserver`, `hangfire` and `redis`.
- **Health endpoints were public** — `/health` can now require the API key in Production with
  `Health:RequireApiKey=true` (`ApiKeyMiddleware`); `/alive` stays anonymous for liveness probes and
  Development bypasses the check. Covered by `Arquitectura.Tests/Host/ApiKeyMiddlewareTests.cs`.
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
