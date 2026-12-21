# Roadmap

Work agreed for a later session. Each item records the decisions already taken and the evidence
behind it, so the next session starts from facts instead of a blank page. Item numbers are stable:
finished work keeps its old number instead of renumbering the backlog.

---

## Completed

### ResulTus `TryAsync` exception mapper (was item 1)

ResulTus 1.5.0 shipped first, as the order required: four `Func<Exception, Error>` overloads for
`TryAsync<T>`, `TryAsync`, `TryValueTaskAsync<T>` and `TryValueTaskAsync`. A cancelled operation
rethrows and never invokes the mapper; any other exception becomes `Failure(map(exception))` carrying
the original instance. Tag `v1.5.0`, 13 packages on nuget.org.

Arquitectura consumed it in PR #7 (merge `bd305e5`). The central packages are on 1.5.0, each repository
passes a mapper to `Result.TryAsync`, logs the exception with its stack trace and returns
`SqlErrorClassification.Classify(exception)`. Codes: `DATABASE_PROCEDURE_MISSING` (2812),
`DATABASE_COLUMN_MISSING` (207), `DATABASE_OBJECT_MISSING` (208), `DATABASE_CONSTRAINT_VIOLATION`
(2627/2601, 409) and `DATABASE_UNAVAILABLE` (53/4060/18456); an unrecognized number keeps the module
fallback. Technical debt #5 resolved, ADR-013 records the decision.

### Unhandled-exception detail and CI (PR #8)

`GlobalExceptionHandler` wrote `exception.Message` into the `detail` of every problem response. The 500
fallback now answers `An unexpected error occurred.` with `code: INTERNAL_ERROR` while the exception
keeps reaching the log; the exceptions mapped to a 4xx keep their message, which is deliberate API
feedback. `.github/workflows/build.yml` is the repository's first workflow: it builds
`Arquitectura.Cli.slnf -c Release` and runs the test project on `windows-latest` for every push and
pull request to `master`.

### DataTable improvements (was item 3)

Completed in branch `feat/datagrid` (tasks T1–T13; see `odd/tasks/datagrid.md` and
`docs/datagrid.md`). The backend `Modules.DataTable` now serves active definitions, definition-aware
provider queries (`IGridDataProvider` + explicit stored procedures such as
`sp_WeatherForecast_GridData`), versioned preferences with optimistic concurrency, personal views and
asynchronous CSV export through stored procedures and a Hangfire worker. The React `DataGrid`
(`Arquitectura.Client/src/components/data-grid/`) provides declarative, composable and headless modes,
TanStack Table v9/Virtual engine wrappers, a renderer registry, query hooks, cache-first
localStorage/IndexedDB persistence with reconciliation and debounced sync, views/export UI and the
migrated `WeatherList`. Legacy config/data routes, `DataResponseDto`, `sp_GetTableData` and the
presentational `DataTable`/`dataTableApi` were removed; `ENDPOINT_INVENTORY.md` is the frozen contract.

---

## 2. Notifications by email — errors and job events

**Intent.** Send a structured email when something fails, and when a background job (Hangfire)
finishes or fails. The event catalogue is open: error alerts today, job results next, more later.

**Decided.**

- Transport: **MailKit + MimeKit over SMTP**. `System.Net.Mail.SmtpClient` is not an option —
  Microsoft marks it as unsuitable for new development and it lacks modern auth/compliance support.
- If the deployment moves to Azure, Azure Communication Services is the managed alternative. The
  transport sits behind an interface (`IEmailSender`) either way, so the provider is a DI decision.

**Shape.**

- **Never send from the request or logging path.** Sending is a side effect that fails: enqueue a
  Hangfire job (`IBackgroundJobClient.Enqueue`) so retries, failure visibility and the dashboard come
  free. A request that fails must never fail *because* the notification failed.
- **Deduplicate.** Key an error alert by `(Error.Code, first stack frame)` with a time window and put
  the occurrence count in the body. Without it a loop turns into 10k emails.
- **Only actionable failures.** `ErrorType.Unexpected | Failure | Timeout`, or HTTP ≥ 500. An expected
  400 (`Validation`, `Unauthorized`, `NotFound`) is not an alert.
- **Never include PII.** No request/response bodies, no tokens. `ValidationErrors` contributes field
  names only, which is what the log already does.
- **Templates** as embedded HTML + text resources with a placeholder renderer. Add FluentEmail or
  RazorLight only if the template count justifies the dependency.
- **Configuration** through Options (`Notifications:Email:*`: host, port, credentials, from, recipients,
  enabled), secrets from the environment. A kill switch is mandatory.

**Content already available** (built during the observability work, no handler changes needed):
`Error.Code`, `Error.Type`, `CorrelationId`, `TraceId` (Jaeger link), `RequestName`, HTTP method/path,
user id, deployment version, and the validation field names.

**Status.** Deferred by the owner on 2026-12-01. Nothing is implemented yet; every decision above still
stands, and this is the next item after the SQL error classification work.

**Proposed first slice** (the shape to build first; the open questions still block it):

- Error alerts only. Job events wait for a later slice.
- One configurable recipient list and one sender, both through `Notifications:Email:*`.
- The alert is enqueued where a failed result is already observed, never from the request path.
- Deduplicated by `(Error.Code, first stack frame)` with a configurable window and the occurrence count
  in the body.
- Kill switch in `Notifications:Email:Enabled`, and the SMTP credentials in user secrets
  (`AGENTS.md` rule 10) rather than in `appsettings.json`.
- Templates as embedded HTML plus a plain-text alternative.

**Open questions.** Recipients per event type? Digest or per-occurrence? Who owns the SMTP relay?


