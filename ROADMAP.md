# Roadmap

Work agreed for a later session. Each item records the decisions already taken and the evidence
behind it, so the next session starts from facts instead of a blank page.

---

## 1. ResulTus `TryAsync` exception mapper — do this first

**Intent.** `Result.TryAsync`/`TryValueTaskAsync` need the `Func<Exception, Error>` overload that the
synchronous `Try` already has, and Arquitectura then consumes it. **Order: ResulTus ships first;
Arquitectura cannot use the overload before the package is published.**

**Why.** Without it a repository can only write `Result.TryAsync(...).MapError(error => …)`, and by then
the exception is gone: the code is just the exception type name and the message its text. Every SQL
failure therefore collapses to `DATABASE_ERROR` / `ErrorType.Failure` / HTTP 400, and the stack never
reaches a log.

**ResulTus work.**

- Four overloads for parity: `TryAsync<T>`, `TryAsync`, `TryValueTaskAsync<T>`, `TryValueTaskAsync`,
  each `(action, Func<Exception, Error> map, CancellationToken cancellationToken = default)`.
- Contract: `OperationCanceledException` with `cancellationToken.IsCancellationRequested` rethrows and
  the mapper is **not** invoked; any other exception becomes `Failure(map(exception))` carrying the
  original exception; `ArgumentNullException.ThrowIfNull(map)`.
- Tests: the mapper runs once on failure, never on success, never on cancellation; the original
  exception reaches it.
- XML docs, CHANGELOG and the **API snapshot** — the snapshot test fails if either is forgotten.
- Version `1.5.0` (new public API), tag and release so nuget.org carries it.

**Arquitectura work, after the package ships.**

- Bump the central ResulTus versions to `1.5.0`.
- Replace `.MapError(error => CommonErrors.Database(error.Message))` in the repository helpers with the
  mapper overload, keeping the exception identity in the code (`SqlException.Number`, `Procedure`).
- Keep a `try/catch` in the same helper that logs `LogError(exception, …)` (filtered against
  cancellation) and rethrows: the mapper classifies, the helper guarantees the stack reaches Seq.
- Sanitize the client-facing `detail` while in that code (technical debt #5).

**Done when.** A missing stored procedure and an invalid column name produce different error codes, the
log carries the full stack, and the HTTP `detail` no longer leaks SQL internals.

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

**Open questions.** Recipients per event type? Digest or per-occurrence? Who owns the SMTP relay?

---

## 3. DataTable improvements

**Intent.** Turn the DataTable module from a working grid into a real one. Candidates, with the
evidence that motivates each:

1. **Export is a stub.** `CreateExportRequestAsync` only returns a new `Guid`; `DownloadUrl` and
   `FileName` are never populated and no worker produces a file.
   *Where*: `Modules.DataTable.Infrastructure/Persistence/DataTableRepository.cs:143`.
2. **Sorting and filtering are dynamic inside `sp_GetTableData`.** The stored procedure receives
   `SortColumn`, `SortDirection` and `FiltersJson` and builds the query itself, so the column
   whitelist (and the injection boundary) lives in SQL, away from review.
   *Where*: `DataTableRepository.cs:107-115`.
3. **Filters are untyped.** `Filters` is `Dictionary<string, object>` serialized to JSON, so the
   procedure has to infer types. `ColumnConfigDto.FilterType` already exists but nothing validates
   against it.
   *Where*: `Contracts/DataTableDtos.cs`, `Features/DataTable/Validators/DataTableValidators.cs`.
4. **Page size limits disagree.** The data query caps `PageSize` at 100, but the save-config validator
   only requires `> 0`, so a persisted configuration can produce a 400 on the next data request.
   *Where*: `DataTableValidators.cs` (both validators).
5. **Data reads are not authorized per user.** The config is per user (`UserId`), the data query has no
   user in scope, so any authenticated caller can read any table key.
   *Where*: `Contracts/DataTableRequests.cs` (`GetDataTableDataQuery`).
6. **No caching.** The module ignores the distributed cache entirely: every config read hits SQL, while
   `ICachableQuery` + `ICacheInvalidatingRequest` already exist and the Weather module shows the
   pattern.
7. **Filter parsing lives in the endpoint.** `JsonSerializer.Deserialize<Dictionary<string, object>>`
   runs in the Minimal API lambda; a typed binding or a model binder would keep the endpoint thin.
   *Where*: `Modules.DataTable.Api/DataTableEndpoints.cs`.
8. **No `TotalPages`.** `DataResponseDto<T>` exposes `Total` and `PageSize` and leaves the division to
   the client.

**Open questions.** Which tables are exposed, and by whom? Is export a file download or a background
job with a link? Does the column whitelist belong to the database or to the module?
