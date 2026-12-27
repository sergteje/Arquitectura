# Endpoint Inventory

The HTTP contract is frozen. Method, route, auth requirement, request shape, success shape and success
status must not change without updating this document and the frontend.

| Method | Route | Auth | Request | Success |
|--------|-------|------|---------|---------|
| POST | `/api/auth/login` | anonymous | `LoginRequest` | 200 `AuthResponse` |
| POST | `/api/auth/register` | anonymous | `RegisterRequest` | 201 `AuthResponse` |
| POST | `/api/auth/refresh` | anonymous (opaque refresh credential) | `RefreshTokenRequest` | 200 `RefreshTokenResponse` |
| POST | `/api/auth/logout` | bearer | — | 204 |
| POST | `/api/auth/change-password` | bearer with active signed session | `ChangePasswordRequest` | 204; refresh sessions revoked |
| GET | `/api/auth/sessions` | bearer with active signed session | — | 200 active own sessions (opaque ID, UTC refresh expiry, current flag) |
| POST | `/api/auth/sessions/revoke` | bearer with active signed session | `RevokeSessionRequest` (opaque ID in redacted body) | 204; 404 unavailable/foreign/expired |
| POST | `/api/auth/sessions/revoke-others` | bearer with active signed session | — | 204; own current refresh retained |
| POST | `/api/auth/sessions/revoke-all` | bearer with active signed session | — | 204; all existing own refresh sessions revoked |
| POST | `/api/auth/request-password-reset` | anonymous | `RequestPasswordReset` | 202 generic acknowledgement |
| POST | `/api/auth/reset-password` | anonymous, single-use reset token | `ResetPasswordRequest` | 204; refresh sessions revoked |
| POST | `/api/auth/request-email-verification` | bearer; issuance requires live signed session | — | 202 generic acknowledgement |
| POST | `/api/auth/verify-email` | anonymous, single-use verification token | `VerifyEmailRequest` | 204; email verification state updated |
| GET | `/api/organizations/{organizationId:long}/lab-requests/custom-fields` | bearer + row read scope + Notes | — | 200 active schema, exact version |
| GET | `/api/organizations/{organizationId:long}/lab-requests/custom-fields/admin` | bearer + requests.customFields.manage | — | 200 all definitions, exact version |
| POST | `/api/organizations/{organizationId:long}/lab-requests/custom-fields` | bearer + requests.customFields.manage | typed definition + schema version | 201 field ID/schema version |
| PUT | `/api/organizations/{organizationId:long}/lab-requests/custom-fields/{fieldId:long}` | bearer + requests.customFields.manage | typed definition + schema version | 200 field ID/schema version; 409 stale or invariant |
| GET | `/api/organizations/{organizationId:long}/lab-requests` | bearer + requests.read or requests.read.own | `?page&pageSize` | 200 scoped page |
| GET | `/api/organizations/{organizationId:long}/lab-requests/{requestId:long}` | bearer + requests.read or requests.read.own | — | 200 detail; Notes, active custom values and optional pricing require independent requests.notes.read, otherwise null; 404 unavailable |
| POST | `/api/organizations/{organizationId:long}/lab-requests` | bearer + requests.read/write + requests.notes.read | `SaveLabRequestBody` without request version; customFields version/full values required if active schema exists; optional pricing with exact scaled strings | 201 detail; 409 stale schema |
| GET | `/api/organizations/{organizationId:long}/lab-requests/audit` | bearer + requests.audit.read and request broad/own read | optional requestId, actorUserId, action, page, pageSize <= 50 | 200 scoped audit page with safe before/after state/line counts; 403/404 |
| GET | `/api/organizations/{organizationId:long}/lab-requests/{requestId:long}/history` | bearer + current broad/own read | bounded page, pageSize <= 50 | 200 safe persisted history; 403/404 scoped denial |
| POST | `/api/organizations/{organizationId:long}/lab-requests/{requestId:long}/transitions/{action}` | bearer + broad read/action permission | `Idempotency-Key` + version, action approve/reject/execute | 200 exact transition receipt/replay; 403 separation/permission; 409 mismatch/stale |
| POST | `/api/organizations/{organizationId:long}/lab-requests/{requestId:long}/submit` | bearer + requests.read/write | `Idempotency-Key` + version | 200 exact submitted receipt/replay; 409 mismatch/stale |
| PUT | `/api/organizations/{organizationId:long}/lab-requests/{requestId:long}` | bearer + requests.read/write + requests.notes.read | `SaveLabRequestBody` with request and (if active) schema version/full values; pricing required when already priced; currency immutable | 200 detail; 409 stale request/schema or non-draft |
| POST | `/api/organizations/{organizationId:long}/lab-requests/imports/{documentId:guid}/preview` | bearer + requests.read/write/notes.read + documents.read | — | 200 immutable scoped preview, row errors; 400 malformed file; 403/404 |
| POST | `/api/organizations/{organizationId:long}/lab-requests/imports/{previewId:guid}/commit` | bearer + requests.read/write/notes.read + documents.read | — | 200 exact scoped receipt/replay; 409 invalid preview or required extension fields |
| GET | `/api/organizations` | bearer | — | 200 active memberships (decimal-string organization IDs); 401 anonymous |
| GET | `/api/organizations/{organizationId:long}/context` | bearer | explicit positive organization ID | 200 context; 400 nonpositive; 404 unavailable; 401 anonymous |
| GET | `/api/organizations/{organizationId:long}/jobs` | bearer, jobs.read and underlying current scoped grants, own | page, pageSize (max 100) | 200 `OrganizationJobPage` |
| DELETE | `/api/organizations/{organizationId:long}/jobs/pdf-report/{id:guid}` | bearer, jobs.read/manage + requests.read + documents.read/write, owner | — | 204 scoped cancellation |
| GET | `/api/organizations/{organizationId:long}/work-context` | bearer, active membership | — | 200 authorized work context |
| POST | `/api/organizations/{organizationId:long}/work-context` | bearer, manage roles or request write+read and explicit branch grant | typed action/scope/dates | 200 work context, typed 400/403/404/409 |
| GET | `/api/organizations/{organizationId:long}/settings` | bearer + active membership + branch grant if selected | optional `?branchId` canonical positive BIGINT | 200 typed settings effective; override/version only for roles.manage |
| PUT | `/api/organizations/{organizationId:long}/settings` | bearer + roles.manage + current branch grant if selected | optional branchId, `SetOrganizationSettingsRequest` with rowversion | 200 settings; 409 stale |
| GET | `/api/organizations/{organizationId:long}/document-series/{fiscalYearId}` | bearer + roles.manage | canonical positive fiscal year | 200 series prefix/lastIssued/version |
| PUT | `/api/organizations/{organizationId:long}/document-series/{fiscalYearId}` | bearer + roles.manage | prefix and version (CAS) | 200 series, 409 after first issue or stale |
| GET | `/api/organizations/{organizationId:long}/permissions` | bearer, active membership | — | 200 effective permissions |
| GET | `/api/organizations/{organizationId:long}/roles` | bearer, explicit manage roles or members | — | 200 scoped roles |
| GET | `/api/organizations/{organizationId:long}/members` | bearer, explicit manage members | — | 200 scoped members |
| POST | `/api/organizations/{organizationId:long}/roles` | bearer, explicit manage roles | `SetOrganizationRoleRequest` | 201 role ID |
| PUT | `/api/organizations/{organizationId:long}/roles/{roleId}` | bearer, explicit manage roles | `SetOrganizationRoleRequest` | 200 role ID |
| PUT | `/api/organizations/{organizationId:long}/members/{userId:int}` | bearer, explicit manage members | `SetOrganizationMemberRequest` | 204 |
| GET | `/api/organizations/{organizationId:long}/invitations` | bearer, explicit manage members | — | 200 latest 100 scoped invitations; no token/hash |
| POST | `/api/organizations/{organizationId:long}/invitations` | bearer, explicit manage members | `IssueOrganizationInvitationRequest` | 201 invitation ID, org ID, one-time token, expiry |
| POST | `/api/organizations/{organizationId:long}/invitations/accept` | bearer, invitation target only | `AcceptOrganizationInvitationRequest` | 200 organization context; invalid/unavailable/replay 404 |
| DELETE | `/api/organizations/{organizationId:long}/invitations/{invitationId}` | bearer, explicit manage members | — | 204 revoked; unavailable 404 |
| GET | `/api/organizations/{organizationId:long}/notifications` | bearer, own notification + request read grant | optional `beforeId`, `limit` | 200 own inbox page, decimal ids/count |
| PUT | `/api/organizations/{organizationId:long}/notifications/{notificationId}/read` | bearer, current own visible notification | — | 204 idempotent |
| POST/GET/DELETE | `/api/organizations/notifications-hub` (SignalR negotiation and LongPolling) | bearer header, fresh signed scope on Subscribe | protocol only, no query bearer | generic InboxChanged wake without payload |
| GET | `/api/weatherforecast` | bearer | `?page&pageSize` (best-effort cached display) | 200 `PaginatedResponse<WeatherForecastDto>` |
| GET | `/api/weatherforecast/{id:int}` | bearer | `?fresh=true` or omitted: SQL; `?fresh=false`: tolerant cache opt-in | 200 `WeatherForecastDto` (opaque uppercase `version`, 16 hex) |
| POST | `/api/weatherforecast` | bearer | `CreateWeatherForecastRequest` | 201 `WeatherForecastDto` |
| PUT | `/api/weatherforecast/{id:int}` | bearer | `UpdateWeatherForecastRequest` (`expectedVersion`: 16 hex) | 200 `WeatherForecastDto`; 400 invalid/missing version; 404 absent; 409 stale |
| DELETE | `/api/weatherforecast/{id:int}` | bearer | `?expectedVersion=<16 hex>` | 204; 400 invalid/missing version; 404 absent; 409 stale |
| GET | `/api/datatable` | bearer | — | 200 `List<DataTableDefinitionSummaryDto>` |
| GET | `/api/datatable/{tableKey}/definition` | bearer | — | 200 `DataTableDefinitionDto` |
| GET | `/api/datatable/{tableKey}/preferences` | bearer | — | 200 `DataTablePreferencesResponseDto` |
| PUT | `/api/datatable/{tableKey}/preferences` | bearer | `SaveDataTablePreferencesRequestDto` | 200 `DataTablePreferencesResponseDto` |
| DELETE | `/api/datatable/{tableKey}/preferences` | bearer | — | 204 |
| GET | `/api/datatable/{tableKey}/views` | bearer | — | 200 `List<DataTableViewDto>` |
| GET | `/api/datatable/{tableKey}/views/{id:int}` | bearer | — | 200 `DataTableViewDto` |
| POST | `/api/datatable/{tableKey}/views` | bearer | `SaveDataTableViewRequestDto` | 201 `DataTableViewDto` |
| PUT | `/api/datatable/{tableKey}/views/{id:int}` | bearer | `SaveDataTableViewRequestDto` | 200 `DataTableViewDto` |
| DELETE | `/api/datatable/{tableKey}/views/{id:int}` | bearer | — | 204 |
| PUT | `/api/datatable/{tableKey}/views/{id:int}/default` | bearer | — | 200 `DataTableViewDto` |
| POST | `/api/datatable/{tableKey}/data` | bearer | `DataTableQueryRequestDto` | 200 `PaginatedResponse<Dictionary<string,object>>` |
| POST | `/api/datatable/{tableKey}/export` | bearer | `DataTableExportRequestDto` | 202 `DataTableExportResponseDto` (409 `EXPORT_QUOTA_EXCEEDED` when quota reached) |
| GET | `/api/datatable/exports/{requestId:guid}` | bearer | — | 200 `DataTableExportStatusDto` |
| GET | `/api/datatable/exports/{requestId:guid}/download` | bearer | — | 200 `text/csv` or `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` file |
| GET | `/api/organizations/{organizationId:long}/datatable` | bearer + organization grant | — | 200 `List<DataTableDefinitionSummaryDto>` |
| GET | `/api/organizations/{organizationId:long}/datatable/{tableKey}/definition` | bearer + organization grant | — | 200 `DataTableDefinitionDto` |
| GET | `/api/organizations/{organizationId:long}/datatable/{tableKey}/preferences` | bearer + organization grant | — | 200 `DataTablePreferencesResponseDto` |
| PUT | `/api/organizations/{organizationId:long}/datatable/{tableKey}/preferences` | bearer + organization grant | `SaveDataTablePreferencesRequestDto` | 200 `DataTablePreferencesResponseDto` |
| DELETE | `/api/organizations/{organizationId:long}/datatable/{tableKey}/preferences` | bearer + organization grant | — | 204 |
| GET | `/api/organizations/{organizationId:long}/datatable/{tableKey}/views` | bearer + organization grant | — | 200 `List<DataTableViewDto>` |
| GET | `/api/organizations/{organizationId:long}/datatable/{tableKey}/views/{id:int}` | bearer + organization grant | — | 200 `DataTableViewDto` |
| POST | `/api/organizations/{organizationId:long}/datatable/{tableKey}/views` | bearer + organization grant | `SaveDataTableViewRequestDto` | 201 `DataTableViewDto` |
| PUT | `/api/organizations/{organizationId:long}/datatable/{tableKey}/views/{id:int}` | bearer + organization grant | `SaveDataTableViewRequestDto` | 200 `DataTableViewDto` |
| DELETE | `/api/organizations/{organizationId:long}/datatable/{tableKey}/views/{id:int}` | bearer + organization grant | — | 204 |
| PUT | `/api/organizations/{organizationId:long}/datatable/{tableKey}/views/{id:int}/default` | bearer + organization grant | — | 200 `DataTableViewDto` |
| POST | `/api/organizations/{organizationId:long}/datatable/{tableKey}/data` | bearer + organization grant | `DataTableQueryRequestDto` | 200 `PaginatedResponse<Dictionary<string,object>>` |
| POST | `/api/organizations/{organizationId:long}/datatable/{tableKey}/export` | bearer + organization grant | `DataTableExportRequestDto` | 202 `DataTableExportResponseDto` (409 `EXPORT_QUOTA_EXCEEDED` when quota reached) |
| GET | `/api/organizations/{organizationId:long}/datatable/exports/{requestId:guid}` | bearer + organization grant | — | 200 `DataTableExportStatusDto` |
| GET | `/api/organizations/{organizationId:long}/datatable/exports/{requestId:guid}/download` | bearer + organization grant | — | 200 `text/csv` or `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` file |
| POST | `/api/documents/{organizationId:long}?fileName=...` | bearer, scoped documents.write | raw PDF/CSV/XLSX stream (10 MiB) | 201 `DocumentDto` |
| POST | `/api/documents/{organizationId:long}/reports/{requestId:long}` | bearer, scoped requests.read + documents.write, owner | `CreatePdfReportBody` | 202 `PdfReportJobDto` |
| GET | `/api/documents/{organizationId:long}/reports/{id:guid}` | bearer, scoped requests.read + documents.read, owner | — | 200 `PdfReportJobDto` |
| DELETE | `/api/documents/{organizationId:long}/reports/{id:guid}` | bearer, scoped requests.read + documents.write, owner | — | 204 cancellation |
| GET | `/api/documents/{organizationId:long}/{id:guid}` | bearer, scoped documents.read, owner | — | 200 `DocumentDto` |
| GET | `/api/documents/{organizationId:long}/{id:guid}/content` | bearer, scoped documents.read, owner | — | 200 verified attachment stream |
| DELETE | `/api/documents/{organizationId:long}/{id:guid}` | bearer, scoped documents.delete, owner | — | 204 logical deletion |
| GET | `/api/jobs/stats` | dedicated jobs API key (Production) / loopback (non-Production); `Jobs:Api:Enabled` | — | 200 `{ servers, recurring, enqueued, queues, scheduled, processing, succeeded, failed, deleted, queueDetails }` |
| GET | `/api/jobs/recurring` | dedicated jobs API key (Production) / loopback (non-Production); `Jobs:Api:Enabled` | — | 200 `[{ id, cron, queue, jobType, method, nextExecution, lastExecution, lastJobId, lastJobState, error, timeZoneId, removed }]` |
| POST | `/api/jobs/recurring/{id}/trigger` | dedicated jobs API key (Production) / loopback (non-Production); `Jobs:Api:Enabled` | — | 202 `{ id, state }` |
| GET | `/api/jobs/failed` | dedicated jobs API key (Production) / loopback (non-Production); `Jobs:Api:Enabled` | `?from&count` | 200 `{ total, from, count, items }` |
| GET | `/api/jobs/{jobId}` | dedicated jobs API key (Production) / loopback (non-Production); `Jobs:Api:Enabled` | — | 200 `{ id, jobType, method, createdAt, expireAt, currentState, history }` |
| POST | `/api/jobs/{jobId}/retry` | dedicated jobs API key (Production) / loopback (non-Production); `Jobs:Api:Enabled` | — | 202 `{ id, state }`; 404 missing, 409 state conflict |
| DELETE | `/api/jobs/{jobId}` | dedicated jobs API key (Production) / loopback (non-Production); `Jobs:Api:Enabled` | — | 204; 404 missing, 409 state conflict |
| GET | `/health` | anonymous, optional API key (`Health:RequireApiKey`) | - | 200 (all environments) |
| GET | `/alive` | anonymous | — | 200 (all environments) |
| GET | `/openapi/v1.json` | anonymous | — | 200 OpenAPI document |
| GET | `/scalar` | anonymous | — | 200 Scalar API reference UI |

