# DataGrid

The Arquitectura DataGrid is a backend-defined, composable React grid built on TanStack Table v9,
TanStack Virtual, TanStack Query and the existing shadcn/ui primitives. The backend `Modules.DataTable`
module owns table definitions, validation, data providers, preferences, views and export
requests; the frontend never adds columns the server did not send.

## Backend overview

- **Definitions**: `GET /api/datatable` and `GET /api/datatable/{tableKey}/definition` return active
  tables and column metadata (`allowedOperators`, `metadata`, capabilities, page size limits).
- **Grid data**: `POST /api/datatable/{tableKey}/data` validates the S11 request against the definition
  and delegates to the registered `IGridDataProvider` (`WeatherForecastGridDataProvider` is the first
  implementation). Provider SQL lives in explicit stored procedures such as
  `sp_WeatherForecast_GridData`; no client identifier is concatenated into SQL. Optional `groupBy` is
  an ordered list of up to three columns; one column returns a flat summary row per group, several
  columns return hierarchical group rows per level (`__level`, `__count`, provider-defined aggregates
  such as average `TemperatureC`; date columns group by calendar day). Top-level groups are paginated
  and include their descendant group rows; the toolbar lets users add, remove and reorder grouping
  levels, and the table expands or collapses child group rows. Leaf group rows can expand on
  demand to their underlying detail rows, fetched through the same grid data query with the group
  column values as `groupPath` (an array of up to three exact `{ id, value }` keys,
  with `groupBy: null`). A path is ANDed with search and existing filters without consuming their
  twenty-rule budget. It permits shared grouping columns regardless of their ordinary filter
  capabilities, distinguishes null from the empty string, and matches date groups by calendar day.
  Hidden group columns retain their preferences; the group label and expander appear in the first
  visible column. Detail rows are read-only, cached separately from regular pages (both are invalidated after
  mutations), capped at 500 per group, and not stored in views or exports. The table shows a
  recoverable detail error or an empty-group notice and virtualizes by default at 200 displayed rows. Grouped-row aggregates are configured
  per numeric column through `metadata.aggregate` (`avg`, `sum`, `min` or `max`; the
  `WeatherForecasts.TemperatureC` seed declares `avg`).
- **Preferences**: `GET|PUT|DELETE /api/datatable/{tableKey}/preferences` store a versioned JSON
  document with optimistic concurrency (`expectedRevision`, 409 `PREFERENCES_CONFLICT`).
- **Views**: CRUD and `PUT /views/{id}/default` under `/api/datatable/{tableKey}/views`. Views are
  visible to the owner or, when `isShared` is true, read-only to all authenticated users of the same
  table; only the owner can update, delete, set default or toggle sharing.
- **Export**: `POST /api/datatable/{tableKey}/export` creates an export request through stored
  procedures and queues a Hangfire job (`DataTableExportJob`) that streams the selected page or the
  whole filtered set of raw rows to CSV (default) or Excel (.xlsx). Both formats use the same
  query, registered columns in definition order, and quota/lease/recovery pipeline. Set `format: "xlsx"`
  in the request (otherwise CSV remains the default). Grouped summary rows and grouped-page pagination are not
  supported by export: the UI disables current-page export while grouped and explicitly labels the
  all-filtered action as ungrouped rows. Status checks retry failures twice and then pause; Retry
  export status resumes checking the same job without creating a new one. `GET /api/datatable/exports/{requestId}` returns owner-only status with a
  `downloadUrl` once completed; `GET /api/datatable/exports/{requestId}/download` streams the requested format for
  the owner. Writes and reads go through `IExportFileStorage`; the current implementation stores files
  under `DataTable:Export:OutputDirectory` (local filesystem). The `WeatherForecasts` seed enables
  `AllowExport`.
  - Excel uses SpreadCheetah 1.29.0 (MIT, no net11.0 dependencies) for a forward-only workbook
    with one `Data` sheet, bold headers and typed numbers, booleans and dates. Text is always an
    explicit string, including formula-like input and significant leading/trailing whitespace.
    Values beyond Excel's 15-digit numerical precision, offset-bearing timestamps, subsecond
    timestamps and pre-March-1900 dates are emitted as exact invariant text (ISO for dates) rather
    than rounded or coerced. Both formats retain 100,000 rows, 128 MiB and five-minute limits;
    Excel also caps logical input bytes, columns at 16,384 and text cells at 32,767 characters.
    Limit violations fail the export instead of truncating it. Downloads use the correct MIME and
    extension; expiry and abandoned-file cleanup apply to both formats.
  - The contextual export menu supports exact selected rows across server pages in both formats.
    A module declares a unique integer `rowIdKey` column with `metadata.selectedExportKey: true`,
    `filterable: true` and the `in` operator (WeatherForecasts uses Id). The client adds one
    typed flat ID IN rule to the existing query; it never replaces existing ID filters or flattens
    nested filter groups. Selection is bounded to 100 explicit safe-integer IDs and shares the normal
    server filter rule/depth/value budgets; unsupported providers, missing/invalid identities and
    exhausted budgets disable selected export with a reason. No client-side row index becomes
    a database identity. The all-matching selection uses the existing all-filtered query. Both
    selections are re-evaluated by the server, not a frozen data snapshot; same permissions,
    limits, grouping restrictions and job lifecycle apply. Changing criteria clears selection.
