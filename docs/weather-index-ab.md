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

### Covering candidate interim decision

The covering candidate solves the observed sort spill and makes the precise deep-page query dramatically faster. A/B/A reversibility and the actual plans support causation for this fixture. Do **not** indiscriminately add a nearly duplicate wide index to every ERP table; write cost and storage are real. Before choosing a durable schema, a narrow (TemperatureC,Id)-only candidate versus this cover is a useful next controlled experiment: it may reduce storage/count effort with late row lookups, but actual plan and write cost must decide. The unfiltered exact COUNT and scan are now the bottleneck; no semantic paging/count rewrite is justified by this proof alone. A durable index/migration and representative HTTP/k6 or mixed-write verification would need a separate decision and experiment. The following separately paired narrow candidate tests this hypothesis.


## Narrow candidate separately paired proof

Proof [run 52099961122](https://github.com/sergteje/Arquitectura/actions/runs/52099961122), exact branch commit `f787a945b29c9410ec01a433e43e74b319937830` (temporary feature-only trigger selecting narrow; final manual input selects same code). Both jobs green. Result ZIP [17972711984](https://github.com/sergteje/Arquitectura/actions/runs/52099961122/artifacts/17972711984), 107,290 bytes, SHA-256 `e2f3f1a168f4511764f59e56b5bb5c82970b4a49962a37b04cc1b77dc24b7d8a`, downloaded and ZIP CRC verified. Same SQL image/version/resource caps, separate 4-core runner (14,440,996 KiB available RAM, 87,895,564 KiB available disk before fixture, 86,337,984 KiB after). Fresh deterministic fixture 20,671 ms, exact row/zero/null counts and min/max Id unchanged. Within this run both nine-field ordered result hashes including version and count equal through A/B/A; different fresh fixture timestamps/versions are not pooled with cover. SQL command deadline15s, zero measured SQL command timeouts/watchdog failures.

| Phase | Sort n | Sort p50/p95 wall ms | Filter n | Filter p50/p95 wall ms |
|---|---:|---:|---:|---:|
| A1 original PK | 3 | 10,102 / 10,789 | 3 | 692 / 693 |
| B narrow key only | 6 | 329 / 380 | 6 | 209 / 211 |
| A2 dropped index | 3 | 9,995 / 10,497 | 3 | 714 / 1,221 |

Nearest-rank p95 is maximum with these small n. Full SP wall duration improved about 30.7x relative to this run's A1, returned to baseline when dropped. Different runner/cache/fixture from covering proof; **do not claim narrower is faster than covering based on cross-run times**.

### Narrow actual plan (separate 25 s diagnostic, not timed samples)

| Statement | A1 PK | B narrow | A2 PK restored |
|---|---|---|---|
| Sorted page rows read / logical reads | 10M / 109,202 | 20k keys / 45 + 20k PK lookups / 57,482; STAT IO total61,304 | 10M / 109,212 |
| Sorted page elapsed / CPU (ms) | 9,546 / 36,309 | 33 / 33 | 9,551 / 36,502 |
| Unfiltered COUNT rows / reads / elapsed ms | 10M / 110,452 / 295 | 10M / 17,485 / 183 | 10M / 110,462 / 301 |
| Filtered page rows read / reads / elapsed ms | 500k / 5,459 / 45 | 500k / 5,459 / 45 | 500k / 5,459 / 44 |
| Filtered COUNT rows read / reads / elapsed ms | 10M / 110,452 / 501 | 400k / 697 / 33 | 10M / 110,462 / 501 |

A1/A2 actual clustered scan, Sort spill level1/4 spilled threads, tempdb writes and reads105,974/105,966 respectively (raw XML counters), grants631,184/630,360 KiB. B sorted page uses ordered narrow index scan forward and nested-loops clustered Key Lookup **20,000 times before OFFSET/FETCH return of 20 rows**, DOP1, no Sort/spill/memory grant. No assertion that only 20 rows are looked up; at much deeper offsets or with colder buffers this may matter. Unfiltered COUNT scans all 10M through narrow index with fewer reads. Filtered page optimizer still chooses original PK scan; filtered COUNT uses narrow index seek/stream aggregate, dramatically fewer actual logical reads. This is measured, not an assumption that all filters seek.

### Narrow build/storage/write tradeoff

- Narrow build 8,380 ms, 138,744 KiB used (~135.5 MiB) vs clustered 870,800 KiB (~850 MiB): ~15.9% extra. Cover was 839,880 KiB (~820 MiB) in separate proof, so narrow observed index footprint ~83.5% smaller; this is a physical structure/storage comparison, not a pooled latency comparison.
- Same 10,000 synthetic rollback insert x3 per phase. Generated Id/rowversion sequence advances on rollback, original rows and result payloads unchanged.

| Phase | Insert ms samples | Transaction log bytes samples | Median ms / bytes |
|---|---|---|---|
| A1 | 36.710, 36.720, 40.778 | 2,082,700; 2,076,648; 2,082,696 | 36.720 / 2,082,696 |
| B | 81.595, 61.048, 61.167 | 3,345,948; 3,036,648; 3,036,648 | 61.167 / 3,036,648 |
| A2 | 40.760, 36.663, 36.698 | 2,076,652; 2,076,648; 2,076,648 | 36.698 / 2,076,648 |

Narrow median roughly 1.67x insert time and ~46% additional transaction log bytes vs paired original PK, compared to covering's ~2.0–2.28x and ~97–98% in its own run. This remains a cost, not a zero-overhead recommendation.

## Recommendation

For this demonstrated access pattern choose **narrow (TemperatureC,Id) only** as the candidate for a separate durable-schema decision. Both designs eliminated actual sort spills; the narrow index solves the observed deep page and exact count much more economically in storage/log, without carrying every projected column. Keep existing stable sort and exact count contract. COUNT still reads 10M (now narrower and dominates sorted command); no change to the procedure is required by this evidence. The 20k lookup amplification and filter page PK scan are real, so different offsets, population distributions, cold buffers and real mixed HTTP throughput would need separate measurement. Do not add a broad covering index or speculative includes. No durable DDL/migration in this PR, no production or HTTP performance claim; preserve manual-only lab and both verified independent proof artifacts.


## Follow-up #309 — durable narrow index and adopted-schema verification

Separate decision: Sergio approved the narrow (TemperatureC,Id) index in the Arquitectura schema. One nonclustered index in the existing SQL-project-registered WeatherForecasts table file, no INCLUDE, stored procedure or API changes. DACPAC publishes this declarative object for fresh/upgrade databases. Ordinary Integration checks the same pre-publish Weather sentinel date, temperature, summary, identity and rowversion after upgrade, and exact index keys/order/no INCLUDE after both first and idempotent republish. Existing Weather CAS/auth/scoped grid/tenant regressions remain independent required gates. No production deployment.

To keep #300's manual lab useful after schema adoption, its disposable-container guard now asserts the exactly deployed narrow index and clustered PK before any change. Choosing `cover` or `narrow` removes only that named index from the disposable copy, runs original A/B/A, then restores the durable index and validates the exact shape/count. Choosing `adopted` leaves the index untouched and performs only verification of the **actual deployed schema**. Its independent correctness-only PK-hinted SELECT uses the same columns, ordered page and count (no persisted hint or SP changes); compare exact payload incl rowversion to each actual SP command. The direct correctness and XML queries have 25s diagnostic deadline, timed commands 15s. No comparison run is required to adopt the already proven narrow shape.

Fresh adopted proof [run 52102768481](https://github.com/sergteje/Arquitectura/actions/runs/52102768481), exact branch commit `97bfb212856628e5179f63e891d139a183c33dac`; both database/compare jobs green; log records DACPAC creating `[dbo].[WeatherForecasts].[IX_WeatherForecasts_TemperatureC_Id]`. Result ZIP [17973377529](https://github.com/sergteje/Arquitectura/actions/runs/52102768481/artifacts/17973377529), 44,887 bytes, SHA-256 `698fb8fba2ed0588b00c099cd18ce4ce8ce3e8678ebe6b69d3f284d7a0d5299b`: verified download digest and ZIP CRC. Same SQL Server 17.0.5075.4 and image, container 2 CPU/6GiB. Four-core runner, before-fixture available disk 87,870,532 KiB/RAM 14,461,984 KiB; post-fixture disk 86,141,396 KiB. Actual fresh 10M load took 38,470 ms with durable index already present; not a controlled comparison to the separate original load. Exact 10M / 400k / 100k counts and Id range 1..10M before/after, full actual SP payload/count hashes matched independent PK reference. No create/drop in this adopted-mode test.

| Actual adopted SP | Successful n | p50/p95 wall ms (p95=max) | SQL 15s timeout n |
|---|---:|---:|---:|
| Sort TemperatureC + Id, page1000/20 | 6 | 307 / 363 | 0 |
| Filter TemperatureC=0 sorted Id, same page | 6 | 181 / 883 | 0 |

Actual XML: sorted page ordered narrow scan20k/51 logical reads plus20k clustered lookups/57,482 operator reads (STAT IO page total61,310), DOP1, no Sort/spill/grant, elapsed27ms. Separate exact COUNT scan10M/17,660 reads/157ms. Filtered page still PK scan500k/5,458 reads/41ms; filtered COUNT narrow seek400k/699 reads/27ms. The declared index's measured used space139,296 KiB (~136MiB), clustered PK870,784 KiB. Rollback sample10k insert time 64.988,56.871,48.750ms, transaction log2,934,960;3,036,648;3,042,696 bytes; medians56.871ms and3,036,648 bytes. Whole SP direct SQL, not HTTP, not SLA, no pooling across independent runners. Narrow plan and absence of spill reproduced with the deployed DACPAC rather than the test-only candidate. No USP change.