Notes:

- ASP.NET routing is case-insensitive; the canonical OpenAPI/Scalar case is `api/Auth`,
  `api/WeatherForecast`, `api/DataTable`. The lowercase forms above are what the frontend uses.
- `GET /health` includes the `self` check plus SQL Server, Hangfire and Redis checks. `GET /alive` only runs the
  `live`-tagged self check. Both are mapped in every environment and expose only the aggregate status;
  with `Health:RequireApiKey=true` the API key middleware requires `X-API-Key` for `/health` in
  Production.
- Errors use RFC 9457 ProblemDetails: `{ type, title, status, detail, code }`. Field validation failures
  add `errors: { "Field": ["message"] }` and use 400. `ResultStatus.Map` keeps the legacy status codes
  (including `Failure` → 400) and delegates the rest to `ResultHttpStatus.GetStatusCode`.
- A database failure is classified by its SQL Server error number and answers with a fixed message:
  `DATABASE_PROCEDURE_MISSING`, `DATABASE_COLUMN_MISSING`, `DATABASE_OBJECT_MISSING`,
  `DATABASE_QUERY_INVALID`, `DATABASE_PERMISSION_DENIED`, `DATABASE_DEADLOCK` and
  `DATABASE_UNAVAILABLE` are 500, `DATABASE_CONSTRAINT_VIOLATION` is 409, `DATABASE_DATA_INVALID` is
  400 and `DATABASE_TIMEOUT` is 504. An unrecognized failure keeps `DATABASE_ERROR` with its historical
  400. Server text never reaches `detail`; the exception is logged with its stack trace.
