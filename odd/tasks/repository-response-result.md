# Repository response Result boundary (#248)

## Objective and measured scope

The 27 December exception audit identified exactly twelve explicit `InvalidOperationException` constructions in five repositories (verified on master `54d75d0b`, no changes to these files on `fd26d3e`). They were already classified as `CommonErrors.DatabaseError()` by `TryResultAsync`. Following the 01:10 user decision, replace these manufactured exceptions, not the genuine exceptional boundaries.

| Repository | Explicit throws removed | Contract checks |
| --- | ---: | --- |
| OrganizationNotificationRepository | 3 | Unknown status; absent SQL payload; null/invalid inbox response |
| OrganizationRbacRepository | 3 | Unknown status; absent SQL payload; null/invalid rows, including phantom grants |
| DocumentSeriesRepository | 2 | Unknown status; inconsistent year/prefix/version/issued values |
| OrganizationSettingsRepository | 2 | Unknown status; inconsistent branch/version/effective settings |
| WorkContextRepository | 2 | Missing/null payload; unknown status |

## Implementation contract

- Known non-success SQL statuses are interpreted first, without deserializing a payload. Preserve every status mapping.
- Explicit contract failures produce the existing `DATABASE_ERROR` (Unexpected, HTTP 500), with one structured error log for stable reason `UnknownStatus`, `MissingPayload`, or `InvalidPayload`. No raw response payload, secrets, inbox or invitation IDs; the existing settings organization context remains.
- `Result<string?>.Success(row.Payload).RequireValue(...)` handles SQL null; typed DTO deserializers use `Map<string, Dto?>`, `RequireValue` and existing semantic predicates via `Ensure`. Generic inbox/RBAC deserializers support both value and reference types (including false) via a non-null pattern and `Ensure`, without suppressing nullability.
- Keep existing genuine Dapper/SQL/JSON exception classifiers and redaction, cancellation propagation, query parameters, connection disposal, status/error precedence. No schemas, procedures, interface/API/dependency changes.
- Exact API signatures: `RequireValue<T>(Result<T?>, Func<Error>) where T : class`, `Map<T,TOut>(Result<T>, Func<T,TOut>)`, `Bind<T,TOut>(Result<T>, Func<T,Result<TOut>>)`, `Ensure<T>(Result<T>, Func<T,bool>, Func<Error>)`; these retain earlier errors and invoke rejection factories lazily. Use the existing ResulTus packages, not nullable widening or warning suppression.

## Validation

Dedicated fixture-backed regression test suite has 31 cases: explicit unknown status with malformed marker payload, authoritative known status preceding payload parsing, SQL null, JSON null, invalid rows and inconsistent settings/series, stable typed unexpected/500 result and one no-exception structured error log, sensitive parser exception redaction, cancellation before and inside the async delegate across all five repositories. Existing real Dapper contract tests and AuthLive remain unchanged; no claim that mock fixtures prove SQL authorization.

Exact-head full CI/GitGuardian required before merge. Local test execution is not claimed.
