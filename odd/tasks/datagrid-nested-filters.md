# DataGrid nested filter groups

Objective: apply, save, and export a single bounded AND/OR filter expression.
Branch: `feat/datagrid-nested-filters` from `aece16e`; delivery: `ask-on-risk`; forecast: approximately 600–850 authored changed lines.
Runners: Release .NET build and test project, a disposable SQL Server 2022 probe, and frontend `test:run`, `lint`, and `build`.

## Specs

- **S1** — “Nested filter groups (AND/OR recursivo en contrato, builder, frontend y SQL).” Add an optional filter group to the existing query contract. Evaluate group operators recursively before grouping and paging. Keep legacy flat filters conjunctive; combine them and global search with the optional group using AND. Assumption: reject empty/malformed groups; bound depth and total rules to keep input and SQL work predictable.
- **S2** — “Grilla, vistas y CSV (Recommended)”. Both saved views and CSV export carry the same optional group used by the live grid. Existing saved views and export requests without a group still work.
- **S3** — “Podés aplicar, guardar y exportar el mismo filtro anidado.” Provide a keyboard-accessible builder, preserve the current flat editor, and send the same committed tree to grid data requests, view saves, and CSV export.

## Tasks

- T1 | S1–S2 | inline (shared contract and provider/persistence dependencies) | done | backend contract, SQL execution, view and export round-trip plus tests/docs | Risk: item 1 (new persisted filter shape) and item 3 (shared query contract) | commit `7200f99`.
- T2 | S3 | inline (depends on T1 wire contract) | done | frontend builder/integration plus tests/docs | Risk: item 3 (shared frontend query/view/export state) | commit `7200f99`.

## Log

### L1 — User request

> Siguiente

### L2 — User decision

> Grilla, vistas y CSV (Recommended)

The existing checkout contains separate uncommitted expandable-row work and `AGENTS.md` changes. Use this isolated worktree; do not stage or modify those changes. The view and export tables already store JSON in `NVARCHAR(MAX)`; favor additive JSON over a schema migration.

### L3 — Test-first and SQL evidence

- Backend RED: six focused data tests failed because the request silently discarded the group. After the query rules landed, three view/export tests exposed the missing round-trip and worker replay. The 240-test DataTable focused suite passed after implementation.
- SQL Server 2022 Docker engine was unavailable. The same procedure compiled and ran on isolated SQL Server 2025 LocalDB at database compatibility level 160. Probes passed for nested AND/OR with flat filters and search, pre-group and pre-page filtering, and legacy flat AND behavior; the scratch instance was stopped and removed. This is not a test of the actual 2022 engine.
- Frontend RED: the focused filter test could not find “Add filter group”. The first GREEN focused run passed 14 tests across the filter and advanced-control suites.
- Contract limits: four group levels, twenty groups, and twenty filter rules (flat plus nested).

### L4 — Candidate checks

- `dotnet build Arquitectura.Cli.slnf -c Release`: succeeded, zero warnings and errors.
- `dotnet test --project Arquitectura.Tests/Arquitectura.Tests.csproj -c Release --no-build`: 500/500 passed.
- `npm run lint`, `npm run build`, and `npm run test:run` from `Arquitectura.Client`: succeeded; tests 83/83. Build reported the bundle size advisory.

### L5 — Independent verification and native review

- Independent verifier verdicts: S1–S3 met, no blockers or change-scoped advisories. Backend DataTable probes 17/17 passed; frontend keyboard probes 2/2 passed. Its scratch root was removed.
- Reviewer probes are committed as `Arquitectura.Tests/Modules/VerifierNestedFilterProbes.cs` and `Arquitectura.Client/src/test/verifierNestedFiltersProbe.test.tsx`.
- Native review lineage `review-2e504b3ddbedefed` (risk, readability, reliability): approved and acknowledged (`gentle-ai.review-acknowledged/v1`, authority burned). Findings were informational only: SQL wire protocol constants/caps, mirrored UI limits, view-application group clearing, and untested client/SQL failure paths.
- Residual unverified check: live SQL Server 2022 execution of the updated procedure. LocalDB SQL Server 2025 at compatibility level 160 passed the same probes; Docker was unavailable.
- Work-unit commit: `7200f99` (reviewed candidate); this log update is docs-only.