- An unhandled exception answers 500 with the fixed detail `An unexpected error occurred.` and the code
  `INTERNAL_ERROR`. The exception is logged; exceptions the handler maps to a 4xx (400/401/404/409) keep
  their message in `detail`.
- Documents API is lab-only: enabled by default in Development, disabled otherwise unless server config `Documents:Enabled=true`; see [private document lifecycle](odd/tasks/lab-10-private-documents.md).
- The jobs API is mapped only when `Jobs:Api:Enabled=true` (default `false`, otherwise 404). In
  Production the API key middleware requires the distinct `Jobs:Api:Key` through `X-API-Key`; outside Production only loopback
  requests are accepted (403 `JOBS_API_FORBIDDEN`). When Hangfire storage is not configured every
  route answers 503 `JOBS_UNAVAILABLE`; unknown recurring/job ids answer 404 `JOB_NOT_FOUND`.
  `GET /api/jobs/failed` accepts `from >= 0` and `count` between 1 and 200 (defaults 0 and 20).
  DTOs never include job arguments, invocation data, exception messages/details or state data.
  Recurring summaries retain a nullable `error` field that signals a load/scheduling error using fixed safe text; underlying exception/stack text is not returned.
- Rate limiting uses separate fixed-window budgets for auth, read, write, export and jobs (no queue), partitioned by signed user ID or trusted client IP. Configure `RateLimiting:<policy>:PermitLimit` and `RateLimiting:WindowSeconds`; see [rate limiting](docs/rate-limiting.md).
- A 429 response uses the historical ProblemDetails-like body with `retryAfter`.
- Global DataTable endpoints accept only explicitly approved and registered table keys (currently `WeatherForecasts`); any other key
  answers 404 `TABLE_NOT_FOUND` before reaching the database, and the seed no longer defines `Users`.
