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
| T1 | S1–S4 | Harness prepared; execution pending |
| T2 | S2–S5 | Isolated 100k, 1M, 10M runs and evidence review pending |

## Log
- 2026-12-27: Cloud environment inspected; no SQL Server, sqlcmd or Docker installed. Manual workflow prepared rather than claiming a local SQL result. No production changes.

- Static check: Bash syntax parsed successfully; workflow YAML parsed successfully. Live T-SQL validation is pending the isolated SQL Server run.