- **SQL**: all DataTable persistence uses stored procedures; see `ENDPOINT_INVENTORY.md` for the frozen
  HTTP contract and `odd/tasks/datagrid.md` for the complete adapted specification.

## Frontend structure

Everything public lives under `Arquitectura.Client/src/components/data-grid/` and is exported from
`@/components/data-grid` (no TanStack Table types are exposed):

| Folder | Responsibility |
|--------|----------------|
| `core/` | `DataGrid`, `DataGridProvider`, `DataGridContext`, `useDataGrid`, state types |
| `engine/` | TanStack v9 feature set and column/sorting/filtering/pagination/selection wrappers, internal `useGridTableEngine` |
| `components/` | table, toolbar, search, column menu, filters, pagination, selection, views, export, states, layout |
| `adapters/rest/` | `DataTableRestAdapter` with `API_BASE`, bearer token from `useAuthStore`, RFC 9457 `GridApiError` |
| `adapters/query/` | hierarchical `gridQueryKeys` |
| `hooks/` | `useGridDefinition`, `useGridData`, preferences, views and export hooks |
| `renderers/` | `RendererRegistry`, built-in renderers and default registry |
| `persistence/` | local/IndexedDB/remote providers, caches, reconciliation, sync manager, BroadcastChannel |
| `types/` | public DTO and state types |
| `utils/` | formatting, value access and debounce helpers |

## Usage modes

### Declarative

```tsx
import { DataGrid } from '@/components/data-grid'

export function ForecastsPage() {
  return <DataGrid tableKey="WeatherForecasts" />
}
```

`DataGrid` loads the definition, preferences and data through the hooks, renders the default
toolbar/filters/table/pagination layout and applies persistence and renderer defaults. Pass `children`
to compose your own layout inside the same `DataGridProvider` context.

### Composable

```tsx
import {
  DataGrid,
  DataGridFilters,
  DataGridPagination,
  DataGridTable,
  DataGridToolbar,
  useDataGridContext,
} from '@/components/data-grid'

function ForecastsTable() {
  const grid = useDataGridContext()
  return (
    <>
      <DataGridToolbar />
      <DataGridFilters />
      <DataGridTable
        actionsLabel="Actions"
        rowActions={(row) => <button onClick={() => edit(row)}>Edit</button>}
        emptyTitle="No forecasts found"
      />
      <DataGridPagination />
      <span>{grid.data?.totalCount ?? 0} rows</span>
    </>
  )
}

export function Page() {
  return (
    <DataGrid tableKey="WeatherForecasts">
      <ForecastsTable />
    </DataGrid>
  )
}
```

### Headless

