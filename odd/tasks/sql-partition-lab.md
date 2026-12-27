# SQL fiscal-year partition lab

Objective: issue #250, compare nonpartitioned and fiscal-year-partitioned SQL Server storage with equivalent organization/year indexes, real data through 10M rows per variant.
Delivery strategy: isolated dev/CI; no production.
Branch: feat/sql-partition-lab
Test runner: `bash Arquitectura.Database/Benchmarks/PartitionLab/run.sh 10000000 /tmp/partition-lab-results`

## Specs
- S1: Native one-column fiscal-year partition function, aligned indexes, equal baseline indexes, fictional tenant/year dataset (25 organizations, 10 fiscal years, 40% heavy organization). No DACPAC or Weather schema change.
- S2: Deterministic set-based loading in 100k batches, sequential stages 100k/1M/10M, exact count, full bidirectional row equality, distribution, six query-result comparisons, restricted write rollback. 
- S3: True SQL Server plans and IO/TIME, ten alternating warm-run samples per query including rollback-bound write, p50/p95, indexed storage/partition pages, load timing; record runner and image provenance.
- S4: Disposable SQL Server 2025 Developer container without network/ports/real secrets, disk/memory/time guardrails, manual-only workflow with read-only contents and evidence artifact. Never add 10M to regular PR CI.
- S5: Report actual results for each measured scale, partition elimination and trade-offs, recommend design only after evidence.

## Tasks
| ID | Spec | Status |
| --- | --- | --- |
| T1 | S1–S4 | done — harness and manual workflow; evidence SHA `5df2816` |
| T2 | S2–S5 | done — run 52034626954, 100k/1M/10M exact, results in docs/partition-lab.md |

## Log
- 2026-12-27: Cloud environment inspected; no SQL Server, sqlcmd or Docker installed. Manual workflow prepared rather than claiming a local SQL result. No production changes.

- Static check: Bash syntax parsed successfully; workflow YAML parsed successfully. Live T-SQL validation is pending the isolated SQL Server run.

- 2026-12-27: Run 52033136951 engine ready but original readiness query timed out, artifact 17944857889 inspected. Corrected probe to explicit TCP loopback, longer timeout and redacted diagnostic.
- Run 52034191673 readiness and CREATE passed, 100k load compile stopped at reserved keyword OFFSETS before rows; artifact 17944519507 inspected; renamed alias and verified distribution arithmetic plus official keyword list.
- Run 52034626954, exact `5df2816295a900734a874fbf922a537c30f7025d`, SQL Server 2025 17.0.5075.4, success at all three staged scales: 100k, 1M, 10M per variant, exact row and query equality, 400 scoped updates rolled back per round, real plans and IO/TIME, p50/p95. Artifact 17946086754, digest `4822072aa6c1f1d7e25e7cdc176ab915f5bbeba5a2c164cb17440ed9409887fa` verified after materialization; 10M 12 partitions, 10×1M and 2 empty. Physical elimination demonstrated; no general latency gain vs matched baseline indexes. Report storage/insert cost and caveats in docs/partition-lab.md.
- Temporary push trigger removed from evidence branch; final PR from current master contains the exact measured SQL and runner, only manual workflow, no ordinary-heavy CI and no new libraries. No production changes.
