# Weather 10M index A/B (laboratory only)

Issue #300. This manual workflow publishes the unchanged application DACPAC to a fresh loopback SQL Server 2025 container and reuses the exact 10M deterministic fixture from #298. It creates a **disposable** candidate index only; no migration, stored procedure, runtime, or application dependency change.

- A1: existing clustered PK only; B: manually selected nonclustered (TemperatureC ASC, Id ASC), either `cover` INCLUDE (Date, Summary, CreatedAt, UpdatedAt, CreatedBy, UpdatedBy, Version) or `narrow` with no includes. A2: drop candidate, original PK again.
- Actual unmodified `dbo.sp_WeatherForecast_GridData` sort TemperatureC ascending plus stable Id, page 1000/size 20, and filter TemperatureC=0 sorted Id at the same page. One warm-up per phase/query; 3/6/3 timed serial repetitions. SQLCMD command deadline **15 s**; explicit SQL timeout outcome differs from the outer watchdog. Separate 25 s actual-plan and correctness diagnostic, excluded from timed distribution. No direct HTTP result claimed.
- Same data and query parameters; compare complete nine-field ordered row payload and separate expected total (10M / 400k), including actual rowversion; verify original counts before/after. Repeated phases bracket the index-build/cache effects; neither reset shared caches nor claim cold cache or production performance.
- Nearest-rank successful-sample wall-clock p50/p95 with explicit n and timeout count; for these small samples p95 is maximum and not an SLA. STATISTICS IO/TIME and actual XML distinguish scan, sort, spill and memory grant; separate total-count query remains part of the actual SP. Capture measured index size/build duration, same synthetic 10k-row insert x3 per phase with rollback, inserted time/log bytes. Generated Id/rowversion sequence advances on rollback; existing fixture rows remain unchanged.
- Single disposable runner; 2 CPUs and 6 GiB container limit, SQL memory cap4096 MB, DB caps from shared fixture, preflight disk/memory, bounded timeouts. Results artifact contains only synthetic data and SQL diagnostic outputs, provenance/counts and summarized metrics. Temporary branch proof trigger removed before merge. No production.

## Actual evidence