```tsx
import { useDataGrid } from '@/components/data-grid'

const grid = useDataGrid({
  tableKey: 'WeatherForecasts',
  // or: definition, data, renderers, adapter, persistence
})

grid.query.page
grid.queryRequest // request sent to POST /data (debounced search included)
grid.setPage(2)
grid.setFilters([{ id: 'Summary', operator: 'contains', value: 'sun' }])
grid.applyView(view)
```

`useDataGrid` exposes query/visual/selection/view/sync state and setters:
`setPage`, `setPageSize`, `setSearch`, `setSorting`, `toggleSort`, `setFilters`, `addFilter`,
`updateFilter`, `removeFilter`, `clearFilters`, column visibility/order/size/pin setters,
`setDensity`, selection helpers, `applyView`, `refetch` and `resetPreferences`. Filter, search,
sorting and page-size changes reset the page to 1; search requests are debounced (250 ms by default).

## Nested filter groups

Use **Add filter group** to combine rules and subgroups with **Match all (AND)** or
**Match any (OR)**. A draft does not change the query until you apply it. Removing
the group keeps the flat filters; **Clear filters** clears both. Applying a group
returns to page one.

The grid evaluates the group with the existing column/operator rules before grouping
and pagination. Flat rules and global search are ANDed with the group. A group must
contain a rule or subgroup. The root counts as level one, with limits of four levels,
twenty groups and twenty rules total, including flat rules.

Saved views and CSV/XLSX exports keep the applied group. No group is sent for flat-only
queries. The SQL project must publish the updated grid procedure before deploying the
backend that sends grouped filters. Before rolling that deployment back, finish any
queued exports with nested groups; an older worker cannot read those requests.

## Expandable rows

Pass `getChildRows` to opt in when the supplied data already contains a hierarchy:

```tsx
type TeamRow = { Id: number; Name: string; children?: TeamRow[] }

const teams: TeamRow[] = [
  { Id: 1, Name: 'Engineering', children: [{ Id: 2, Name: 'Platform' }] },
]

<DataGrid definition={teamDefinition} data={teams} getChildRows={(row) => row.children} />
```

Use unique, stable IDs across the whole tree (`Id` by default, configurable via `rowIdKey`).
Branches start collapsed and can be toggled with a keyboard-accessible button in the first
visible column. Keep the data and accessor stable between renders when the hierarchy is unchanged.
Pagination, row counts, and selection apply to root rows; expanding a branch only reveals its
children on the current page. Expansion is not persisted in preferences or views. It does not
fetch data, change the HTTP contract, or apply to server-side grouped summaries.

## Renderers

`RendererRegistry` resolves semantic renderer ids from `column.renderer` to components and falls back to
`text` for unknown ids. Built-ins: `text`, `number`, `currency`, `date`, `datetime`, `boolean`,
`status`, `enum`. `status` reads `metadata.variants` (for example
`{"variants":{"active":"success"}}`); `enum` and select filters read `metadata.options`.

Override renderers globally or per column:

```tsx
import { createRendererRegistry } from '@/components/data-grid'
import type { GridRendererProps } from '@/components/data-grid'

function TemperatureRenderer({ value }: GridRendererProps) {
  return <span>{Number(value).toFixed(1)} °C</span>
}

const renderers = createRendererRegistry({ number: TemperatureRenderer })
  .registerColumn('TemperatureC', TemperatureRenderer)
  .registerColumn('Summary', ({ value }) => <strong>{String(value ?? '')}</strong>)
```

Renderers receive `{ value, row, column, context }`; metadata is data only and never executed.
Column-specific registrations take precedence over semantic renderer ids.

## Persistence and synchronization

Persistence is enabled by default when the user is authenticated and a table key is available; pass
`persistence={false}` to disable it or an options object to customize providers, debounce, retries or
the broadcast channel:

```tsx
<DataGrid
  tableKey="WeatherForecasts"
  persistence={{
    userId: 7,
    debounceMs: 800,
    maxRetries: 3,
    retryDelayMs: 300,
  }}
/>
```

- **Keys**: `datagrid:v1:{userId}:{tableKey}:definition` and
  `datagrid:v1:{userId}:{tableKey}:preferences`; tokens and credentials are never stored.