- Organization DataTable routes expose only the neutral `LabRequests` dataset. The signed actor and explicit route organization are authorized in SQL. `requests.read` includes all organization rows; `requests.read.own` includes only the creator's rows; `requests.notes.read` independently enables Notes across the projection and all query shapes. The `Id` is a canonical Int64 decimal string, never a JS number. Preferences/views are partitioned by organization, actor, and exact access class; only broad-read views may be shared with callers having the same class. Exports carry the immutable demanded access class and require current grants at create, execution, each page, completion, status, and download. Global Weather stays isolated.
- The legacy `/api/datatable/{tableKey}` config endpoints, legacy `GET /api/datatable/{tableKey}/data`
  projection and `sp_GetTableData` procedure were removed in T12; the React client consumes the definition,
  grid data, preferences, views and export endpoints through the DataGrid core.
- Grid definition endpoints (`/api/datatable` and `/api/datatable/{tableKey}/definition`) list only active
  definitions that pass the exposure allow-list; unknown, inactive or unexposed keys answer 404
  `TABLE_NOT_FOUND`. Column payloads expose `allowedOperators` resolved from the data type when no explicit
  list is configured, and `metadata` as a JSON value (never code and never `filterOptionsSource`).
- `POST /api/datatable/{tableKey}/data` validates pagination against the definition `maxPageSize`, sortable
  and filterable columns, allowed operators per data type and value shapes; failures answer 400 with the
  request error code (`INVALID_SORT_COLUMN`, `INVALID_FILTER_COLUMN`, `INVALID_FILTER_OPERATOR`,
  `INVALID_FILTER_VALUE`, `INVALID_GROUP_COLUMN`, `INVALID_TABLE_REQUEST`, `PAGE_SIZE_OUT_OF_RANGE`).
  Optional `filterGroup` takes `{ operator: "and" | "or", filters?: Filter[], groups?: FilterGroup[] }`.
  Each group needs at least one rule or subgroup. The root is level one; the limits are four levels,
  twenty groups, and twenty filter rules across the flat list and the tree. The server combines
  the legacy flat filters, tree result, and global search with AND. Query-shaped export accepts
  the same `filterGroup`, and the saved-view `configuration` can store it; existing bodies and stored
  flat filters remain supported.
  Optional `groupBy` is an ordered array of up to three column keys (a legacy single string is accepted
  as a one-element list). One column returns one summary row per group; several columns return a
  hierarchical set of group rows per level with `__level` (0-based), `__count`, the grouped column
  values up to that level, and provider-defined aggregates (`WeatherForecasts` returns average
  `TemperatureC` unless it is a grouped column and groups date columns by calendar day). Pagination
  and `totalCount` refer to top-level groups; each top-level group on the page includes its descendant
  group rows in depth-first order, with the parent before descendants even for null group keys.
  Sorting in grouped mode is limited to grouped columns. An optional `groupPath` on a flat data
  request (`groupBy` absent/null) accepts one to three unique shared definition columns as
  `{ id, value }` entries for exact drill-down into a grouped row. It is ANDed with search and existing
  filters, does not consume their twenty-rule budget, distinguishes JSON null from an empty string,
  and matches date/datetime values by calendar day. It is not a view or export configuration field.
  Filter scalar strings are limited to 500 UTF-16 code units, IN/NOT IN lists to 100 members, and
  the combined raw JSON of filter values (flat and nested) to 32,768 characters. Text search and
  contains/notcontains/startswith/endswith match literal text, including SQL LIKE metacharacters.
