# Grid pagination validation (TD-010)

Run against a disposable, representative SQL Server database. Seed duplicate
TemperatureC/Summary values and at least 100,000 rows, then compare adjacent
pages sorted by a non-unique column. The union of page IDs must equal the
corresponding larger page, with no duplicate IDs (without concurrent writes).
Execute a request with Page=2147483647 and PageSize=100; it must return an
empty page rather than an arithmetic overflow.

Capture actual execution plans, SET STATISTICS IO/TIME, returned row counts,
and elapsed time for one-, two-, and three-level grouping with both selective
and non-selective filters. Use the same dataset and parameters before and
after changes. Record the results before changing the grouped response shape.

The tie-breaker does not provide snapshot isolation across requests. The
multi-level grouping materialization and response-size bound remain to be
implemented and benchmarked.