Proof [run 52098926074](https://github.com/sergteje/Arquitectura/actions/runs/52098926074), exact branch commit `284282aa1fc7a618bff35c84f8d79e3a38b9b2f5` (temporary feature-only trigger, otherwise same executable harness), both jobs successful. Result ZIP [17971204968](https://github.com/sergteje/Arquitectura/actions/runs/52098926074/artifacts/17971204968), 107,397 bytes, SHA-256 `21968a705951448deb516ba1791e5dc7a04e0d928f27f7818e2f4f8ea8cb25ee`, downloaded and ZIP CRC verified. SQL Server 2025 CU11-GDR 17.0.5075.4, image `sha256:8b39805405ae65bd6342cc9e848ee8fe33f7af819b85899654610c368ebfb901`; 4-core runner (SQL container 2 CPU/6 GiB), 14,464,564 KiB available RAM and 87,870,728 KiB available disk before fixture, 86,338,140 KiB after. Fixture seeded in 17,037 ms, exact 10M rows/400k zero-temperature/100k null-summary. Original Id range 1..10M before/after and identical full result hashes across all phases. All timed SQLCMD commands succeeded within 15 s, 0 SQL timeouts; no failed/watchdog outcomes. Separate actual XML diagnostics run with 25 s deadline and do not enter timed summaries.

| Phase | Sort n | Sort p50/p95 wall ms | Filter n | Filter p50/p95 wall ms |
|---|---:|---:|---:|---:|
| A1 original PK | 3 | 7,969 / 8,783 | 3 | 636 / 655 |
| B covering index | 6 | 393 / 412 | 6 | 149 / 631 |
| A2 dropped index | 3 | 8,020 / 8,189 | 3 | 678 / 689 |

Nearest rank p95 is maximum at these small n; all samples include SQLCMD client/procedure overhead and separate total-count query. No statistical claim, cold-cache, concurrency or HTTP SLA. Sorted latency improved about 20.3x versus A1 and returned to baseline when the candidate was dropped.

### Actual plan result (separate diagnostic sample per phase and query)

| Statement | A1 PK | B covered | A2 PK restored |
|---|---|---|---|
| Sorted page rows read / logical reads | 10,000,000 / 109,250 | 20,000 / 209 | 10,000,000 / 109,244 |
| Sorted page elapsed / CPU (ms) | 7,735 / 28,852 | 3 / 3 | 7,880 / 28,743 |
| Unfiltered COUNT rows / reads / elapsed ms | 10M / 110,452 / 274 | 10M / 105,867 / 253 | 10M / 110,462 / 280 |
| Filtered page rows read / reads / elapsed ms | 500k / 5,459 / 44 | 20k / 209 / 3 | 500k / 5,459 / 44 |
| Filtered COUNT rows read / reads / elapsed ms | 10M / 110,452 / 452 | 400k / 3,969 / 32 | 10M / 110,462 / 492 |

XML actual operator counters (logical reads from operator runtime, STATISTICS IO agrees modulo small extra reads). A1/A2 sorted page: clustered PK scan and actual Sort spill level 1, 4 spilled threads, tempdb writes and reads 105,949 / 105,970 respectively (raw XML counters, not bytes or stall time). A1 grant 631,048 KiB, used 631,040 KiB; A2 grant 630,216 KiB, used 630,208 KiB; both desired 10,887,392 KiB and DOP4. B sorted page: ordered nonclustered **Index Scan** (not seek), DOP1, no Sort operator, spill or memory grant, fetching only first 20k keys to return page1000. B filtered page and filtered COUNT use Index Seek, DOP1; no spill/grant. Unfiltered COUNT remains a full 10M index scan; this now dominates the command. Do not extrapolate cumulative spill counters to host disk characteristics.

### Build/storage/write tradeoff

- Covering index build 17,334 ms, 839,880 KiB used (~820 MiB) vs clustered PK 870,800 KiB (~850 MiB) at B start: ~96.5% extra index storage for this narrow synthetic data, potentially different for actual text/population. The candidate includes all non-key projected columns, not unrelated data. Dropping index removes it, but SQL allocated MDF stays larger; A2 still has original PK only.
- Same 10,000-row rollback-only insert each run (system-generated Id/Version naturally advance). Actual insert duration/log bytes used in the transaction, not rollback or whole request. Three samples each:

| Phase | Insert ms samples | Transaction log bytes samples | Median ms / bytes |
|---|---|---|---|
| A1 | 28.513, 28.544, 32.587 | 2,082,700; 2,076,648; 2,082,696 | 28.544 / 2,082,696 |
| B | 69.231, 65.172, 61.114 | 4,452,480; 4,111,428; 4,111,636 | 65.172 / 4,111,636 |
| A2 | 36.659, 32.605, 32.606 | 2,076,652; 2,076,648; 2,076,648 | 32.606 / 2,076,648 |

B therefore took ~2.0–2.28x insert time and ~97–98% more transaction log bytes in these small synthetic samples. No durable sample mutation, confirmed counts/Id range and full ordered result payloads (including rowversion and total) throughout. The synthetic rows/COUNT and both result digests are recorded in the verified ZIP.

### Decision

The covering candidate solves the observed sort spill and makes the precise deep-page query dramatically faster. A/B/A reversibility and the actual plans support causation for this fixture. Do **not** indiscriminately add a nearly duplicate wide index to every ERP table; write cost and storage are real. Before choosing a durable schema, a narrow (TemperatureC,Id)-only candidate versus this cover is a useful next controlled experiment: it may reduce storage/count effort with late row lookups, but actual plan and write cost must decide. The unfiltered exact COUNT and scan are now the bottleneck; no semantic paging/count rewrite is justified by this proof alone. A durable index/migration and representative HTTP/k6 or mixed-write verification would need a separate decision and experiment. This PR only preserves the reusable **manual laboratory** with measured evidence; no persistent schema change.


## Narrow candidate separately paired proof

Pending exact proof. Fresh deterministic fixture and A1/Bn/A2 baseline; do not directly pool times from two runners. Same command deadlines, queries, sample counts, correctness, insert/rollback and diagnostics. No further speculative variants.
