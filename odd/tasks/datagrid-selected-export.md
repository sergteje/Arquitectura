# DataGrid selected exports

Issue: #141.

## Objective
Provide CSV/XLSX exports from the contextual selection toolbar without changing the owner-scoped
export API or duplicating queue, renderer, download or status logic.

## Acceptance
- Explicit selected IDs across pages: unique integer identity declared by the remote definition,
  filterable with `in`; no fallback row indices or client-side data export.
- Append one normal typed ID IN rule with at most 100 IDs, preserve every existing flat/nested
  condition, and respect all server filter budgets. Disable on unsupported/malformed/stale
  or grouped selections; never truncate or silently use current-page/all-filtered instead.
- All-matching selection re-evaluates the normal query at execution time.
- One export component remains mounted while moving into/out of the contextual toolbar.
- Weather Id opt-in seed and idempotent additive metadata migration preserve existing metadata and
  increment the definition version only when needed.
- Tests: pure request construction/negative cases, remote UI selection and job-status retention,
  normal backend validation, isolated SQL migration, live two-page actual CSV/XLSX downloads.

## Deployment
Development and CI only; publish/apply the metadata migration before enabling the frontend. A
definition without the explicit key continues to allow ordinary page/all-filtered exports only.
