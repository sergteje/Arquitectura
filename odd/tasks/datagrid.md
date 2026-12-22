# DataGrid for Arquitectura — adapted implementation specification

Objective. Evolve the existing `Modules.DataTable` module and the React client into the reusable, backend-defined,
composable DataGrid described by the external draft, adapted to the real repository: .NET 11 modular monolith,
Minimal APIs, first-party mediator, ResulTus 1.5.0, Dapper + SQL Server stored procedures.
Branch `feat/datagrid`, base `master` @ `6154915`. Delivery: work-unit commits, default ask-on-risk. Runners:
`dotnet build Arquitectura.Cli.slnf`, `dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj`;
`cd Arquitectura.Client; npm run build; npm run lint; npm run test:run; npm run test:e2e`.

## Specs

### Adaptation deltas from the source draft

| Source draft premise | This repository (adapted requirement) |
|----------------------|---------------------------------------|
| .NET 10, Controllers, MediatR, `Arquitectura.Domain/Application/Persistence/Infrastructure/Api` | .NET 11 (`net11.0`), Minimal API endpoint maps, first-party mediator (ADR-004), no MediatR or controllers. Code lives in `Modules/DataTable/Modules.DataTable{,.Api,.Infrastructure}` inside the existing modular monolith. |
| "Result existente" | ResulTus 1.5.0: handlers return `Result<T, RequestError>`, repositories/providers return `Result<T>`, errors come from `[ResultErrors]` factories in `DataTableErrors`. |
| "API actual contiene endpoints `[AllowAnonymous]`" | All `/api/datatable` endpoints already carry `RequireAuthorization()` and `RequireRateLimiting("fixed")`. |
| `GridKey` / `/api/grids` / `GridDefinitions` tables | Identifier stays `tableKey`; routes stay under `/api/datatable`; existing tables `TableDefinitions`, `TableColumns`, `UserTablePreferences` are extended in place and `UserTableViews` is added. No parallel `/api/grids` surface. |
| `IdCompany` isolation and shared views | No company/tenant concept exists (no column, no JWT claim). MVP is user-scoped (`UserId` from JWT `sub`). Shared views were added later (`feat/shared-views`): shared views are visible read-only to every authenticated user of the table and managed only by their owner. Company scoping and role/row-level authorization remain deferred. |
| `FilterOptionsSource` SQL text in metadata | Never executed and never returned to clients. Static option lists live in `Column.MetadataJson` (`options: [{ value, label }]`) for MVP; dynamic options are a later provider endpoint. |
| `sp_GetTableData` generic dynamic-table query | Replaced by per-grid providers with explicit stored procedures and explicit column lists, never `SELECT *` and never client-supplied identifiers. The legacy proc is retired once its last caller is gone. |
| Export | Async Hangfire job writing CSV first (Excel later), all DB access through stored procedures. |
| Frontend architecture (draft §10–23) | Kept as written (TanStack Table/Virtual internals, composable/headless API, renderer registry, cache-first persistence with local + remote sync), mapped to repo conventions (`@/` alias, `src/components/ui` shadcn, `sonner`, `next-themes`, `@/lib/problem`, `@/lib/constants`, auth token from `useAuthStore`). Primary API is `<DataGrid tableKey="...">`; the low-level `definition`/`data`/headless APIs remain available. |
| Phase 0 "audit the repo" | Already done. Phase 0 becomes a safe-baseline task plus the adaptation document itself. |

### S1 — Architecture conformance

All backend work stays inside the existing module boundaries and shared conventions:
`Modules.DataTable` (contracts, features/handlers/validators, domain ports, errors),
`Modules.DataTable.Infrastructure` (Dapper repositories, grid data providers, DI registration) and
`Modules.DataTable.Api` (minimal API endpoint map). No new projects, no controllers, no MediatR, no Entity
Framework. Handlers are railway-oriented with ResulTus; repositories/providers capture infrastructure failures
with `Result.TryAsync(..., mapper, token)`, log the exception with `LogError` and classify through
`SqlErrorClassification` with the module fallback. Every async API accepts `CancellationToken`. New errors
are generated factories in `DataTableErrors`; no inline `Error.X("CODE", ...)`. DTOs and validation follow
the existing FluentValidation + `ResulTus.Validation.FluentValidation` pipeline; module registrations go in
`DataTableModuleExtensions`.

### S2 — Compatibility and contract evolution

`WeatherList` and its existing behavior (stats, CRUD, dialogs, pagination, styling, Playwright suite) keep
working after every slice. Existing routes (`GET /api/datatable/{tableKey}`,
`POST|DELETE /api/datatable/{tableKey}/config`, `GET /api/datatable/{tableKey}/data`,
`POST /api/datatable/{tableKey}/export`) stay functional until the WeatherList migration (S26) removes their
last consumer; they are documented as compatibility projections in `ENDPOINT_INVENTORY.md`.
Any change to a route, auth requirement, request or success shape is recorded in `ENDPOINT_INVENTORY.md` in
the same work unit that changes it. The legacy merged config endpoint and `/config` routes are projections
over the new preferences storage (S7/S15). The legacy data `GET` is served through the validated provider
path once T4 lands. Legacy routes, `DataResponseDto<T>` and `sp_GetTableData` are deleted in T12, together
with the old frontend hooks and the presentational `DataTable`.

### S3 — Vocabulary

`tableKey` is the single identifier across database, routes, DTOs and frontend props (`gridKey` in the source
draft maps to `tableKey`). The React component library is called `DataGrid` and lives under
`src/components/data-grid/`. API column identity is `ColumnKey` → JSON `key`; `DisplayName` → JSON `title`;
`SortOrder` → `order`; `Width` → `width`; `IsAlwaysVisible` covers "cannot be hidden" (no duplicate
`IsRequired` flag is introduced).

### S4 — Scope decisions

MVP is scoped to the current single-user tenancy: preferences and views are owned per `UserId` from the JWT.
Company/tenant isolation, role-based grid authorization, row-level filtering and shared views are explicitly
out of MVP; the schema and provider resolution leave room for adding them later without renaming the
identifier. The provider registry plus active definition is the data allow-list: only grids with an
explicit provider are queryable, and the `Users` definition is removed from the seed. Export ships CSV first;
Excel is a later slice. The draft's future features (grouping, aggregation, inline editing, tree rows,
expandable rows, nested AND/OR filter groups, themes, i18n, company-managed templates, history) stay out of
MVP but the architecture (S21–S25) must not block them.

### S5 — Definition tables

Extend `dbo.TableDefinitions` (new columns; keep `TableKey` unique, `DisplayName` as the title, `DefaultPageSize`):
`Description NVARCHAR(500) NULL`, `DefinitionVersion INT NOT NULL DEFAULT 1`,
`MaxPageSize INT NOT NULL DEFAULT 100` (`CHECK (MaxPageSize > 0)`), `DefaultDensity NVARCHAR(20) NOT NULL
DEFAULT 'comfortable'`, `AllowGlobalSearch BIT NOT NULL DEFAULT 1`, `AllowColumnReorder BIT NOT NULL DEFAULT 1`,
`AllowColumnResize BIT NOT NULL DEFAULT 1`, `AllowColumnVisibility BIT NOT NULL DEFAULT 1`,
`AllowColumnPinning BIT NOT NULL DEFAULT 1`, `AllowSelection BIT NOT NULL DEFAULT 1`,
`AllowExport BIT NOT NULL DEFAULT 0`, `IsActive BIT NOT NULL DEFAULT 1`, `UpdatedAt DATETIME NULL`.
Invariant enforced in validation: `DefaultPageSize <= MaxPageSize`.

### S6 — Column metadata

Extend `dbo.TableColumns` (keep existing columns): `Description NVARCHAR(500) NULL`, `Renderer NVARCHAR(50) NULL`,
`Format NVARCHAR(100) NULL`, `MinWidth INT NULL`, `MaxWidth INT NULL` (when both set, min <= max),
`Alignment NVARCHAR(10) NULL` (`left|center|right`), `IsSearchable BIT NOT NULL DEFAULT 0`,
`IsResizable BIT NOT NULL DEFAULT 1`, `IsReorderable BIT NOT NULL DEFAULT 1`, `IsPinnable BIT NOT NULL DEFAULT 1`,
`AllowedOperatorsJson NVARCHAR(MAX) NULL` (`CHECK (AllowedOperatorsJson IS NULL OR ISJSON(AllowedOperatorsJson) = 1)`),
`DefaultValue NVARCHAR(MAX) NULL`, `MetadataJson NVARCHAR(MAX) NULL` (`ISJSON` check), `IsActive BIT NOT NULL DEFAULT 1`.
`IsRequired` from the draft maps to existing `IsAlwaysVisible`. Supported `DataType` values: `string`,
`integer`, `decimal`, `number`, `boolean`, `date`, `datetime`, `time`, `currency`, `percentage`, `enum`,
`status`, `custom` (`number` remains valid for the existing seed). `Renderer` is a frontend-resolvable id;
`MetadataJson` carries display hints only (no code). Default operators derive from `DataType`: text
(`equals, notEquals, contains, notContains, startsWith, endsWith, isEmpty, isNotEmpty`), numeric
(`equals, notEquals, greaterThan, greaterThanOrEqual, lessThan, lessThanOrEqual, between`), date/datetime
(`equals, before, after, between, isToday, isThisMonth`), boolean (`isTrue, isFalse`), enum/status
(`equals, notEquals, in, notIn`). `AllowedOperatorsJson`, when present, narrows that set. `FilterOptionsSource`
is retired from the API and the seed; the `Summary` seed options become static `metadata.options`.

