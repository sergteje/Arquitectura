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
