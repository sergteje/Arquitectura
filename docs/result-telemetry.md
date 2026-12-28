# Result duration and OpenTelemetry service identity

The Result histogram records **seconds**. Its explicitly configured finite upper
bounds are 0.001, 0.005, 0.01, 0.025, 0.05, 0.075, 0.1, 0.15, 0.25, 0.5,
0.75, 1, 2.5, 5, 10, 15, 30 and 60, plus the exporter-generated +Inf bucket.
Only `ResultMetrics.DurationHistogramName` uses this view; HTTP and runtime
instrumentation keep their existing configuration.

The OpenTelemetry resource defaults to the host application name, its entry
assembly informational version (numeric assembly version if absent or blank),
and the host deployment environment. The standard environment detector is
applied after those defaults, so explicit `OTEL_RESOURCE_ATTRIBUTES` values
override them and `OTEL_SERVICE_NAME` takes precedence over `service.name`
in that list. No per-process service instance identifier is generated.

## Disposable lab proof (#447, #448)

The previous lab scrape placed all 106 Result observations into the first
positive (5 s) bucket. An interpolated histogram percentile of 4.75 s was not
evidence of a real 4.75 s request. Jaeger also reported `unknown_service:dotnet`.

[Proof V2, run 52340053128](https://github.com/sergteje/Arquitectura/actions/runs/52340053128)
ran the actual application, collectors and database from exact checkout
`5ad02df1ad1e71d830992a54d2ecbfc4f81ce659`. The two fresh API processes each
handled 14 real requests (registration, rejected login and 12 authenticated
weather queries); each recorded 14 Results in four distinct non-empty
histogram buckets. The independent Prometheus scrape contained all 18 finite
boundaries and +Inf (38 bucket series per phase). Jaeger received the actual
mediator registration span with:

| Phase | Service | Version | Environment | Observed p95 rank bucket |
| --- | --- | --- | --- | --- |
| Default | Arquitectura.Host | 1.0.0+5ad02df1ad1e71d830992a54d2ecbfc4f81ce659 | Development | 75–100 ms |
| Explicit override | Arquitectura.ObservabilityProof | proof-release-override | Development | 100–150 ms |

The default version matched the informational metadata independently extracted
from the actual built host DLL (numeric assembly version 1.0.0.0). Both phases
had no generated service instance ID. The override phase set
`OTEL_RESOURCE_ATTRIBUTES=service.name=IgnoredResourceName,service.version=proof-release-override`
and `OTEL_SERVICE_NAME=Arquitectura.ObservabilityProof`.

The bucket intervals describe the observed p95 rank, not exact percentiles;
this small functional workload is not a performance benchmark or an A/B
overhead measurement. Dashboard/rate interpretation and alerting remain
separate work (#450). No new runtime or test package is required.

## Reproduce in a disposable runner only

The guarded proof tools are in `tests/observability/`. They intentionally do
not run on every ordinary PR because they require full separate API processes,
SQL initialization and actual collectors. Use an isolated CI runner with
the repository's existing DACPAC build and docker-compose services; never
run against a shared or production deployment. The exact orchestration and
credential generation used in the proof remains available from the immutable
checkout above at `.github/workflows/result-telemetry-proof.yml` (temporary
branches were retired; do not restore the push trigger).

1. Build the DACPAC as in the repository integration workflow and place it in
   `.db-artifacts`. Start disposable SQL/Redis/API/Jaeger/Prometheus with fresh
   generated, masked credentials and the default identity override
   (`OTEL_SERVICE_NAME` and `OTEL_RESOURCE_ATTRIBUTES` empty).
2. Set `CI=true`, `OBS_DISPOSABLE=1` and `OBS_EVIDENCE` to a new temporary
   evidence directory. Copy the running API's `/app/Arquitectura.Host.dll`
   into a temporary metadata directory along with `read_assembly_version.cs`.
   Use the pinned Dockerfile SDK, `--network none`, and
   `dotnet run --file /metadata/read_assembly_version.cs -- /metadata/Arquitectura.Host.dll`
   against that directory mounted at `/metadata`. Strip the
   `ASSEMBLY_METADATA=` prefix and save the JSON as
   `$OBS_EVIDENCE/assembly-metadata.json`.
3. Run `python tests/observability/result_metrics_proof.py default` with the
   loopback API, Jaeger and Prometheus ports 8080, 16686 and 9090.
4. Recreate only the API with the explicit resource settings above while
   preserving the disposable backing services. Run
   `python tests/observability/result_metrics_proof.py override`.
5. Check both JSON reports, then dispose of the stack and all volumes. The
   tools verify exact exported boundaries, real traffic across multiple
   buckets, fresh sampled series and actual mediator span resource metadata.
   They retain only bounded metric counts, expected identity, statuses and
   generated trace IDs, never bearer tokens, request bodies, raw trace tags
   or SQL text. Retain the sanitized evidence only.

Compare the default version to the DLL from that specific build, not the
historical proof SHA: informational versions may include distinct revisions.

## Dashboard and local alert semantics (#450)

The `arq-results` dashboard displays the selected API instance (default
`api:8080` in Compose) and the current evaluation instant. The four Result
ratio/rate cards require a healthy scrape and the complete finite set of
counter dimensions; the ratios also require a positive denominator. Idle
with a healthy target is distinct from missing data or a down target. At
startup the real meter provider initializes the success series and each
finite error category with `Add(0)`; it does not fabricate histogram
observations. The dashboard does not use a zero-vector fallback or display
stale last-known values as current. A failed operation is expected for
Validation, NotFound, Conflict, Unauthorized or Forbidden; Cancelled is
separate. Other failure categories (including unknown categories) count as
technical failures. This categorization is a provisional observability
policy, not a change to Result semantics.

Latency quantiles use the seconds histogram already configured above. A
short-window quantile is suppressed unless at least 10 histogram
observations are estimated in the five-minute window and its estimated
count covers at least 80% of estimated outcomes. These provisional guards
avoid pretending that a cold-start histogram contains all new series.
The dashboard exposes both estimated counts and explicitly indicates
insufficient samples/missing data. Prometheus `increase` extrapolates;
its counts may differ from direct cumulative counts, and quantiles are
bucket interpolation, not exact measurements. The separate HTTP route
p95 excludes hub long-poll and non-API traffic, requiring at least 20
estimated route completions in five minutes. Hub statuses and 499 are
shown separately; route labels remain templates, not individual URLs.

Local Prometheus rules (no external notification configuration):

- Required Compose API scrape missing/down for two minutes.
- Incomplete finite Result counter dimensions for two minutes.
- Technical failure ratio >5% for ten minutes, with at least 20 estimated
  Results per five-minute window.
- API HTTP route p95 >1 second for ten minutes, with at least 20 estimated
  route completions per five-minute window.

These thresholds are provisional laboratory policy, not production SLOs.
The optional host target does not trigger the required Compose target
alert. Incomplete/missing telemetry is not considered healthy by default.
The rule syntax/semantics can be verified in a disposable runner using
`promtool check rules prometheus/rules/result-observability.yml` and
`promtool test rules tests/observability/prometheus-rules.test.yml`.
The isolated proof used actual Prometheus/promtool 3.17.0; 12 fixture groups
cover absence, down, idle, completeness, reset, expected/cancelled/technical
failures, traffic floor, long-poll separation and cold/warm histogram guards.

### Isolated evidence and limitations

All proofs used disposable SQL Server/Redis/API/Grafana/Prometheus with
synthetic records and no production services. Immutable GitHub Actions
runs on the proof branch are retained; its only push trigger was retired
by forward commit `db83c0ae0c59125911ab4a5ad8cd34716e7aaef3`.
Do not restore the push trigger on a shared or production deployment.

| Proof | Exact commit | Run | Evidence |
| --- | --- | --- | --- |
| V1 | `62d32dcd18923c3b0d93977faf949840d1e837fe` | 52348740739 | Real seed/two scrapes; harness evaluated before second scrape, stopped before workload. |
| V2 | `01e4928ae22415475c45620654895986bc351d6c` | 52349696828 | Idle verified, real workload/fault executed; assertion wrongly combined cancellation and SQL fault. |
| V3 | `bfbf932f9207b4b0fbb4c446630dfbea86182845` | 52350688184 | Separate fault/cancel deltas, actual down/reset and Grafana; revealed insufficient histogram sample/neutral no-data issue. |
| V4 | `2c783eda9055eb5b8cd7f76878ae16e2baa74d9e` | 52352678520 | Full real proof, 12 rule fixture groups, cold/warm/down/reset with sample gate. |
| V5 | `3515f2136835a0d2aabc02b6f542807e50d14900` | 52355122319 | Actual repeated visual/workload proof, same 14 panel targets and exact runtime/rule/fixture blobs, concise titles and scroll capture. |

V4: 25 cumulative Result observations in the cold workload (20 successful,
1 Validation, 1 Conflict, 1 NotFound, 2 Unexpected; no Cancelled). The
five-minute estimated sampled histogram count was 1.266 against 25.162
estimated outcomes (~5% coverage); no quantiles were shown. A further 120
actual warm cache reads yielded estimates 138.150 vs 146.386 (~94.37%),
with interpolated p50 ~0.512ms and p95 ~0.972ms. This is a small warm-cache
functional workload, not a load benchmark, an overhead comparison or a
production latency promise. The actual down alert fired; current cards
showed missing data (and explicit target down), followed by an actual
restart with reset counters and 12 finite initialized zero series.

The deliberately blocked SQL request aborted by its client produced HTTP
499, zero persisted rows and an Unexpected Result with error code
`DATABASE_ERROR`, not Cancelled. A separate controlled SQL fault (temporarily
missing stored procedure, restored) produced HTTP 500 and one additional
Unexpected. The dashboard faithfully represents the observed categories;
no product reclassification was made here. Diagnosis is tracked separately
(#451). The V4 result above is historical, not a prediction after future
cancellation changes.

V4 artifact 18073519582 (ZIP integrity/CRC verified, SHA-256
`6d14abe188384d4df08d0190ab67c9e7c3f0a0429d5399c826b7d623dd48f29a`);
V5 artifact 18076226407 (49 entries, CRC verified, SHA-256
`dc00b289053c01596340087daad17db538582f516498dc59e99175a29e460b40`).
V5 repeated the real cold/warm/down/idle states. Actual screenshots at
1440/800/390px contained no horizontal document overflow; 14 panels visited
in every state/size, plus 24 mobile section captures. A warm mobile capture
showed p50 508µs/p95 966µs and estimates 138/152 for sample/outcome counts;
cold displayed insufficient sample/no data, down red DOWN and neutral
missing counter data, idle UP/12 ready. Grafana's native narrow tablet
counter title can ellipsize, and sticky navigation can obscure headings
in full-page captures; mobile sectional captures show the actual heading
and value together. No pixel-perfect claim. Evidence was sanitized and OCR
checked for credential patterns; raw auth payloads and private logs were
not retained. V5 did not repeat the sustained-alert/reset and promtool
checks because their configuration and product blobs are identical to V4.

## Repeat of the original observability journey (#451)

The same 13 real browser scenarios were repeated on a disposable stack
after #447–#450 were integrated (before future Workflow observation adoption).
The fixtures, roles, first eleven business actions, validation and CAS
conflict, CSV download, request approval/execution, inbox and Grafana journey
were preserved. This is a functional comparison, not a simultaneous A/B
benchmark or a causal performance/overhead measurement.

| Observation | Original proof | Final repeat |
| --- | --- | --- |
| Real scenarios completed | 13/13 | 13/13 |
| Browser API responses (excluding hub) | 102 | 101 |
| Representative Seq audits / Jaeger traces | 65/65 | 65/65 |
| Direct Result outcomes | 106: 104 success, 1 Validation, 1 Conflict | 106: 103 success, 1 Validation, 1 Conflict, 1 Unexpected |
| Histogram | All 106 in first positive 5s bucket; interpolated p95 4.75s misleading | 9 populated buckets; real rank p50 5–10ms, p95 100–150ms, p99 150–250ms |
| Service identity | `unknown_service:dotnet` | `Arquitectura.Host`, actual DLL informational version, Development |

The final cold startup exposed 12 zero-valued outcome series, no histogram
observations and two distinct complete Prometheus scrapes. The warm direct
histogram count matched all 106 outcomes; the exact direct mean was 27.97ms
(original 31.61ms). The accepted dashboard's 17 of 18 query targets returned
samples; HTTP route p95 was unavailable because the minimum route sample
guard was not met, not zero. For 65 representative actual HTTP server spans
in each run, the descriptive median was 28.347ms / 21.272ms and inclusive
p95 155.5322ms / 139.3682ms. These are different observed workloads, may
vary with scheduling/polling and do not establish a performance improvement.

The final run verified four committed request audit events with completed
outbox entries, one receipt and one notification each, plus one completed
CSV job (one row, 178 bytes). Each of the five persisted W3C origin pairs
matched an actual HTTP server span and a distinct exported consumer root
with a `FOLLOWS_FROM` link. The four independent domain audit correlations
were also present on their origin mediator spans; they are opaque
server-generated identifiers, not W3C trace IDs.

HTTP 499 remains separate from a Cancelled Result. This repeat observed one
hub 499 and one application history-read 499, plus one Unexpected Result;
the precise correlation of that additional Result to the aborted request
was not established by the representative trace set. An independent
controlled SQL blocking/abort diagnostic proved zero persisted rows and
a SqlException primary number 0 with two numeric errors (0, severity 11,
state 0), caller cancellation requested, mapped to Unexpected
`DATABASE_ERROR`. Actual command/lock timeouts -2/1222 remained
`DATABASE_TIMEOUT`; deadlock 1205 remained `DATABASE_DEADLOCK` and syntax
102 remained `DATABASE_QUERY_INVALID`. The cancellation fingerprint is
not a documented unique discriminator; no classifier change was made.

- [Original run 52332166080](https://github.com/sergteje/Arquitectura/actions/runs/52332166080), checkout
  `b72728dc2144462834f4d2df7d97ebf50977ad8b`, safe ZIP 18066655906
  (1,554,842 bytes, 17/17 CRC, SHA-256 `5168e966b59f56d17c453e39f259a6697b43d3c2b6b60475b34b17324a52127a`).
- [Final V2 run 52403206959](https://github.com/sergteje/Arquitectura/actions/runs/52403206959),
  checkout `8180d44dd2dc91072925c1f02e76fa8c251cb4b5` on accepted master
  `a4e36914cbeafd153d41e814312c34f104bfce47`, safe ZIP 18095816055
  (1,672,790 bytes, 24/24 CRC, SHA-256 `fadd4fbe347937bf5b0653516a872881378d7ac1ceea8b868343bf35e2a8c6d9`).
  V1 run 52402159760 failed an incorrect harness assertion equating the
  domain audit correlation and W3C trace ID; it is not counted as an
  accepted proof. V2 verified them independently. All five temporary
  harness paths were retired by forward commit
  `d424962e6138aba997fac7bf0814e6e7d360b2f4`, exact accepted master tree.
- [Independent diagnostic run 52355357966](https://github.com/sergteje/Arquitectura/actions/runs/52355357966),
  checkout `6bbfdf52057a41f9616c44ab9c038a3b1a77287e`, safe ZIP 18073589859
  (1,840 bytes, 5/5 CRC, SHA-256 `07ec4238c80599061347274b966394f1c7175023a350dfcca785346698a3303e`).

Evidence retained privately includes actual post-authentication desktop,
tablet and mobile dashboard captures and allowlisted metric/trace fields.
No raw credentials, request bodies, SQL text or production data were
retained. No automatic proof trigger is restored.
