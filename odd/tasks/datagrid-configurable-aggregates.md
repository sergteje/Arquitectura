# DataGrid configurable column aggregates

Objective: configure grouped-row aggregates per column through definition metadata instead of the hardcoded TemperatureC average.
Branch: `feat/datagrid-configurable-aggregates` from `feat/datagrid-multi-level-grouping`; delivery: `ask-on-risk`; forecast: approximately 350–550 authored changed lines.
Runners: Release .NET build and test project, a disposable SQL Server LocalDB probe, and frontend `test:run`, `lint`, and `build`.

## Specs

- **S1 — User request (verbatim):** “Siguiente, si puedes mergear también mergea eh”. Next backlog follow-up: configurable aggregates per column.
- **S2 — Definition metadata:** numeric columns can declare `metadata.aggregate` as `avg`, `sum`, `min` or `max`. `WeatherForecasts.TemperatureC` seed declares `avg`; existing databases get an idempotent migration. The provider passes a validated aggregate plan to the stored procedure.
- **S3 — Grouped rows:** single-level and hierarchical grouped rows include each configured aggregate for non-grouped columns, keyed by column key. Grouped columns are not aggregated. When no aggregate plan is supplied (legacy direct procedure calls), TemperatureC average remains the default; an explicit empty plan yields no aggregates.
- **S4 — Compatibility and docs:** no HTTP shape or frontend rendering changes; grouped cells continue rendering aggregate values through the column renderer. Update `docs/datagrid.md`, `ROADMAP.md` and tests/probes.

## Tasks

- T1 | S1–S4 | inline | done | definition metadata seed/migration, provider aggregate plan and definition-aware interface, SQL procedure aggregates, tests/docs | Risk: item 1 (metadata migration for existing databases) and item 3 (internal provider interface and definition metadata) | commit `1931347`.

## Log

### L1 — User request

> Siguiente, si puedes mergear también mergea eh

### L2 — Scope assumptions

- Aggregate metadata is server-defined per column; clients do not choose aggregate functions.
- Supported aggregate functions: `avg`, `sum`, `min`, `max`; numeric data types only; unsupported entries are ignored.
- Legacy calls without `@AggregatesJson` keep the TemperatureC average default; provider calls always send the plan derived from the definition.

### L3 — Implementation and verification

- Backend: `GridAggregatePlan.Build` reads `metadata.aggregate` for numeric columns (`avg`, `sum`, `min`, `max`), `IGridDataProvider.ExecuteAsync` now receives the resolved definition, the handler and export job pass it, and `WeatherForecastGridDataProvider` sends `@AggregatesJson`.
- SQL: `sp_WeatherForecast_GridData` accepts `@AggregatesJson`; `NULL` keeps the legacy `TemperatureC` average, an explicit array builds whitelisted aggregate expressions, and grouped columns are excluded from aggregates in both single-level and multi-level paths.
- Metadata: `WeatherForecasts.TemperatureC` seed declares `{"aggregate":"avg"}` and the idempotent migration `20261224_WeatherForecast_TemperatureC_AggregateMetadata.sql` backfills existing databases; registered in `Arquitectura.Database.sqlproj`.
- Frontend: `GridColumnMetadata.aggregate` type only; no rendering change.
- Checks: Release build 0 warnings/0 errors; backend 525/525; frontend 86/86, lint and build clean. Live SQL Server LocalDB compatibility-160 probes passed: legacy default average, custom `sum`/`max`, explicit empty plan, multi-level aggregates, grouped-column exclusion, invalid function ignored.
- Risk: item 1 (metadata migration) and item 3 (internal provider interface and definition metadata). RDD assessment `gentle-ai.review-assessment/v1`: medium (`under_budget`), `review_due: false`; no native review started. PR #45.
