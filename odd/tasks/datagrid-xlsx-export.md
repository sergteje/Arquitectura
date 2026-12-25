# DataGrid Excel export

Issue: #137.

## Objective
Add .xlsx using SpreadCheetah 1.29.0 (MIT, net11.0 implementation, no transitive dependencies).
Retain the existing CSV format and compatibility defaults. No duplicate data query, job or storage pipeline.

## Acceptance
- Optional request format is exact `csv` or `xlsx`; omitted format and existing SQL records default to CSV.
- SQL procedures preserve the format across dispatch, worker retries and owner-scoped status/download.
- Shared paging/filtering, definition columns, row/file-size limits, leases and atomic publication.
- Forward-only workbook with typed safe numbers, boolean/date cells, exact textual fallback for values
  outside Excel's precision, and explicit strings rather than formulas. Reject over-limit cells or files.
- Correct Excel MIME and filename, grouped-page guard and ungrouped all-filtered semantics.
- Tests: workbook XML from actual worker, bounded rows/cells, owner/expiry and retry regression,
  SQL durable dispatch and React/browser download flows. Regenerate the executable lockfiles according
  to docs/nuget-locks.md.

## Deployment and rollback
Development/CI only. Publish the additive SQL format column and updated stored procedures before the
worker. Existing rows default to CSV. Do not start a CSV-only worker on queued XLSX intents; finish
those first if rolling back. Export expiry applies to both formats.