### S7 — Preferences storage

Replace the per-field preference columns of `dbo.UserTablePreferences` with a versioned document:
`PreferencesJson NVARCHAR(MAX) NOT NULL` (`CHECK (ISJSON(PreferencesJson) = 1)`),
`SchemaVersion INT NOT NULL DEFAULT 1`, `Revision INT NOT NULL DEFAULT 1`, `CreatedAt`, `UpdatedAt`, keeping
`UserId`, `TableId` and the unique `(UserId, TableId)`. Preferences hold visual/query defaults only: column
visibility, order, widths, pinned side (`null|left|right`), density, page size and optional preferred sorting
schema `{"schemaVersion":1,"columns":[{"key":"Date","visible":true,"order":2,"width":140,"pinned":null}],
"sorting":[{"id":"Date","desc":true}],"density":"comfortable","pageSize":20}`. Filters live in views, not
preferences. `Revision` increments on every successful write and is the optimistic-concurrency token.
`UserTablePreferencesHistory` keeps auditing the changed document (`PreferencesJson`, `SchemaVersion`,
`Revision`, `ChangeType`, `ChangedAt`). Legacy `/config` routes map their DTOs to/from this document (S2).

### S8 — Personal views table

Add `dbo.UserTableViews`: `Id INT IDENTITY PK`, `UserId INT NOT NULL`, `TableId INT NOT NULL`
(`FK TableDefinitions ON DELETE CASCADE`), `Name NVARCHAR(100) NOT NULL`, `Description NVARCHAR(500) NULL`,
`ConfigurationJson NVARCHAR(MAX) NOT NULL` (`CHECK (ISJSON(ConfigurationJson) = 1)`),
`IsDefault BIT NOT NULL DEFAULT 0`, `IsShared BIT NOT NULL DEFAULT 0`, `CreatedAt`,
`UpdatedAt`, unique `(UserId, TableId, Name)`, index on `(UserId, TableId)`. `ConfigurationJson` schema v1:
`{"schemaVersion":1,"filters":[],"search":null,"sorting":[],"columns":[],"density":null,"pageSize":null}`;
every property is optional and omitted means "inherit user preferences". One default view per user and table
(enforced transactionally). No FK to `Users` (the table is owned by the Auth module), matching the existing
preferences table.

### S9 — Stored procedures, seed and SQL project

All DataTable SQL goes through stored procedures (no ad-hoc SQL in repositories, including export). New and
changed procs: `sp_GetTableDefinitions`, `sp_GetTableDefinition`, `sp_GetUserTablePreferences`,
`sp_SaveUserTablePreferences` (atomic revision check inside the procedure; returns the new revision or
signals conflict), `sp_DeleteUserTablePreferences`, `sp_GetUserTableViews`, `sp_GetUserTableViewById`,
`sp_CreateUserTableView`, `sp_UpdateUserTableView`, `sp_DeleteUserTableView`, `sp_SetDefaultUserTableView`
(transactional), `sp_CreateExportRequest`, `sp_GetExportRequest`, `sp_CompleteExportRequest`, and one
explicit data proc per grid (e.g. `sp_WeatherForecast_GridData` with `@Search`, `@SortingJson`,
`@FiltersJson`, `@Page`, `@PageSize`; explicit column list and a server-side guard on page size). Sort and
filter identifiers are resolved through server-side constant maps; client values are always parameters; no
client string is concatenated into SQL. Update `dbo/Seed/DataTable_Metadata_Seed.sql`: remove the `Users`
definition and its columns; update `WeatherForecasts` with the new definition/column fields (PageSize 20,
capabilities, renderer/meta per column, static summary options). Every new or changed SQL file is registered
with `<Build Include="...">` in `Arquitectura.Database.sqlproj`. The SQL project is outside
`Arquitectura.Cli.slnf` and CI, so DB changes are verified by publishing the database project locally and
calling the procs; record that evidence in the task.

### S10 — Data providers

Add the port in `Modules.DataTable` and implementations in `Modules.DataTable.Infrastructure`:
`IGridDataProvider { string TableKey { get; } Task<Result<PaginatedResponse<Dictionary<string, object>>>> ExecuteAsync(GridDataRequest request, CancellationToken cancellationToken); }`
plus a registry resolved from DI (`IEnumerable<IGridDataProvider>` keyed by `TableKey`, case-insensitive).
Each provider owns its explicit stored procedure and its explicit column list; it never accepts table or
column identifiers from the client, never uses `SELECT *`, and never executes SQL built from request strings.
Provide `WeatherForecastGridDataProvider` in the first delivery; additional grids register one provider each.
Resolution rules: definition must exist, be active, have columns and have a registered provider; otherwise the
handler returns `DataTableErrors.TableNotFound` (404) so unregistered tables are indistinguishable from
missing ones. Register providers in `DataTableModuleExtensions`.

### S11 — Data request validation

New request DTO: `{ "page": 1, "pageSize": 20, "search": "empresa", "sorting": [{ "id": "Date", "desc": true }], "filters": [{ "id": "Summary", "operator": "contains", "value": "sun" }] }`.
FluentValidation validates shape and size (page >= 1, pageSize >= 1, bounded array lengths, bounded string
lengths). The handler validates against the resolved definition: `pageSize <= MaxPageSize`; sorting ids exist,
are active and `IsSortable` (duplicates rejected); filter ids exist, are active and `IsFilterable`; each
operator is allowed by `DataType` and narrowed by `AllowedOperatorsJson`; value shape matches the operator
(`between`/`in`/`notIn` require arrays, `isEmpty`/`isNotEmpty` take no value); `search` is accepted only when
`AllowGlobalSearch` is enabled and applies only to `IsSearchable` columns. Violations return 400 validation
ProblemDetails with field names, never values. The client resets `page` to 1 on filter, search, sort or
pageSize change; the server validates the page it receives.

### S12 — Data response and server-side execution

Response body: `{ "items": [ { "Id": 1, "Date": "...", "TemperatureC": 22, "Summary": "Mild" } ], "page": 1, "pageSize": 20, "totalCount": 350, "totalPages": 18, "hasNextPage": true, "hasPreviousPage": false }`.
Reuse the shape and semantics of `BuildingBlocks.Abstractions.Pagination.PaginatedResponse<T>` (computed
`TotalPages`, `HasNextPage`, `HasPreviousPage`). Row keys match the definition column keys; the provider
projects only the active/authorized columns of its grid. Filtering, search, sorting and pagination execute
server-side in the provider's stored procedure; the server never downloads all rows to filter in memory. The
page size guard is repeated in SQL. `DataResponseDto<T>` is retired with the legacy endpoint.

### S13 — Definition HTTP contract

`GET /api/datatable` lists available grids (active definition + registered provider):
`[{ "tableKey": "WeatherForecasts", "title": "Pronósticos del tiempo", "description": null, "definitionVersion": 2 }]`.

`GET /api/datatable/{tableKey}/definition` returns:
```json
{
  "tableKey": "WeatherForecasts",
  "title": "Pronósticos del tiempo",
  "description": "Pronósticos registrados",
  "definitionVersion": 2,
  "defaultPageSize": 20,
  "maxPageSize": 100,
  "defaultDensity": "comfortable",
  "capabilities": {
    "globalSearch": true, "columnReorder": true, "columnResize": true, "columnVisibility": true,
    "columnPinning": true, "selection": true, "export": false
  },
  "columns": [
    {
      "key": "Date", "title": "Fecha", "description": null, "dataType": "date", "renderer": "date",
      "format": null, "defaultVisible": true, "order": 2, "width": 140, "minWidth": 100, "maxWidth": 260,
      "alignment": "left", "sortable": true, "filterable": true, "searchable": false, "resizable": true,
      "reorderable": true, "pinnable": true, "alwaysVisible": false, "filterType": "daterange",
      "allowedOperators": ["equals", "before", "after", "between", "isToday", "isThisMonth"],
      "defaultValue": null, "metadata": null
    }
  ]
}
```
`filterOptionsSource` is never returned. Unknown, inactive or provider-less keys return 404
`TABLE_NOT_FOUND`.

### S14 — Data HTTP contract

