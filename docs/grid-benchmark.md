# Grouped grid performance

The multi-level query pages top-level group keys before aggregating descendants, preserving the total number of top groups, null matching, sort order and filter predicates. It limits a returned multi-level page to 10,000 rows, rejecting oversized results rather than silently truncating them. The API reports GRID_GROUP_LIMIT_EXCEEDED (validation); clients can narrow filters or reduce the top-level page size. This is a result/materialization bound, not a guarantee of query runtime or SQL memory: distinct top-level groups and aggregate operators still depend on the input cardinality.

The Grid benchmark workflow deploys a disposable SQL Server schema, inserts 20,000 deterministic synthetic rows, checks tied sorting and grouped pagination, then captures actual plans, logical reads, CPU and elapsed time. SQL plans include memory grants and actual row counts. Download the grid-benchmark-results artifact for measurements; do not infer production latency from hosted CI timings. Re-run with larger datasets and production-representative indexes before setting SLOs.

Exports still paginate without a cross-page snapshot. A concurrent change can affect rows across pages; stable pagination is guaranteed for unchanged data only. Snapshot strategy and per-export quotas are separate remaining work.