- Preferences endpoints are user-scoped from the JWT (`UserId` never comes from the body) and validate the
  document against the current definition (`INVALID_PREFERENCES`, 400). `GET` returns
  `{ schemaVersion, revision: 0, updatedAt: null, preferences: null }` when nothing is stored; `PUT` carries
  `schemaVersion: 1`, `expectedRevision` and `preferences`, returns the saved revision and answers **409**
  `PREFERENCES_CONFLICT` when the expected revision does not match, with the current revision in `detail`
  (and readable through `GET`). `DELETE` is idempotent and audited. Unknown or unexposed tables answer 404
  `TABLE_NOT_FOUND`.
- Views are scoped per table and visible by ownership or sharing: `GET` lists the caller's own views
  plus views shared by other users, and `GET /{id}` reads an owned or shared view. The DTO includes
  `isOwner` (non-owners have read-only access) and viewer-scoped `isDefault` (false for views owned by
  others). Update, delete and set-default require ownership and answer 404 `VIEW_NOT_FOUND` for
  non-owners and views of another table. Names are unique per user and table (409 `VIEW_NAME_CONFLICT`).
  `configuration` is validated against the current definition with the preferences/filter/sorting rules
  (400 `INVALID_VIEW_CONFIGURATION`); omitted aspects inherit the user's preferences. Optional `groupBy`
  is stored in the view configuration as an ordered array (a legacy string is accepted) and must
  reference definition columns; sorting in a grouped view must reference a grouped column. `POST` creates with
  `isDefault: false` and `PUT /{id}/default` enforces a single default per user/table transactionally.
  `isShared: true` shares the view with all authenticated users of the table; only the owner can toggle
  it on `PUT`.