`POST /api/datatable/{tableKey}/data` accepts the S11 request body and returns 200 with the S12 body.
Unknown/unregistered tables → 404; invalid shape/columns/operators/paging → 400 ProblemDetails with `errors`.
The legacy `GET /api/datatable/{tableKey}/data` keeps its old contract until T12 but executes through the
validated provider path from T4 onward.

### S15 — Preferences HTTP contract and concurrency

- `GET /api/datatable/{tableKey}/preferences` → `{ "schemaVersion": 1, "revision": 0, "updatedAt": null, "preferences": null }`
  when nothing is stored, otherwise the stored document with `revision >= 1`.
- `PUT /api/datatable/{tableKey}/preferences` body `{ "schemaVersion": 1, "expectedRevision": 0, "preferences": { ... } }`
  → 200 `{ "schemaVersion": 1, "revision": 1, "updatedAt": "...", "preferences": { ... } }`. When
  `expectedRevision` differs from the stored revision the response is 409 ProblemDetails with
  `code: PREFERENCES_CONFLICT` and the current revision surfaced to the client (in the `errors` map under
  `currentRevision`, or via an immediate GET if the shared writer cannot carry it).
- `DELETE /api/datatable/{tableKey}/preferences` → 204, idempotent, audited, revision reset.
Server validation against the current definition: column keys must exist and be active, order unique,
widths within the column's min/max (when set), density in `comfortable|compact|spacious`, pageSize within
`1..MaxPageSize`, sorting columns sortable. `UserId` always comes from `ICurrentUser.UserIdResult`, never
from the body. Definition changes are reconciled by the client using `definitionVersion` (S24); the server
returns stored data untouched on read and validates on write.

### S16 — Views HTTP contract

Under `/api/datatable/{tableKey}/views`: `GET` list, `GET /{id}`, `POST` (201), `PUT /{id}` (200),
`DELETE /{id}` (204), `PUT /{id}/default` (200). DTO: `{ id, tableKey, name, description, configuration,
isDefault, isShared, isOwner, createdAt, updatedAt }`; `configuration` is a typed object matching the S8 schema.
Rules: name required and unique per user/table (409 `VIEW_NAME_CONFLICT`); list/read returns owned views plus
shared views of the same table with viewer-scoped `isOwner`/`isDefault`, while update/delete/default require
ownership and answer 404 for non-owners (no existence leak); `configuration` is validated against the current
definition with the same rules as preferences and S11 filters/sorting; only one default per user/table;
`isShared` shares the view with all authenticated users of the table and only the owner can toggle it on
`PUT`. Applying a view overrides only the aspects present in its configuration and keeps the user's
preferences for omitted aspects.

### S17 — Error taxonomy and HTTP mapping

New `DataTableErrors` factories (generated): `TableNotFound` (existing), `InvalidSortColumn`,
`InvalidFilterColumn`, `InvalidFilterOperator`, `InvalidFilterValue`, `InvalidTableRequest`, `PageSizeOutOfRange`,
`PreferencesConflict` (Conflict → 409), `ViewNotFound` (NotFound), `ViewNameConflict` (Conflict),
`ViewSharingNotSupported` (Validation, retired when shared views shipped). Invalid definition keys still answer 404 `TABLE_NOT_FOUND`. Shape
validation uses FluentValidation → 400 with `errors`. Database failures keep the existing classification and
Module fallback; server text never reaches the response. `ENDPOINT_INVENTORY.md` lists every route and its
statuses/body notes.

### S18 — Authentication, authorization and isolation

Every endpoint keeps `RequireAuthorization()` and `RequireRateLimiting("fixed")`. Identity comes only from
`ICurrentUser` (`UserIdResult`); no request field can impersonate a user. Preferences/views are always
queried and modified with the authenticated `UserId`. Definitions and data resolve only active grids that
have a registered provider; the seed no longer exposes `Users` and no generic physical-table query exists
after T4/T12. MVP authorization is "authenticated user can use registered grids"; role/tenant/row-level
authorization is documented as deferred alongside the tenancy decision.

### S19 — Caching, resilience and logging

Read-only queries may implement `IResilientRequest`; write commands and preferences/views mutations do not.
Caching stays explicit read-through via `QueryCachingExtensions.GetOrSetAsync`; do not cache preferences,
views or grid data. If definition caching is added it must be keyed by `tableKey` + `definitionVersion` and
invalidated when definitions change (definition administration is out of MVP). Repositories and providers
log captured exceptions with `LogError` and classify through `SqlErrorClassification`; no `try/catch` in
handlers.

### S20 — Export

Keep `POST /api/datatable/{tableKey}/export` (202 `{ requestId, message }`; legacy request shape preserved
until T12, new request mirrors S11 plus `allFiltered: boolean`). Export is validated with the same column,
operator and page-size rules and is available only when `AllowExport` is enabled. A Hangfire job (same
registration pattern as `WeatherForecastJobs`) calls the grid provider to stream the selected page or the
entire filtered set and writes a CSV; `ExportRequests` is written and updated only through stored procedures;
status is readable via `GET /api/datatable/exports/{requestId}` (owner only) returning
`{ requestId, status, fileName, downloadUrl, error }`. Respect definition permissions and never include
unauthorized columns. Excel and large-file streaming optimization are later.

### S21 — Frontend core architecture and dependencies

Keep the draft's structure under `Arquitectura.Client/src/components/data-grid/`: `core/` (`DataGrid`,
`DataGridProvider`, context, `useDataGrid`, state types), `engine/` (column, sorting, filtering, pagination,
selection wrappers around TanStack Table), `components/` (`table`, `toolbar`, `columns`, `filters`,
`pagination`, `selection`, `views`, `actions`, `states`), `adapters/` (`query`, `rest`, `local`),
`persistence/` (providers, caches, local-storage, remote, synchronization), `renderers/`, `hooks/`, `types/`,
`utils/`, `themes/`, `locales/`, and the public barrel `index.ts`. Add only `@tanstack/react-table` and
`@tanstack/react-virtual` (no other table library). Reuse `src/components/ui` (shadcn/ui), `sonner`,
`next-themes`, `@/lib/constants`, `@/lib/problem` and the `useAuthStore` token pattern. No TanStack Table
types in the public API. TypeScript stays strict; no `any` in public exports.

### S22 — Frontend renderer registry and column model

The backend definition is the only source of columns; the frontend converts it into engine columns and never
enables a column the server did not send. `RendererRegistry` resolves semantic renderer ids from metadata
(`text`, `number`, `currency`, `date`, `datetime`, `boolean`, `status`, `enum`, ...) to components; unknown
renderers fall back to `text`; metadata is data only (never executable). Renderers receive value, row,
column definition and context. `status` variants come from column metadata (e.g.
`{"variants":{"active":"success","inactive":"secondary"}}`). Consumers can override or register renderers
through the provider/registry.

### S23 — Frontend state, query hooks and usage modes

State is centralized in the core and separated into query state (page, pageSize, search, sorting, filters),
visual state (visibility, order, sizing, pinning, density), selection state, view state and sync state.
Filter, search, sort changes reset page to 1; pageSize changes update the query. TanStack Query hooks:
`useGridDefinition`, `useGridData`, `useGridPreferences`, `useSaveGridPreferences`,
`useResetGridPreferences`, `useGridViews`, `useGridView`, `useCreateGridView`, `useUpdateGridView`,
`useDeleteGridView`, `useSetDefaultGridView`; keys are hierarchical (`["grids", tableKey, "definition"]`,
`["grids", tableKey, "preferences"]`, `["grids", tableKey, "views"]`,
`["grids", tableKey, "data", request]`). Use `placeholderData`/previous-data behavior to avoid page-change
flicker, ignore stale responses (TanStack Query abort signal), debounce search, and keep preferences
persistence separate from the TanStack Query cache. Modes: declarative (`<DataGrid tableKey="...">` loading
definition/preferences/data through hooks, and the low-level `<DataGrid definition={...} data={...}
persistence={...}>`), composable (child components sharing the `DataGridProvider` context), and headless
(`useDataGrid({ tableKey | definition, data })` returning typed state and setters/operations). Zustand is
used only if global cross-page UI state genuinely needs it, never for per-grid state.

### S24 — Frontend persistence and synchronization

Keep the draft's multi-layer persistence: two independent caches (`GridDefinitionCache`,
`GridPreferencesCache`), the `GridPersistenceProvider<T>` interface
(`load/save/remove`), localStorage provider by default and IndexedDB provider for larger/structured caches,
plus the remote provider over the preferences/view endpoints. Cache-first load: apply local preferences
immediately, fetch definition and preferences in the background, reconcile on `definitionVersion`/revision.
Local keys are scoped to user and table: `datagrid:v1:{userId}:{tableKey}:definition` and
`datagrid:v1:{userId}:{tableKey}:preferences` (a company segment is added only when tenancy exists). Never
store tokens or credentials. Writes update memory and local storage immediately, mark pending changes, and
sync to the server with debounce (~800 ms), bounded retries, revision-based conflict handling and explicit
sync states (`synced`/`pending`/`error`) that never block table usage. Offline or server failure keeps local
preferences working. `BroadcastChannel` (or equivalent) propagates preference changes across tabs without
loops or silent overwrites. Versioning rules: drop keys of columns no longer in the definition, add new
columns with defaults, clamp widths to min/max, drop invalid sorting, normalize order; never discard the
whole configuration for a minor definition change.

