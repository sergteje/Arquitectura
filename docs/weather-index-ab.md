# Weather 10M index A/B (laboratory only)

Issue #300. This manual workflow publishes the unchanged application DACPAC to a fresh loopback SQL Server 2025 container and reuses the exact 10M deterministic fixture from #298. It creates a **disposable** candidate index only; no migration, stored procedure, runtime, or application dependency change.

- A1: existing clustered PK only; B: nonclustered (TemperatureC ASC, Id ASC) INCLUDE (Date, Summary, CreatedAt, UpdatedAt, CreatedBy, UpdatedBy, Version); A2: drop candidate, original PK again.
- Actual unmodified `dbo.sp_WeatherForecast_GridData` sort TemperatureC ascending plus stable Id, page 1000/size 20, and filter TemperatureC=0 sorted Id at the same page. One warm-up per phase/query; 3/6/3 timed serial repetitions. SQLCMD command deadline **15 s**; explicit SQL timeout outcome differs from the outer watchdog. Separate 25 s actual-plan and correctness diagnostic, excluded from timed distribution. No direct HTTP result claimed.
- Same data and query parameters; compare complete nine-field ordered row payload and separate expected total (10M / 400k), including actual rowversion; verify original counts before/after. Repeated phases bracket the index-build/cache effects; neither reset shared caches nor claim cold cache or production performance.
- Nearest-rank successful-sample wall-clock p50/p95 with explicit n and timeout count; for these small samples p95 is maximum and not an SLA. STATISTICS IO/TIME and actual XML distinguish scan, sort, spill and memory grant; separate total-count query remains part of the actual SP. Capture measured index size/build duration, same synthetic 10k-row insert x3 per phase with rollback, inserted time/log bytes. Generated Id/rowversion sequence advances on rollback; existing fixture rows remain unchanged.
- Single disposable runner; 2 CPUs and 6 GiB container limit, SQL memory cap4096 MB, DB caps from shared fixture, preflight disk/memory, bounded timeouts. Results artifact contains only synthetic data and SQL diagnostic outputs, provenance/counts and summarized metrics. Temporary branch proof trigger removed before merge. No production.

## Actual evidence

Pending exact proof. Do not infer the result from a hypothesized plan or the earlier #298 diagnostic.
