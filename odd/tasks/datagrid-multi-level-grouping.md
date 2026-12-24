# DataGrid hierarchical grouping

Objective: group the filtered grid by an ordered list of columns, returning group rows per level with expand/collapse of child groups.
Branch: `feat/datagrid-multi-level-grouping` from `feat/datagrid-nested-filters`; delivery: `ask-on-risk`; forecast: approximately 900–1200 authored changed lines.
Runners: Release .NET build and test project, a disposable SQL Server LocalDB probe, and frontend `test:run`, `lint`, and `build`.

## Specs

- **S1 — User request (verbatim):** “Las 3 opciones” → grouping follow-up selected; semantic decision (verbatim): “Jerárquico por niveles”. Group by an ordered list of up to three columns. Keep legacy single `groupBy` strings readable. Return top-level groups paginated with their descendant group rows in depth-first order; each group row carries `__level`, `__count`, grouped column values up to its level, and the provider aggregate (`TemperatureC` average unless it is a grouped column). Sorting in grouped mode is limited to grouped columns.
- **S2 — Compatibility:** single-column grouping keeps the existing flat summary-row behavior. Legacy view/export payloads with `groupBy` as a string remain valid. Views persist the ordered list; invalid, duplicate or too many group columns are rejected. Multi-level SQL evaluation stays parameterized with whitelisted columns.
- **S3 — Frontend:** toolbar exposes ordered grouping levels (add/remove/move). Multi-level group rows render with indentation, counts and expand/collapse controls; collapsed descendants are hidden without changing root pagination. Single-level grouping and ungrouped grids keep their current behavior. Views save and apply the ordered list.

## Tasks

- T1 | S1–S2 | inline (shared contract and SQL) | done | contract converter, validation, provider and stored procedure, tests/docs | Risk: item 1 (persisted view groupBy shape) and item 3 (shared grid contract) | commit `f673505`.
- T2 | S3 | inline (depends on T1 wire contract) | done | frontend state, group menu, hierarchical rows/expand-collapse, tests/docs | Risk: item 3 (shared frontend state/view contract) | commit `f673505`.

## Log

### L1 — User request and decision

> Las 3 opciones

> Jerárquico por niveles

### L2 — Scope assumptions

- Maximum three grouping levels.
- `groupBy` is an ordered JSON array in the new contract; a legacy string is accepted as a one-element list.
- Top-level groups are paginated with `page`/`pageSize`; each top-level group on the page includes its descendant group rows (depth-first). Expand/collapse is client-side over those rows.
- Leaf group rows remain summaries (count plus provider aggregate); raw detail rows are not returned by grouped mode.
- For multi-level grouping, group columns are ordered ascending unless a matching sorting entry requests descending.

### L3 — Implementation, verification and native review

- Backend: `GroupByJsonConverter` accepts legacy strings and ordered arrays; `DataTableLimits.MaxGroupBy = 3`; validation rejects unknown/duplicate/too many group columns and restricts sorting to grouped columns; views validate and persist the ordered list.
- SQL: `@GroupByJson` builds multi-level `UNION ALL` rollup rows with `__level`, `__count`, grouped column values and `TemperatureC` average unless grouped; top-level groups paginate through `#TopGroups` and include descendants depth-first; legacy single-column path remains.
- Frontend: `groupBy` is `string[]` in state/requests/views; toolbar adds/removes/moves levels; hierarchical group rows indent, show counts and expand/collapse child groups client-side; single-level and ungrouped behavior preserved.
- Checks: `dotnet build Arquitectura.Cli.slnf -c Release` 0 warnings/0 errors; backend 521/521; frontend 86/86, `npm run lint` clean, `npm run build` OK. Live LocalDB compatibility-160 probes passed multi-level rows, top-level pagination, descending date order, legacy single grouping and single JSON list.
- Native review lineage `review-ae10a56bed786ae2` (risk, readability, reliability): approved after bounded correction of R3-01 (`__level` numeric parsing and INT projection) and R3-02 (move-up available for second level); acknowledged (`authority: burned`). Informational advisories remain for future work.