### S25 — Frontend components and feature scope

Deliver the draft's core components in the component slice: `DataGrid`, provider/context, `DataGridTable`,
header/head/body/row/cell/footer, loading/empty/error states, toolbar, search, column visibility menu,
filters (active filters, text/number/date/select/boolean inputs, clear), server pagination controls and page
size selector, density control, sort indicators, column resizing/reordering/pinning, row selection (page
and explicit ids, selected count) and row/menu actions. The views slice adds the view selector, save/rename/
delete, default view, and share UI kept disabled in MVP. Bulk actions and export UI wrap the validated
endpoints; virtualization via TanStack Virtual is optional and enabled only where row counts justify it.
Advanced items from the draft (grouping, aggregation, inline editing/validation, tree rows, expandable
rows, context menu, nested filter builder) are architectural placeholders only in MVP; grouping and
aggregation were added later in `feat/grid-grouping-aggregation` (single-level server-side summary rows),
while inline editing, tree/expandable rows and nested filter groups remain placeholders. All interactive
elements are accessible (keyboard, ARIA on headers/sort state/selection) and theme-aware.

### S26 — WeatherList migration and legacy retirement

`WeatherList` is the first real consumer: add the `WeatherForecasts` definition key usage, renderers for
`Id`/`Date`/`TemperatureC`/`Summary`, server-side data through the grid API while create/edit/delete keep
using the existing weather endpoints and mutation hooks. Preserve the stats cards (computed from the current
page's items as today), PageHeader, dialog flows, toast messages, theming and pagination behavior. Keep
`e2e/weather.spec.ts` passing and add grid scenarios. After the page migrates, remove the presentational
`DataTable`, `DataTableToolbar`, `useDataTableConfig`, `useDataTable`, `src/services/dataTableApi.ts` and the
legacy `/api/datatable` routes and `sp_GetTableData` once nothing references them; update
`ENDPOINT_INVENTORY.md` accordingly.

### S27 — Tests, quality gates and documentation

Backend xunit v3 tests cover: definition mapping and capabilities, column metadata, request validation
(page/pageSize/sorting/filters/operators/search), provider resolution and isolation (unknown table 404,
`Users` absent, inactive definition, no provider), `WeatherForecastGridDataProvider` query behavior with
stubbed connection/parameters, preferences revision/conflict/delete, views CRUD/ownership/default/isShared
rejection, error mapping and authentication failures. Frontend Vitest + RTL tests cover engine wrappers,
renderer registry, column mapping, state reset rules, query hooks (mocked API), localStorage/IndexedDB
providers, debounce/sync/conflict/offline, reconciliation across definition versions, BroadcastChannel, and
core components. Playwright extends `e2e/weather.spec.ts`: hide/reorder/resize/pin a column, change density,
paginate, reload and confirm preferences persist, open a second browser context and confirm server
preferences load, save a view and apply it, custom search/filter/pagination, and shared-view rejection
(MVP). Gates per slice: `dotnet build Arquitectura.Cli.slnf` (0 warnings/errors), focused + full
`dotnet test`, `npm run build`, `npm run lint`, `npm run test:run`, and `npm run test:e2e` once the UI is
wired. Documentation updates: `ENDPOINT_INVENTORY.md` on every contract change, `ROADMAP.md` item 3 status,
`ARCHITECTURE.md`/`AGENTS.md` if module conventions change, public DataGrid API/renderers/persistence docs
and usage examples. No slice is done until its gates pass.

## Tasks

| ID | Specs | Route | Status | Evidence |
|----|-------|-------|--------|----------|
| T1 | S2, S4, S6, S18 | inline | done | `6a54573`. RED: `SaveConfig` accepted PageSize 101 and `ColumnConfigDto` exposed `FilterOptionsSource`; policy/handler tests failed to compile (`CS0234`/`CS0246`). GREEN: focused 26/26, verifier probes 30/30, full suite 222/222, Release build 0 errors; client build/lint/Vitest 5/5. Verifier: no blockers. |
| T2 | S5-S9 | inline | done | `402eb33` + `2c15e8d` + `0b9a7b5` + `fc83939`. All 24 SQL scripts executed live on SQL Server 2022 (0 failures) and own probes passed (seed, legacy order/duplicate/filter round-trip, revision conflicts, views default/ownership/index/config list, export statuses, transactional audit); full suite 225/225. Verifier: 3 blockers found and rechecked resolved. RDD review escalated/stopped on R4-1; migration script added in `fc83939` (see L15). |
| T3 | S3, S13, S17 | inline | done | `3506a17`. RED: missing definition DTOs (`CS0246`). GREEN: focused `DataTableDefinitionTests` 8/8, full suite 233/233, Release build 0 errors; `ENDPOINT_INVENTORY.md` updated. |
| T4 | S10-S12, S14, S17, S19 | inline | done | `7765e4e` + `c6df08c`. Provider registry + `WeatherForecastGridDataProvider` + `sp_WeatherForecast_GridData`; live SQL probes passed (paging, sort, search, filters, injection checksum); suite 271/271; verifier 2 blockers fixed and rechecked resolved (21 probes committed). |
| T5 | S7, S15, S17 | inline | done | `436f18c`. GET/PUT/DELETE `/preferences` with revision/409, definition-aware validation, repository over preferences procs and legacy `/config` projection intact; `DataTablePreferencesTests` 28/28, full suite 299/299. |
| T6 | S8, S16, S17 | inline | done | `c4479c7` + `a4fc337`. Views CRUD/default API with ownership/table guard, shared rejected, config validation; verifier no blockers (47 probes committed); suite 380/380. |
| T7 | S9, S20 | inline | done | `eb1e199` + `5f39a1f`. Export accepts legacy object filters or S11 query shape + `allFiltered`, enforces definition/capability/owner rules and S11 shape bounds (validator + handler), persists only through `sp_CreateExportRequest`/`sp_GetExportRequest`/`sp_CompleteExportRequest`; Hangfire `DataTableExportJob` streams selected page or filtered set to CSV and records `Processing`/`Completed`/`Failed`; new owner-only `GET /api/datatable/exports/{requestId:guid}` (`EXPORT_NOT_FOUND`); `ENDPOINT_INVENTORY.md` updated. Verifier blocker B1 fixed and recheck resolved; live SQL 2022 + HTTP probes passed; suite 405/405; Release build 0 errors. |
| T8 | S21–S23 | inline | done | `b7b5d2d`. Added `@tanstack/react-table@^9.3.3` and `@tanstack/react-virtual@^3.15.4`; created `src/components/data-grid/` structure (`core`, `engine`, `adapters/{rest,query,local}`, `renderers`, `hooks`, `types`, `utils`, placeholders for `components`/`persistence`/`themes`/`locales`, barrel). REST adapter (`API_BASE` + auth token + RFC 9457 `GridApiError`), hierarchical query keys and all 11 S23 query hooks, TanStack v9 feature/engine wrappers (column/sorting/filtering/pagination/selection + internal `useGridTableEngine`), `RendererRegistry` with built-ins/fallback/overrides/status variants, headless `useDataGrid` + `DataGridProvider`/`DataGridContext`/`DataGrid` declarative and low-level modes. Tests: `npm run test:run` 29/29 (7 files), `npm run build` OK, `npm run lint` clean. Risk: none. RDD plain assess (base `6154915`): medium/`under_budget`, `review_due: false`. |
| T9 | S23, S25 | inline | done | `06c121d`. Components under `src/components/data-grid/components/`: `DataGridTable` with header/body/row/cell/footer, sortable headers (`aria-sort`, indicators, page reset), renderer cells, selection checkbox column and row actions; `DataGridToolbar` with search (clear), column visibility menu (always-visible guard, Escape/outside close), density select and selection summary; `DataGridFilters` (active chips, remove/clear, text/number/date/select/boolean/`between`/`in` inputs, valueless operators); `DataGridPagination` (prev/next/page info/page size); `DataGridLoadingState`/`DataGridEmptyState`/`DataGridErrorState` (retry); default `DataGrid` layout renders toolbar/filters/table/pagination when no children. Headless hook adds `refetch`/`setRowSelectionState`; query hooks conditionally pass `staleTime`/`retry` so client defaults apply. Tests: `npm run test:run` 43/43 (9 files), `npm run build` OK, `npm run lint` clean. Risk: none. RDD plain assess (base `6154915`): medium/`under_budget`, `review_due: false`. |
| T10 | S24 | inline | done | `92f7d1e`. Added `persistence/` with user/table keys (`datagrid:v1:{userId}:{tableKey}:definition|preferences`), localStorage and IndexedDB providers (`fake-indexeddb` devDependency for tests), `GridDefinitionCache`/`GridPreferencesCache`, remote preferences/views provider over REST, definition-version reconciliation (drop removed columns, add new defaults, clamp widths/pageSize, filter sorting, normalize order), `GridPersistenceManager` (800 ms debounce, bounded retries, 409 revision refresh/retry, explicit `synced`/`pending`/`error`, BroadcastChannel without loops) and `useGridPersistenceManager` wired into `useDataGrid` for cache-first definition/preferences, remote reconciliation, immediate local writes, pending sync resume and cross-tab updates. Tests: `npm run test:run` 65/65 (12 files), `npm run build` OK, `npm run lint` clean. Risk: none. RDD plain assess (base `6154915`): medium/`under_budget`, `review_due: false`. |
| T11 | S25 | inline | done | `41cda1a`. Added `DataGridViewMenu` (list/apply, save current configuration, rename, delete, set default, disabled share UI), column menu reorder (move left/right) and pin controls plus keyboard/pointer `ColumnResizer`, `DataGridBulkActions`, `DataGridExportMenu` with `useCreateGridExport`/`useGridExportStatus` (polling Pending/Processing, current page vs all filtered), optional `virtualizeThreshold` row virtualization via TanStack Virtual, toolbar/layout wiring, and `tableKey`/`adapter` exposure on headless result. Tests: `npm run test:run` 71/71 (13 files), `npm run build` OK, `npm run lint` clean. Risk: none. RDD plain assess (base `6154915`): medium/`under_budget`, `review_due: false`. |
| T12 | S2, S26 | inline | done | `505e78b`. `WeatherList` now uses `DataGrid tableKey="WeatherForecasts"` with per-column weather renderers (Id/Date/TemperatureC/Summary), grid definition/data server-side, stats from current page, PageHeader Create, row Edit/Delete actions, delete dialog/toasts, pagination, and weather mutation invalidation of grid data. Removed legacy frontend `DataTable`, `DataTableToolbar`, `useDataTable`, `useDataTableConfig`, `dataTableApi`; removed backend legacy config/data routes, handlers/DTOs/validators/repository methods, `sp_GetTableData` and legacy config procs; updated `ENDPOINT_INVENTORY.md` and Playwright spec with grid scenarios (15 tests listed). Backend suite 381/381, frontend suite 73/73 (14 files), build/lint clean; full e2e runtime pending T13 gates. Risk: none. RDD plain assess (base `6154915`): medium/`under_budget`, `review_due: false`. |
| T13 | S17, S27 | inline | done | `91469a2`. Added `docs/datagrid.md` (backend overview, usage modes, renderers, persistence/sync, WeatherList example, known limitations), updated `README.md`, `ARCHITECTURE.md`, `AGENTS.md`, `ROADMAP.md` (item 3 moved to Completed) and `TECHNICAL_DEBT.md`; stabilized Playwright config (`workers: 1`) and e2e selectors/unique fixtures. Final gates: `dotnet build Arquitectura.Cli.slnf -c Release` 0 errors, `dotnet test` 381/381, `npm run build` OK, `npm run lint` clean, `npm run test:run` 73/73 (14 files), `npm run test:e2e` 15/15 against fresh SQL Server 2022 DB + HTTPS Host. Risk: none. RDD plain assess (base `6154915`): medium/`under_budget`, `review_due: false`. |

## Log

- **L1** — User: "Datatable improvements: Te voy a pasar un texto copiado de otra IA, analizalo, por que habrá
  cosas que ya habramos realizado, pero otras no, o que haya que mejorar:" followed by the external Spanish
  DataGrid implementation specification (sections 1–30, pasted in the session; not duplicated here). Then:
  "Adapta la spec, aunque de la parte del front creo que esta bastante bien".
- **L2** — Analysis evidence at `master` @ `6154915`: repository is `Modules/{Auth,Weather,DataTable}` with
  Minimal APIs, first-party mediator and ResulTus 1.5.0 (not .NET 10/Controllers/MediatR); JWT carries only
  `sub`/`email` and no company/tenant exists; `/api/datatable` endpoints already require authorization; the
  DataTable module already has `TableDefinitions`, `TableColumns`, `UserTablePreferences` (+ history),
  `ExportRequests`, `sp_GetTableConfig`, `sp_SaveUserTableConfig`, `sp_DeleteUserTableConfig`,
  `sp_GetTableData` and a seeded `WeatherForecasts` and `Users` definition. Frontend is React 19, TS strict,
  TanStack Query, Zustand, shadcn/ui with Vitest/RTL/Playwright already configured; TanStack Table/Virtual
  are not installed.
- **L3** — Defects found in the baseline that motivate T1/T4: `sp_GetTableData` builds `@pN` placeholders in
  dynamic SQL without declaring/passing them (any filter fails); data access is authenticated-only and
  `SELECT * FROM QUOTENAME(@TableKey)` while `Users` is a seeded definition; save-config accepts any
  `PageSize > 0` while data rejects above 100; export uses an ad-hoc `INSERT` and is a stub;
  `useDataTableConfig` sets state during render; the seed stores raw SQL in `TableColumns.FilterOptionsSource`.
- **L4** — Decisions taken in the adaptation: extend the existing tables/module/routes instead of creating
  `Grid*`/`/api/grids`; keep `tableKey` as the identifier; user-scoped MVP with tenancy/shared views/role
  authorization deferred; preferences stored as a versioned JSON document with revision concurrency;
  per-grid `IGridDataProvider` with explicit SPs replaces generic dynamic SQL; static filter options in
  metadata for MVP; export CSV via Hangfire; frontend architecture kept from the draft with repo conventions
  and primary `<DataGrid tableKey="...">` API.
- **L5** — Assumptions open for owner confirmation (not blocking the spec): tenancy timeline, which
  grid-level roles/authorization to add when tenancy lands, and whether export download should be served by
  an API endpoint or external storage. Defaults chosen above apply until changed.
- **L6** — User: "adelante", authorizing the plan starting with T1 (S2, S4, S6, S18).
- **L7** — T1 implementation: `ITableExposurePolicy`/`TableExposurePolicy` allow-list (`WeatherForecasts`,
  case-insensitive) registered as a singleton; all five handlers answer `TABLE_NOT_FOUND` without calling
  the repository for unexposed keys; `Users` removed from `DataTable_Metadata_Seed.sql`; `FilterOptionsSource`
  removed from the seed UPDATE, `sp_GetTableConfig` SELECT, `ColumnConfigDto`, repository mapping and the
  frontend `ColumnConfig` type; shared `DataTableLimits` (1..100) used by both validators.
  `ENDPOINT_INVENTORY.md` notes updated. Risk: item 2 (changes the authorization guard deciding which
  table keys the DataTable endpoints may read, save or export).
- **L8** — T1 test-first evidence: RED observed in `DataTableValidationTests` (SaveConfig accepted
  `PageSize` 101; `ColumnConfigDto` exposed `FilterOptionsSource`) and in `DataTableExposureTests`
  compilation (`CS0234` missing Policies namespace, `CS0246` missing policy type/`RequestError` import).
  GREEN: focused validation+exposure 26/26; after committing the verifier's durable probes,
  `DataTableBaselineProbesTests` 30/30 and full suite 222/222; `dotnet build Arquitectura.Cli.slnf -c Release`
  0 errors; client `npm run build`, `npm run lint`, `npm run test:run` 5/5.
- **L9** — Independent verification (fresh read-only `gentle-ai-verify`, baseline `6154915`, no blockers):
  verified the T1 slice of S2/S4/S6/S18 through its own probes (policy case variants and denials, all five
  handlers with strict-mock repository and zero calls, 404 `TABLE_NOT_FOUND` ProblemDetails, DI singleton
  lifetime, validator boundaries/message, serialized DTO without `filterOptionsSource` or SQL text, SQL
  edits structurally, baseline suite 166 vs 222). Advisories left open: pre-existing NRE in
  `SaveDataTableConfigCommandValidator` when `Config` is null; `DataTable_Metadata_Seed.sql` has no
  `<Build Include>` in `Arquitectura.Database.sqlproj` (pre-existing); DB execution of the updated seed and
  proc unverified locally (no SQL Server); generic `sp_GetTableData` remains until T4/T12. Its durable
  probes were committed in `Arquitectura.Tests/Modules/DataTableBaselineProbesTests.cs` (30 passing cases)
  and its scratch directory was removed. Work-unit commit `6a54573`.
- **L10** — RDD assessment over `6a54573`..`ad69800` (base `6154915`): native `review assess` reported
  medium/`under_budget`; the parent raised the tier with `--escalate-item 2` (T1 changes the exposure guard),
  giving `review_due: true` (`high_risk`). The `gentle-ai.review-integration.consent/v3` envelope was relayed
  and the owner chose "Skip this time" (`declined`, candidate-scoped). The resulting
  `gentle-ai review start --consent declined` answered `action: declined` with no lineage or review record;
  the reviewed boundary stays at the branch point `6154915`.
- **L11** — T2 implementation: extended `TableDefinitions`/`TableColumns`/`UserTablePreferences`/
  `UserTablePreferencesHistory`, added `UserTableViews`, 15 new stored procedures (definitions, preferences
  with optimistic `Revision`, views with single default, export request lifecycle), rewrote the legacy config
  procedures as projections over `PreferencesJson`, updated the `WeatherForecasts` seed to definition
  v1/PageSize 20/static metadata options, and registered all new/changed SQL files in
  `Arquitectura.Database.sqlproj`. Risk: item 1 (persisted schema/format change: preferences become a
  versioned JSON document with revision and the legacy columns are replaced).
- **L12** — T2 own verification: all 24 changed/new SQL files executed on a throwaway local SQL Server 2022
  container with 0 failures after fixing `THROW` separator syntax in the four transaction procedures; probes
  covered seed, legacy save/get round-trip (including update revision 2), preferences conflicts/increments/
  delete audit, views ownership/name conflicts/single default, export create/complete, and accent storage
  (243, 176). Full backend suite 225/225 after adding `DataTableSqlModelTests`; container and temporary probe
  files removed.
- **L13** — Independent verification round 1 (`402eb33` vs `0792612`) found 3 blockers: seed not registered
  in the SQL project, missing `(UserId, TableId)` index on `UserTableViews`, and legacy `VisibleColumns`
  order/duplicates not preserved. Correction commit `2c15e8d` registered the seed (plus 3 static tests in
  `Arquitectura.Tests/Modules/DataTableSqlModelTests.cs`), added `IX_UserTableViews_UserId_TableId`, and
  rebuilt the legacy column projection with a deduplicated first-occurrence order. The limited recheck
  resolved all three blockers (S2/S7/S8/S9 met in T2 scope) and re-ran the live SQL suite with 0 failures.
  Advisories left open: `@ExpectedRevision = NULL` bypass in `sp_SaveUserTablePreferences`; first-time
  conflict returns `Revision NULL`; `sp_GetUserTableViews` omits `ConfigurationJson`; seed literals lack
  `N''` prefixes; single-default uniqueness is transactional only; `sp_CompleteExportRequest` accepts
  arbitrary statuses; legacy `VisibleColumns` entries longer than 100 characters now fail with 2628;
  verifier scratch directories removed by the parent. Work-unit commits `402eb33`, `2c15e8d`.
- **L14** — RDD native review over the open slice `6154915..da5fd45` (target
  `sha256:b61d7d7fb01c029a00c39283241b6d7de9f191774e0399cac4b71ba5b0e44cce`, lineage
  `review-5b8166f71145f335`) ran with risk, resilience, readability and reliability lenses. The refuter
  corroborated the legacy config filter loss (`sp_SaveUserTableConfig` ignored `@ActiveFilters`/`@FilterValues`
  and `sp_GetTableConfig` returned empty) and the review ended in terminal `stop`
  (`native_stop_required`, state `escalated`) because finding R4-1 (destructive `UserTablePreferences` schema
  change without a migration/backfill path) has unknown causality. No approval or receipt was produced.
  Review follow-up commit `0b9a7b5` preserves legacy filters under `PreferencesJson.legacy`, makes delete
  audit transactional, rejects NULL `ExpectedRevision`, returns revision 0 on first conflict, includes
  `ConfigurationJson` in the view list, validates export statuses (`Processing|Completed|Failed`) and uses
  N-prefixed seed literals; verified live on SQL Server 2022 (probes passed, invalid revision/status
  rejected). Open maintainer decision: whether existing databases are rebuilt from seed or a migration
  script must convert legacy `UserTablePreferences` rows before publishing the new schema. A fresh plain
  assess on the new head (`0b9a7b5`, base `6154915`) reports medium/`under_budget`.
- **L15** — Owner answered "si" to adding a migration/backfill script for existing databases. Commit
  `fc83939` adds `Arquitectura.Database/Migrations/20261219_UserTablePreferences_ToJson.sql` (registered as
  `None` in the SQL project): an idempotent script that adds the new preference columns and backfills
  `PreferencesJson` from legacy `VisibleColumns`/`ActiveFilters`/`FilterValues`/`SortConfig`/`PageSize`,
  preserving visible order/deduplication and the legacy filters, sets `SchemaVersion`/`Revision`/`CreatedAt`,
  and no-ops on already migrated or new-schema databases. Live-verified on SQL Server 2022 against a
  simulated legacy table (two rows including duplicate keys: probes passed, rerun byte-identical, new-schema
  no-op). Run it before publishing the updated database project. R4-1 maintainer decision is resolved.
- **L16** — T3 implemented in `3506a17`: definition queries/handlers (exposure-filtered list; `TABLE_NOT_FOUND`
  for unexposed or missing keys), repository methods over `sp_GetTableDefinitions`/`sp_GetTableDefinition`,
  definition/capability/column DTOs (JSON-value metadata, resolved operators), `DataTableOperators`
  defaults/resolution, validator and endpoints `GET /api/datatable` and
  `GET /api/datatable/{tableKey}/definition`; `ENDPOINT_INVENTORY.md` updated. RED: missing definition DTO
  types (`CS0246`); GREEN: focused `DataTableDefinitionTests` 8/8, full suite 233/233, Release build 0 errors
  (13 pre-existing warnings). Risk: none (additive definition endpoints behind the existing policy; no
  schema or auth change). Plain assess on the open slice (base `6154915`): medium/`under_budget`.
- **L17** — T4 implemented in `7765e4e`: `IGridDataProvider`/`IGridDataProviderRegistry` (scoped),
  `WeatherForecastGridDataProvider`, `DataTableQueryRequestDto`, definition-aware `DataTableQueryRules`,
  shape validator, new `POST /api/datatable/{tableKey}/data`, legacy data GET routed through the provider,
  `sp_WeatherForecast_GridData` with explicit columns/server-side whitelists and values read from JSON
  parameters, removal of `ITableExposurePolicy` and the old repository data method, `ENDPOINT_INVENTORY.md`
  updated. Risk: item 2 (new SQL query boundary and request validation guard).
- **L18** — T4 own verification: live SQL Server 2022 probes for `sp_WeatherForecast_GridData` passed
  (25 rows; default paging, sort, search, page 3, combined filters, between, before/after date, in
  strings/numbers, isEmpty/startsWith/notEquals, isToday/isThisMonth, multi-sort, unknown sort/filter
  ignored, no matches); full suite 250/250, Release build 0 errors (13 pre-existing warnings). Independent
  verifier found 2 blockers: null `sorting`/`filters` collections/elements produced 500/NRE, and valueless
  unary operators (`isToday`, `isThisMonth`, `isTrue`, `isFalse`) were rejected.
- **L19** — T4 correction `c6df08c` rejects null collections/entries as `INVALID_TABLE_REQUEST` (validator
  and rules) and treats the six value-less operators as valueless; added verifier probes
  `DataTableDataProbeTests` and `DataTableDataEndpointProbeTests` (21 tests). Focused probes 21/21, full
  suite 271/271, Release build 0 errors. Limited recheck resolved both blockers (S11/S14/S17 met in T4
  scope; 38 independent probes and live SQL probes passed) with no remaining T4 blockers. Verifier scratch
  directories removed. Advisories open: LIKE wildcard semantics for search/contains; date equality
  datetime2 precision vs DATETIME; `page=int.MaxValue` offset overflow; provider search hardcoded to
  `Summary` rather than reading `IsSearchable`; domain-validation 400s lack an `errors` map; zero-column
  definition answers 200 on the definition endpoint versus 404 on data endpoints; old `sp_GetTableData`
  remains until T12.
- **L20** — RDD for T4: plain assess over the open slice (base `6154915`) returned medium/`under_budget`;
  the parent raised it with `--escalate-item 2` (data provider SQL boundary/validation guard), giving
  `review_due: true` (`high_risk`). The first `review start` for the full open slice failed preflight with
  `lens_context_budget_exceeded` (no authority created). Reduced to the T4 slice only (base `83064f7`,
  lineage `review-c6e03a4bb5a38c2e`, 30 files / 1872 lines): the consent envelope was relayed and the owner
  chose "Skip this time" (`declined`, candidate-scoped); `review start` answered `action: declined` with no
  lineage or review record. T4 remains independently verified; the reviewed boundary did not advance.
- **L21** — T5 implemented in `436f18c`: GET/PUT/DELETE `/api/datatable/{tableKey}/preferences` scoped to
  the JWT user; envelope DTOs (`schemaVersion`, `revision` 0 and `preferences: null` when none,
  `updatedAt`), save request (`schemaVersion` 1, `expectedRevision`, `preferences`), definition-aware
  `DataTablePreferencesRules` (column keys, unique order, width bounds, pinned, density, pageSize, sorting),
  new `INVALID_PREFERENCES` validation error and `PREFERENCES_CONFLICT` (Conflict → 409, current revision in
  `detail` and via GET), repository methods over `sp_GetUserTablePreferences`/`sp_SaveUserTablePreferences`/
  `sp_DeleteUserTablePreferences`, legacy `/config` endpoints unchanged over the shared storage, and
  `ENDPOINT_INVENTORY.md` updated. Tests written after implementation (no separate RED run):
  `DataTablePreferencesTests` 28/28; full suite 299/299; Release build 0 errors. Risk: none (additive
  user-scoped endpoints behind the existing provider registry; no schema or auth change). Plain assess on the
  open slice (base `6154915`): medium/`under_budget`.
- **L22** — T6 implemented in `c4479c7` (+ shape-bounds fix `a4fc337`): personal view endpoints under
  `/api/datatable/{tableKey}/views`; user/table ownership guard (`VIEW_NOT_FOUND` 404),
  `VIEW_NAME_CONFLICT` 409, `VIEW_SHARING_NOT_SUPPORTED`/`INVALID_VIEW_CONFIGURATION` 400, single default
  endpoint, repository over the view procs, DTOs/config JSON, `ENDPOINT_INVENTORY.md`. Independent verifier:
  no blockers (S8/S16/S17 met; live SQL/HTTP/ownership probes); 47 durable probes committed in
  `DataTableViewDurableProbes.cs`; its search/filter/sort bound advisory fixed. Full suite 380/380, Release
  build 0 errors. Risk: item 2 (view ownership/permission guard). RDD: plain assess medium/`under_budget`;
  reduced T6 assess (base `e5d3674`) escalated high on item 2, consent relayed and owner chose "Skip this
  time" (declined, candidate-scoped; no record).
- **L23** — T7 implemented in `eb1e199`: export request DTO/response/status DTOs, errors
  (`EXPORT_NOT_SUPPORTED` 400, `EXPORT_NOT_FOUND` 404), handler translating legacy object filters
  (`contains` for string columns, `equals` otherwise, matching legacy `GET /data`) or S11 query shape plus
  `allFiltered`, definition/capability/provider checks, `DataTableQueryRules` validation, repository over
  `sp_CreateExportRequest`/`sp_GetExportRequest`/`sp_CompleteExportRequest` (no ad-hoc SQL), Hangfire
  `DataTableExportJob` (retries 0, concurrent guard, streams selected page or whole filtered set in
  `min(MaxPageSize,100)` pages to UTF-8 CSV, records `Processing`/`Completed`/`Failed`), `IExportJobQueue`
  + `HangfireExportJobQueue` + `DataTableExportOptions`, new owner-only
  `GET /api/datatable/exports/{requestId:guid}`, `ExportRequests` table columns
  `Search`/`SortingJson`/`Page`/`PageSize`/`AllFiltered` + `ISJSON` check, `ENDPOINT_INVENTORY.md` updated.
  Own checks: tests written alongside implementation (no separate RED run); full suite 399/399, Release
  build 0 errors, live SQL Server 2022 (3 modified scripts + create/get owner filter/payload/processing/
  completed/legacy defaults/check constraint probes) passed. Risk: item 2 (export owner-only permission guard
  and `AllowExport` capability enforcement). Plain RDD assess over open slice (base `6154915`):
  medium/`under_budget`, `review_due: false`; reviewed boundary did not advance, no review started.
- **L24** — T7 independent verifier found blocker B1: export accepted S11-invalid shape/size input (201-char
  search persisted truncated to 200 and exported wrong rows, 21 filters, 6 sorting, null sorting/filters)
  because no command shape validator/bounds were applied. Correction `5f39a1f` added presence tracking on
  `DataTableExportRequestDto` (`HasQueryShapeProperties`), `DataTableExportShapeRules`,
  `CreateDataTableExportCommandValidator` with S11-parity bounds/messages (Search ≤200, Sorting ≤5, Filters
  array non-null/≤20, non-null entries/ids/operators, Page/PageSize required >0 for query shape; legacy
  object filters preserved with ≤20 cap) plus handler defense-in-depth checks. Added handler, validator and
  host HTTP probes; full suite 405/405, Release build 0 errors. Limited verifier recheck: B1 resolved (all
  blocker HTTP cases 400 `errors` map with zero `ExportRequests` rows/CSV; valid new-shape selected page and
  `allFiltered`, plus valid legacy exports, still complete). Non-blocking observations: query shape now
  requires `page`/`pageSize` (stricter than `POST /data` defaults), and presence-based shape detection sends
  legacy filters plus explicit `allFiltered:false` to query-shape validation. Advisories open: seed
  `AllowExport=0` makes export 400 in a seeded DB until enabled; missing Hangfire client throws after
  inserting the Pending row; status `downloadUrl` is always null (no download route yet); failed job can
  leave a partial CSV; new `ExportRequests` columns assume fresh publish (no migration script).
- **L25** — T8 implemented in `b7b5d2d`: installed `@tanstack/react-table@^9.3.3` and
  `@tanstack/react-virtual@^3.15.4` (`package-lock.json` is gitignored in this repo); added the
  `src/components/data-grid/` tree with public types, REST adapter (`DataTableRestAdapter`/`GridApiError`
  using `API_BASE`, `useAuthStore` bearer token and `problemMessage`), hierarchical `gridQueryKeys`, all
  S23 query hooks (`useGridDefinition`, `useGridData` with `keepPreviousData`, `useGridPreferences`,
  `useSaveGridPreferences`, `useResetGridPreferences`, `useGridViews`, `useGridView`,
  `useCreateGridView`, `useUpdateGridView`, `useDeleteGridView`, `useSetDefaultGridView`), TanStack Table
  v9 feature set and engine wrappers (column mapping from definition only, sorting/filtering/pagination/
  selection helpers, internal `useGridTableEngine` with manual server-side state), `RendererRegistry`
  (built-ins `text`/`number`/`currency`/`date`/`datetime`/`boolean`/`status`/`enum`, unknown fallback to
  `text`, overrides, status metadata variants), and `useDataGrid` headless state (query reset rules,
  debounced search, visual constraints, selection, view application) plus `DataGridProvider`,
  `DataGridContext`, `DataGrid` declarative/low-level wiring. `persistence`, UI components and
  themes/locales are scaffolded for T9/T10. Own checks: tests written alongside implementation (no
  separate RED run); new tests cover adapter, query hooks/keys, engine, renderers and headless hook;
  `npm run test:run` 29/29 across 7 files, `npm run build` OK (Vite chunk-size advisory only),
  `npm run lint` clean. Risk: none (additive frontend core, no existing consumer changed). Plain RDD
  assess over open slice (base `6154915`): medium/`under_budget`, `review_due: false`; reviewed boundary
  did not advance.
- **L26** — T9 implemented in `06c121d`: added table components (`DataGridTable`, `DataGridHeader`,
  `DataGridBody`, `DataGridRow`, `DataGridCell`, `DataGridFooter`, internal table context) with TanStack
  v9 engine wiring, renderer-registry cells, `aria-sort`/keyboard-sort headers with indicators, density
  classes, selection column and row-action slot; toolbar (`DataGridToolbar`, `DataGridSearch`,
  `DataGridColumnMenu`, `DataGridDensityMenu`), filters (`DataGridFilters`, `DataGridFilterValueInput`,
  filter value parsing/formatting for text/number/date/select/boolean/`between`/`in`/valueless operators),
  pagination, selection summary, loading/empty/error states, and `DataGridLayout`; `DataGrid` now renders
  the default layout when no children are supplied. Headless hook exposes `refetch` and
  `setRowSelectionState`; engine accepts `rowIdResolver`; query hooks omit undefined `staleTime`/`retry` so
  client retry defaults apply. Own checks: tests written alongside implementation (no separate RED run);
  new tests cover table sorting/renderers/row actions, selection, search/column menu/density, filters,
  pagination, states and declarative error/empty/loading flows; `npm run test:run` 43/43 across 9 files,
  `npm run build` OK (Vite chunk-size advisory only), `npm run lint` clean. Column reorder/resize/pin UI,
  views UI, bulk actions and export UI remain T11. Risk: none (additive frontend components). Plain RDD
  assess over open slice (base `6154915`): medium/`under_budget`, `review_due: false`; reviewed boundary
  did not advance.
- **L27** — T10 implemented in `92f7d1e`: `persistence/` providers (`createLocalStorageProvider`,
  `createIndexedDbProvider` with `fake-indexeddb` as test-only devDependency), scoped keys
  `datagrid:v1:{userId}:{tableKey}:definition|preferences`, `GridDefinitionCache`/`GridPreferencesCache`,
  `GridRemotePersistenceProvider` over preferences/views endpoints, `reconcilePreferences` /
  `preferencesFromState` / `arePreferencesEqual`, `GridPersistenceManager` (local-first writes, 800 ms
  debounce, bounded retries, 409 `PREFERENCES_CONFLICT` revision refresh and retry, sync states
  `synced`/`pending`/`error`, BroadcastChannel propagation without loops), and `useGridPersistenceManager`
  integrated into `useDataGrid` (cache-first cached definition/preferences, remote reconciliation on
  `definitionVersion`/revision, preference writes on visual/sorting/page-size changes, pending sync resume
  and reset). Own checks: tests written alongside implementation (no separate RED run); new tests cover
  keys/providers/caches/reconciliation/remote delegation, sync manager debounce/retry/conflict/offline/
  broadcast/reload, and cache-first/reconciliation/local-write/failure integration; `npm run test:run`
  65/65 across 12 files, `npm run build` OK (Vite chunk-size advisory only), `npm run lint` clean. Risk:
  none (new versioned local cache; no existing persisted format or auth contract changed). Plain RDD
  assess over open slice (base `6154915`): medium/`under_budget`, `review_due: false`; reviewed boundary
  did not advance.
- **L28** — T11 implemented in `41cda1a`: `DataGridViewMenu` over view hooks (apply, save current
  configuration, rename, delete, set default, disabled share control), column menu reorder/pin actions,
  accessible keyboard/pointer `ColumnResizer` (`role=separator`, ArrowLeft/Right, pointer drag), 
  `DataGridBulkActions` with selected row ids, `DataGridExportMenu` + `useCreateGridExport`/
  `useGridExportStatus` (polling while Pending/Processing, current page/all filtered, status/error
  feedback), optional `virtualizeThreshold` in `DataGridTable`/`DataGridBody` using TanStack Virtual,
  and toolbar/layout wiring (`showViews`, `showExport`, `bulkActions`, `virtualizeThreshold`). Headless
  result now exposes `tableKey`/`adapter`; export status key added. Own checks: tests written alongside
  implementation (no separate RED run); new tests cover column reorder/pin, keyboard resize, bulk actions,
  views CRUD/apply/share-disabled, export requests/status, and virtualization threshold; `npm run
  test:run` 71/71 across 13 files, `npm run build` OK (Vite chunk-size advisory only), `npm run lint`
  clean. Risk: none (additive UI controls over existing validated endpoints). Plain RDD assess over open
  slice (base `6154915`): medium/`under_budget`, `review_due: false`; reviewed boundary did not advance.
- **L29** — T12 implemented in `505e78b`: `RendererRegistry.registerColumn` per-column overrides and
  `WeatherList` migrated to declarative `<DataGrid tableKey="WeatherForecasts">` with weather renderers
  (`Id`, `Date`, `TemperatureC`, `Summary`), stats from current grid page, PageHeader Create action, row
  Edit/Delete actions preserving dialogs/toasts, DataGrid toolbar/filters/pagination, and grid-data query
  invalidation from weather create/update/delete hooks. Removed legacy frontend `DataTable`,
  `DataTableToolbar`, `useDataTable`, `useDataTableConfig`, `src/hooks`, `src/services/dataTableApi.ts`;
  removed backend legacy `/api/datatable/{tableKey}`, `/config`, `GET /data` routes, legacy config/data
  handlers/DTOs/validators/repository methods, `sp_GetTableData` and legacy config procs, plus updated
  tests and `ENDPOINT_INVENTORY.md`; added weather renderer/WeatherList tests and Playwright grid
  scenarios (15 tests listed). Checks: `dotnet test` 381/381, `npm run test:run` 73/73 across 14 files,
  `npm run build` OK (Vite chunk-size advisory only), `npm run lint` clean; full Playwright run pending
  T13 environment gates. Risk: none (requested legacy retirement with migrated consumer; no unrequested
  shared-code break). Plain RDD assess over open slice (base `6154915`): medium/`under_budget`,
  `review_due: false`; reviewed boundary did not advance.
- **L30** — T13 implemented in `91469a2`: added `docs/datagrid.md` (backend overview, public API usage
  modes, renderers, persistence/sync, WeatherList example, known MVP limitations), updated `README.md`,
  `ARCHITECTURE.md`, `AGENTS.md`, `ROADMAP.md` (DataTable item 3 completed), and `TECHNICAL_DEBT.md`;
  set Playwright `workers: 1` to avoid per-IP rate-limit/database contention and fixed grid e2e fixtures
  (unique summary token, select filter value, form-scoped Sign In). Final gates observed:
  `dotnet build Arquitectura.Cli.slnf -c Release` 0 errors (pre-existing NU1903/xUnit1051 warnings),
  `dotnet test` 381/381, `npm run build` OK (Vite chunk-size advisory only), `npm run lint` clean,
  `npm run test:run` 73/73 across 14 files, and `npm run test:e2e` 15/15 with a fresh SQL Server 2022
  `ArquitecturaE2E` database and HTTPS Host (database dropped and containers restored to stopped state).
  Risk: none (documentation + test-runner stabilization). Plain RDD assess over open slice (base
  `6154915`): medium/`under_budget`, `review_due: false`; reviewed boundary did not advance. All T1–T13
  tasks are done.
- **L31** — Optional export advisories implemented after user request: seed enables `AllowExport` for
  `WeatherForecasts`; export status returns `downloadUrl` only for completed, non-expired requests;
  added `GET /api/datatable/exports/{requestId}/download` (owner-only, streams CSV from configured
  export directory through `ExportFileStorage` with path containment and file-name sanitization;
  409 `EXPORT_NOT_READY`, 404 `EXPORT_NOT_FOUND`); added idempotent migration
  `Arquitectura.Database/Migrations/20261221_ExportRequests_ExtendedColumns.sql`; frontend adapter
  `downloadExport` plus Download CSV button in `DataGridExportMenu`; updated `ENDPOINT_INVENTORY.md`
  and `docs/datagrid.md`. Checks: `dotnet build Arquitectura.Cli.slnf -c Release` 0 warnings/0 errors,
  `dotnet test` 386/386, `npm run build` OK, `npm run lint` clean, `npm run test:run` 74/74.
  Risk: item 2 (owner-only file download route with path containment) and item 3 (new public HTTP
  endpoint documented in `ENDPOINT_INVENTORY.md`).
- **L32** — Enabled .NET 11 runtime async (`<Features>runtime-async=on</Features>`) for every C#
  project in `Directory.Build.props`, per user request before merging to master. Checks:
  `dotnet build Arquitectura.Cli.slnf -c Release --no-incremental` 0 warnings/0 errors,
  `dotnet test` 386/386, compiled assemblies contain no `AsyncStateMachineAttribute` references.
  Risk: none (compiler/runtime execution model switch; no source behavior change).
- **L33** - Shared views delivered in branch `feat/shared-views` (see `odd/tasks/shared-views.md`):
  `DataTableViewDto` adds `isOwner`; list/read return owned plus shared views of the table with
  viewer-scoped `isOwner`/`isDefault`; update/delete/default remain owner-only (404 for non-owners);
  `POST`/`PUT` persist `isShared`; `VIEW_SHARING_NOT_SUPPORTED` retired; view stored procedures expose
  shared visibility and ownership while delete/default stay owner-scoped; views menu adds a working
  share checkbox and read-only state for non-owners. Requirement change recorded from user decision:
  "Solo lectura para quien no es dueño, el dueño las puede editar/borrar etc". Checks: Release build
  0 warnings/0 errors; backend 470/470; frontend 78/78, lint clean, build OK; live SQL Server probe of
  the updated procs passed (SQL_PROBE_OK). Risk: item 2 (shared view visibility and owner-only
  mutation guards).

- **L34** - Grouping and aggregation delivered in branch `feat/grid-grouping-aggregation` (see
  `odd/tasks/grid-grouping-aggregation.md`): optional `groupBy` on grid data requests validated against
  definition columns (`INVALID_GROUP_COLUMN`) with sorting limited to the grouped column; grouped
  `GET /data` returns one summary row per group with group value, `__count` and average `TemperatureC`
  (date/datetime grouped by day); `sp_WeatherForecast_GridData` accepts `@GroupBy`; views store optional
  `groupBy`; frontend exposes Group by selector, group rows with count badge, read-only group rows
  (no selection/actions), and `setGroupBy` state/query wiring. Verified: Release build 0 warnings/0 errors;
  backend 477/477; frontend 80/80 + lint clean + build OK; live SQL Server 2022 probe of `sp_WeatherForecast_GridData`
  passed (ungrouped rows, Summary groups Cool 2/15.00 Warm 1/30.00, pagination by group, Date day grouping,
  desc summary ordering, filtered grouping, TemperatureC grouping). Risk: none (additive optional request
  field and UI; no schema or auth change).