- Export accepts the legacy request shape (object `filters`, `sortColumn`, `sortDirection`) or the S11 query
  shape (`filters` array, `search`, `sorting`, `page`, `pageSize`) plus `allFiltered` and optional
  `format` (`csv` by default, or `xlsx`; anything else returns 400). It requires the
  definition `allowExport` capability (400 `EXPORT_NOT_SUPPORTED`), validates columns, operators and page
  size with the same rules as grid data, persists the request only through stored procedures and queues a
  Hangfire export job that streams the selected page or the whole filtered set. The legacy shape maps the
  object filters with the same operator rules as the legacy data shape (`contains` for string columns,
  `equals` otherwise) and exports the whole filtered set using the table's default page size. The status endpoint is
  user-scoped from the JWT and reads `{ requestId, status, fileName, downloadUrl, error }`; completed
  non-expired exports expose `downloadUrl` pointing to the owner-only download endpoint, which streams the
  requested CSV/XLSX file from the configured export directory. Incomplete requests answer 409 `EXPORT_NOT_READY`; missing,
  foreign, expired or unavailable files answer 404 `EXPORT_NOT_FOUND`. Selected-row exports use the
  same all-filtered S11 shape with an additional typed `in` filter on an explicitly enabled
  unique identity column (WeatherForecasts Id); regular flat/nested validation and budgets also
  apply to this filter. No separate privileged selection endpoint exists.

