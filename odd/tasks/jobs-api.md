# Hangfire Jobs API

Objective. Expose one admin HTTP API to manage Hangfire jobs (stats, recurring, failed, details,
trigger/retry/delete) without returning job arguments or payloads. Branch `feat/jobs-api`.
Test runner: `dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release`.

## Specs

- **S1 — Surface and auth.** Single group `/api/jobs` under `Arquitectura.Host/Web/Jobs`. Mapped only
  when `Jobs:Api:Enabled=true` (default `false`, so otherwise 404). In Production the existing
  `ApiKeyMiddleware` requires `X-API-Key`; outside Production the group only accepts loopback
  requests and answers 403 `JOBS_API_FORBIDDEN` otherwise. When Hangfire is not configured
  (`IHangfireJobsService.IsAvailable == false`) every route answers 503 `JOBS_UNAVAILABLE`. The group
  uses the `fixed` rate limiter like every API group.
- **S2 — Stats.** `GET /api/jobs/stats` → `{ servers, recurring, enqueued, queues, scheduled,
  processing, succeeded, failed, deleted, queueDetails: [{ name, length }] }` from
  `JobStorage.GetMonitoringApi()`.
- **S3 — Recurring.** `GET /api/jobs/recurring` → `[{ id, cron, queue, jobType, method,
  nextExecution, lastExecution, lastJobId, lastJobState, error, timeZoneId, removed }]` from
  `connection.GetRecurringJobs()`. `POST /api/jobs/recurring/{id}/trigger` → 202 `{ id }`, or 404
  `JOB_NOT_FOUND` when the id is unknown.
- **S4 — Failed and details.** `GET /api/jobs/failed?from=0&count=20` (from >= 0, count 1..200) →
  `{ total, from, count, items: [{ jobId, jobType, method, failedAt, reason, exceptionType }] }`;
  invalid paging → 400 validation problem. `GET /api/jobs/{jobId}` → `{ id, jobType, method,
  createdAt, expireAt, currentState, history: [{ state, reason, createdAt }] }` or 404
  `JOB_NOT_FOUND`. Never return `Job.Args`/`Arguments`, `InvocationData`, `ExceptionMessage`,
  `ExceptionDetails` or `StateData`.
- **S5 — Mutations.** `POST /api/jobs/{jobId}/retry` → 202 `{ id, state: "Enqueued" }` using
  `EnqueuedState` on the job's queue (or `default`); unknown job → 404 `JOB_NOT_FOUND`.
  `DELETE /api/jobs/{jobId}` → 204 on success, 404 `JOB_NOT_FOUND` when unknown.
- **S6 — Docs.** `ENDPOINT_INVENTORY.md` lists the routes and auth; `DEPLOYMENT.md` documents
  `Jobs:Api:Enabled`; `ROADMAP.md` item 4 records this slice as delivered (shared module-facing
  abstraction and Weather placeholder jobs remain).

## Tasks

| ID | Specs | Route | Status | Commit |
| --- | --- | --- | --- | --- |
| T1 | S1, S2, S3, S4, S5 | inline | done | `683072c` |
| T2 | S1, S6 | inline | done | `683072c` |

## Log

- L1 (user request, verbatim): "1. Adelante una unica API para gestionar los Jobs de Hangfire."
- L2 — Implemented `Arquitectura.Host/Web/Jobs` (DTOs, `IHangfireJobsStore`/`HangfireJobsStore`, `IHangfireJobsService`/`HangfireJobsService`/`DisabledHangfireJobsService`, `JobsApiAuthorizationFilter`, `JobsEndpoints`), registered Hangfire-backed service only when Hangfire storage is configured, mapped the group only when `Jobs:Api:Enabled=true`. Live probe against SQL Server 2022 + HTTPS Host verified stats, recurring list (4 Weather jobs), failed page, trigger existing (202), missing recurring/job/retry/delete (404 `JOB_NOT_FOUND`); non-numeric ids return 404 without hitting Hangfire storage. Tests: 17 new (427/427 total), Release build 0 warnings/0 errors. Also pinned transitive `YamlDotNet` 18.1.2 (`b71542f`) to clear NU1903 in CI. Risk: item 2 (admin guard, loopback/API-key fail-closed) and item 3 (new public HTTP contract documented in `ENDPOINT_INVENTORY.md`).
- Engram mirror pending: Engram server reported degraded readiness during this session.
