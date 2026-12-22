# Grid grouping and aggregation

Objective: add a first bounded grouping and aggregation slice to the server-driven DataGrid.
Branch: feat/grid-grouping-aggregation
Delivery strategy: ask-on-risk
Test runner: `dotnet test Arquitectura.Tests/Arquitectura.Tests.csproj -c Release`; frontend `npm run test:run` in `Arquitectura.Client`

## Specs

### S1 - Scope decision

User request (verbatim): "Adelante"

Context: continuation of the DataGrid MVP placeholder backlog; this slice addresses the first listed
item, grouping and aggregation.

Assumptions (bounded MVP):
- Grouping is server-side over the filtered result set (not just the current page), by one column at a time.
- Grouped mode returns one summary row per group: the group column value, the group row count under
  reserved key `__count`, and provider-defined numeric aggregates keyed by their column key. For
  `WeatherForecasts`, `TemperatureC` aggregates as the group average when it is not the grouped column;
  date/datetime group columns group by calendar day.
- Grouped mode paginates groups with the existing `page`/`pageSize` fields; `totalCount` is the number
  of groups. Sorting in grouped mode is limited to the grouped column; changing grouping resets page
  to 1 and clears sorting. Child expansion/tree rows remain out of scope for this slice.

### S2 - Backend request, validation and errors

- `DataTableQueryRequestDto` adds optional `GroupBy` (column key; null/blank means ungrouped).
- `DataTableQueryRules` validates `GroupBy` against the definition columns and rejects unknown keys
  with a new generated error `INVALID_GROUP_COLUMN` (Validation, 400).
- When `GroupBy` is set, sorting entries are allowed only for the grouped column (otherwise
  `INVALID_SORT_COLUMN`); filters and search still apply before grouping.
- `WeatherForecastGridDataProvider` passes `GroupBy` to `sp_WeatherForecast_GridData`.
- `sp_WeatherForecast_GridData` accepts `@GroupBy`, validates it against a server-side whitelist,
  returns grouped rows (group key, `__count`, average `TemperatureC` unless grouped by it), paginates
  groups, returns group count as `TotalCount`, and keeps the ungrouped path unchanged.
- Views persist optional `groupBy` in their configuration; view validation rejects unknown columns.

### S3 - Frontend state, toolbar and rendering

- `GridQueryRequest`, `GridQueryState`, `toGridQueryRequest` and `useDataGrid` expose `groupBy` and
  `setGroupBy`; changing grouping resets page and clears sorting; view configuration builds/applies
  `groupBy`; preferences shape is unchanged.
- `DataGridToolbar` includes a "Group by" select listing definition columns plus "None"; sorting
  headers are disabled for non-group columns while grouped.
- Grouped rows render distinctively: the group column shows its value plus the group count
  (`__count`), numeric aggregate cells render through their normal column renderers, selection and
  row actions are hidden in grouped mode, and pagination/total counts reflect groups.

### S4 - Docs and tests

- Backend tests cover group validation, sorting restriction, provider parameter forwarding, SQL model
  contract and view configuration; SQL procedures are probed live on SQL Server.
- Frontend tests cover `setGroupBy` state/request/views, toolbar selection, grouped row rendering and
  read-only group rows.
- `ENDPOINT_INVENTORY.md`, `docs/datagrid.md` and `ROADMAP.md` are updated.

## Tasks

| ID | Spec | Route | Status | Commit |
| --- | --- | --- | --- | --- |
| T1 | S1-S2, S4 (backend contracts, validation, SQL, provider, tests) | inline | done | `aa38c09` |
| T2 | S3-S4 (frontend state, toolbar, rendering, tests) | inline | done | `28bb251` |
| T3 | S4 (docs and roadmap) | inline | done | docs commit on `feat/grid-grouping-aggregation` |

## Log

### L1 - user request (2026-12-22)

> Adelante

Context: after reporting the shared views delivery and listing the remaining DataGrid placeholders
(grouping/aggregation, inline editing, tree/expandable rows, nested filter groups, distributed export
storage), the user authorized continuing with the next backlog item (grouping/aggregation).

### L2 - implementation and verification (2026-12-22)

- Backend: `GroupBy` on `DataTableQueryRequestDto`; `INVALID_GROUP_COLUMN` validation; grouped sorting
  restricted to the grouped column; `sp_WeatherForecast_GridData` `@GroupBy` branch with group count,
  average `TemperatureC` and calendar-day grouping for date columns; provider forwarding; view
  configuration `groupBy` validation and group-sort restriction; tests updated.
- Frontend: `GridQueryRequest`/`GridQueryState` `groupBy`, `setGroupBy` resetting page/sorting,
  group-only sorting guard, Group by toolbar selector, group-row rendering with count badge and
  read-only rows (no selection/actions), view configuration build/apply, tests updated.
- Docs: `ENDPOINT_INVENTORY.md`, `docs/datagrid.md`, `ROADMAP.md`, `odd/tasks/datagrid.md` updated.
- Checks: `dotnet build Arquitectura.Cli.slnf -c Release` 0 warnings/0 errors; backend 477/477;
  frontend 80/80, `npm run lint` clean, `npm run build` OK; live SQL Server 2022 probe of
  `sp_WeatherForecast_GridData` passed (ungrouped rows, Summary groups Cool 2/15.00 and Warm 1/30.00,
  group pagination, Date day grouping, descending group order, filtered grouping, TemperatureC
  grouping); scratch DB dropped and container stopped.
- Risk: none (additive optional request field and UI; no schema, auth or stored-data change).