Frontend coupling: `Arquitectura.Client/src/lib/constants.ts` sets `API_BASE`; `src/lib/problem.ts`
reads `detail`, then the field `errors`, then `title`. Both are satisfied by this contract.

### Laboratory traceability
- GET `/api/organizations/{organizationId}/lab-requests/{requestId}/trace` returns the authorized relation projection and the caller's ready, unexpired source documents with immutable source versions; latest 50 actual audit snapshots contain version, state, line count and UTC only.
- POST `.../{requestId}/links/{otherId}` with kind (related/predecessor/replacement) and exact 16-hex versions of both requests; 409 for stale versions or bounded link count. All links canonicalize lower ID to higher ID, so directed predecessor/replacement graphs are acyclic. Duplicate exact links are no-ops.
- POST `.../{requestId}/attachments/{documentId}` with exact request version; available only with Documents enabled. It associates an existing private upload owned by the caller in the current storage scope. Reads and downloads never grant access to another owner; existing generated reports appear alongside uploads. Deleting/expiring the file removes it from the list without changing links. No Notes, file storage paths, or tokens in trace responses.

- Optional laboratory line pricing uses signed Int64 canonical strings (quantity thousandths, price/amount minor units, explicit currency). The application computes rounded line/total amounts and SQL verifies the exact product; pricing does not widen existing Notes authorization. See [line editor](docs/lab-request-line-editor.md).
