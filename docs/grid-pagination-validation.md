# Grid pagination validation (TD-010)

See [Grouped grid performance](grid-benchmark.md) for limits and the automated benchmark procedure.

The benchmark covers 100,000 and 250,000 rows. It exercises adjacent pages on tied sort values, a deep offset, Page=2147483647 and PageSize=100, and validates grouped output with filtered NULL keys. The multi-level query caps materialized input at 100,000 rows and output at 10,000; the test suite checks a request that stays inside both limits and rejects oversized input or output. The workflow retains actual SQL plans, IO/TIME, and test reports, rather than relying on estimated execution times.

The Id tie-breaker is for deterministic ordering on static data, not snapshot isolation across requests.