- **Session isolation**: the in-memory query client and authenticated grid adapter are bound to an auth
  session epoch (stable across token rotation). Login/logout replaces the query cache and cancels
  old requests; late responses and pending retries cannot use a later session. User-specific local
  preferences remain available when that account signs in again.
- **Providers**: `createLocalStorageProvider` is the default; `createIndexedDbProvider` is available
  for larger caches; `GridRemotePersistenceProvider` maps preferences and views to the REST adapter.
- **Cache-first load**: cached definition/preferences apply immediately while the remote definition and
  preferences load in the background; the definition cache is refreshed from the remote definition.
- **Reconciliation**: `reconcilePreferences` drops removed columns, adds new columns with defaults,
  clamps widths and page size, filters invalid sorting and normalizes column order without discarding
  the whole configuration.
- **Writes and sync**: preference changes update memory and local storage immediately, mark
  `sync.status = 'pending'`, and sync to the server after the debounce with bounded retries. A 409
  `PREFERENCES_CONFLICT` refreshes the revision and retries; failures surface `sync.status = 'error'`
  while local preferences keep working.
- **Cross-tab**: `BroadcastChannel` propagates preference changes between tabs without re-broadcasting
  received messages or loops.
- **Reset**: `grid.resetPreferences()` invalidates prior sync generations, waits for an already
  transmitted preference write to finish, then deletes remote and local preferences. A stale
  conflict, load or cache response cannot restart a pre-reset write.

## WeatherList example

`Arquitectura.Client/src/pages/WeatherList.tsx` is the first real consumer: it uses
`<DataGrid tableKey="WeatherForecasts">` with per-column weather renderers (`Id`, `Date`,
`TemperatureC`, `Summary`), computes stats from the current page, keeps create/edit/delete on the
existing weather endpoints and hooks, and invalidates the grid data query after weather mutations.

## Known limitations (MVP)

- Shared views are visible to all authenticated users of the same table; non-owners have read-only
  access and cannot set someone else's view as their default.
- Inline editing is not implemented. Tree rows are supported client-side through `getChildRows`
  (see Expandable rows). Grouping is server-side: up to three ordered grouping levels with
  hierarchical group rows, counts and provider-defined aggregates; top-level groups are paginated
  and child group rows expand/collapse client-side. Leaf group rows expand on demand to read-only
  detail rows fetched through the existing grid data query (up to 500 rows per group); views can
  store `groupBy`.
- Export files expire after one day and are written and read through `IExportFileStorage`; the current
  implementation is the local export directory (`DataTable:Export:OutputDirectory`), and incomplete
  files are removed when a job fails. A distributed object-storage provider can be added behind the
  same interface.
- Existing databases must apply the idempotent scripts in `Arquitectura.Database/Migrations`
  (`20261219_UserTablePreferences_ToJson`, `20261221_ExportRequests_ExtendedColumns`,
  `20261224_WeatherForecast_TemperatureC_AggregateMetadata`, `20261225_ExportRequests_DurableDispatch`,
  `20261226_ExportRequests_Format`, `20261226_WeatherForecast_SelectedExportIdentity`) before publishing the updated SQL project. Existing export rows
  default to CSV; deploy the additive format schema/procedures before the updated worker and finish
  queued XLSX requests before a rollback to a CSV-only worker.

## User-interface language

The application defaults to Spanish (`es-ES`). Shared UI and accessibility strings are defined in
`Arquitectura.Client/src/lib/uiText.ts`; known RFC 9457 errors are localized by stable codes in
`lib/problem.ts`. Use `t` for new interface text, and keep the labels of filter operators separate
from the operator IDs in query payloads. Date/number renderers use `Intl` with `es-ES` by default;
explicit locale arguments and currency codes still work. Do not translate row values, column IDs,
view names, query tokens or export data. Definition titles and option labels are backend metadata.
For existing development databases, apply `20261226_WeatherForecast_SpanishOptionLabels.sql` to
translate the shipped option labels while preserving their values and custom metadata. Arbitrary
user/provider text and technical diagnostic details remain in their original language. A future
multilingual implementation should resolve the UI catalogue and server metadata together.
