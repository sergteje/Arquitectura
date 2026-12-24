# DataGrid hierarchical grouping

Objective: group the filtered grid by an ordered list of columns, returning group rows per level with expand/collapse of child groups.
Branch: `feat/datagrid-multi-level-grouping` from `feat/datagrid-nested-filters`; delivery: `ask-on-risk`; forecast: approximately 900–1200 authored changed lines.
Runners: Release .NET build and test project, a disposable SQL Server LocalDB probe, and frontend `test:run`, `lint`, and `build`.

## Specs

- **S1 — User request (verbatim):** “Las 3 opciones” → grouping follow-up selected; semantic decision (verbatim): “Jerárquico por niveles”. Group by an ordered list of up to three columns. Keep legacy single `groupBy` strings readable. Return top-level groups paginated with their descendant group rows in depth-first order; each group row carries `__level`, `__count`, grouped column values up to its level, and the provider aggregate (`TemperatureC` average unless it is a grouped column). Sorting in grouped mode is limited to grouped columns.
- **S2 — Compatibility:** single-column grouping keeps the existing flat summary-row behavior. Legacy view/export payloads with `groupBy` as a string remain valid. Views persist the ordered list; invalid, duplicate or too many group columns are rejected. Multi-level SQL evaluation stays parameterized with whitelisted columns.
- **S3 — Frontend:** toolbar exposes ordered grouping levels (add/remove/move). Multi-level group rows render with indentation, counts and expand/collapse controls; collapsed descendants are hidden without changing root pagination. Single-level grouping and ungrouped grids keep their current behavior. Views save and apply the ordered list.

## Tasks

- T1 | S1–S2 | inline (shared contract and SQL) | in progress | contract converter, validation, provider and stored procedure, tests/docs | Risk: item 1 (persisted view groupBy shape) and item 3 (shared grid contract).
- T2 | S3 | inline (depends on T1 wire contract) | pending | frontend state, group menu, hierarchical rows/expand-collapse, tests/docs | Risk: item 3 (shared frontend state/view contract).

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
