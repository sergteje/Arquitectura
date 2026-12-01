# SQL error classification and no leaked server text

Branch `feat/resul-tus-1.5-sql-errors`, base `master` @ `90e3ae0`. Runner: `dotnet test`. Delivery: single
PR (ask-on-risk).

## Specs

- **S1** — `Directory.Packages.props` pins every ResulTus package at `1.5.0`, the first release that ships
  the `Func<Exception, Error>` overloads of `Result.TryAsync` / `Result.TryValueTaskAsync`. This is the
  reason the ResulTus release went first: Arquitectura cannot compile against an unpublished overload.
- **S2** — The three repository helpers (`UserRepository`, `WeatherForecastRepository`,
  `DataTableRepository`) pass a mapper to `Result.TryAsync` instead of writing
  `.MapError(error => ... error.Message ...)`. No `.MapError` over a captured exception remains.
- **S3** — `SqlErrorClassification.Classify(exception[, fallback])` selects the error by
  `SqlException.Number`:
  `2812` → `DATABASE_PROCEDURE_MISSING`, `207` → `DATABASE_COLUMN_MISSING`,
  `208` → `DATABASE_OBJECT_MISSING`, `2627`/`2601` → `DATABASE_CONSTRAINT_VIOLATION`,
  `53`/`4060`/`18456` → `DATABASE_UNAVAILABLE`; anything else returns the caller's fallback.
- **S4** — The mapper logs the captured exception with its stack trace
  (`logger.LogError(exception, "...")`) before classifying, so the SQL text reaches Seq and never the
  response.
- **S5** — `CommonErrors.Database(string detail)` is removed. Every database error message is a fixed
  sentence; the error carries a code, never `exception.Message`.
- **S6** — HTTP projection keeps the frozen contract: an unrecognized failure stays `DATABASE_ERROR` with
  its historical 400, a constraint violation is 409, and faults the client cannot fix (missing procedure,
  column, object, unreachable server) are 500 instead of blaming the request.
- **S7** — A module keeps its own code when the number is unrecognized: DataTable passes
  `DataTableErrors.ConfigError` and friends as the fallback to `Classify(exception, fallback)`.
- **S8** — Documentation stays at parity: `TECHNICAL_DEBT.md` item 5 moves to Resolved, `ADR-013` records
  the decision, `ENDPOINT_INVENTORY.md` lists the database codes and statuses, `AGENTS.md` describes the
  classification in its Persistence section.
- **S9** — Cancellation is control flow, not a failure: `OperationCanceledException` is rethrown by the
  captured overloads and never reaches the mapper.

## Tasks

| ID | Specs | Route | Status | Evidence |
|----|-------|-------|--------|----------|
| T1 | S1 | inline | done | `Directory.Packages.props` at 1.5.0; `dotnet build Arquitectura.Cli.slnf` 0 errors |
| T2 | S3, S5, S6, S7, S9 | inline | done | RED: `CS0103 SqlErrorClassification` / `CS0117 CommonErrors.DatabaseError` in `SqlErrorClassificationTests`; GREEN 12/12 |
| T3 | S2, S4 | inline | done | three repositories compose `Result.TryAsync(..., ClassifyFailure, token)` and log with `LogError(exception, ...)` |
| T4 | S8 | inline | done | `TECHNICAL_DEBT.md`, `ADR/README.md` (ADR-013), `ENDPOINT_INVENTORY.md`, `AGENTS.md` |
| T5 | S2, S4, S7, S9 | inline | done | `RepositoryFailureClassificationTests` (5 cases): log recipe, fixed message, module code, cancellation rethrown with no log |

## Log

- **L1** — User: "Dale" accepting the proposal "subir a 1.5.0, reemplazar el `.MapError(...)` de los
  helpers de repositorio por el mapper, clasificar por `SqlException.Number`/`Procedure`, `try/catch` con
  `LogError(exception)` que re-lanza para que el stack llegue a Seq, y sanitizar el `detail` (deuda #5)".
  Precede: "Haz el merge y todas las mandangas" for the ResulTus PR/tag/release, and "Dale" for the
  Arquitectura half.
- **L2** — Decision: the mapper receives the exception and logs it, so the repositories no longer need a
  `try/catch`; `Result.TryAsync` stays the only capture mechanism (ADR-011 unchanged).
- **L3** — Decision: the three schema faults and the unreachable server use `ErrorType.Unexpected` (→500)
  instead of `Failure`. `ResultStatus.Map` maps every `Failure` to 400 to preserve the legacy
  `DATABASE_ERROR`, and answering 400 to a missing stored procedure would tell the caller its request was
  invalid.
- **L4** — Decision: an unrecognized number keeps `DATABASE_ERROR` and its 400. It is the only code that
  existed before, so no frozen client contract changes.
- **L5** — Evidence: `dotnet test Arquitectura.Tests -c Release --filter "FullyQualifiedName~SqlErrorClassification"`
  → 12/12 (6 facts/theories, 6 theory rows).
- **L6** — Observation, not changed: `ResilienceBehavior.IsTransient` retries `Failure`, `Timeout` and
  `Unexpected`, so a permanent schema fault is retried twice as before. A constraint violation is
  `Conflict` and is no longer retried. Refining retry by code is pre-existing behavior and stays out of
  this change.
- **L7** — Independent verification (fresh read-only agent, baseline `90e3ae0`): every S# PASS, no
  blockers. It reran the baseline in a scratch copy and reproduced the same RED (`CS0103`
  `SqlErrorClassification`, `CS0117` `CommonErrors.DatabaseError`), plus 25 probes: classification for
  every number and out-of-domain value, the log entry carrying the original exception instance,
  `ResultStatus.Map` for each code, module-code fallback, and cancellation rethrown with zero mapper
  calls and zero log entries. Its probe code was committed as `RepositoryFailureClassificationTests`.
- **L8** — Advisories taken: ADR-011 drifted (it named the removed `CommonErrors.Database` API); it now
  points at ADR-013. Advisory left open: `GlobalExceptionHandler` still writes `exception.Message` into
  `detail` for unhandled exceptions outside a repository. That file is unchanged since the baseline and
  no repository path reaches it, so it is a separate item, not part of this one.
- **L9** — Corrected: the baseline suite had 83 tests, not 89. This change adds 12 classification cases
  and 5 repository cases, so the suite is 100.
