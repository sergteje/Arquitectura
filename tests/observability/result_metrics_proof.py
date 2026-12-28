"""Verify real Result histogram buckets and OTLP service identity in disposable CI only.

The script makes actual authenticated API requests; it never records a synthetic metric, exports
request bodies, credentials, raw trace tags or SQL text. Run separately against each fresh API
process (default and configured service name). No dependency beyond Python's standard library.
"""
import collections
import json
import math
import os
import pathlib
import re
import secrets
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

API = "http://localhost:8080"
JAEGER = "http://localhost:16686"
PROM = "http://localhost:9090"
BOUNDS = (0.001, 0.005, 0.01, 0.025, 0.05, 0.075, 0.1, 0.15, 0.25,
          0.5, 0.75, 1, 2.5, 5, 10, 15, 30, 60, math.inf)
PREFIX = "resul_tus_result_duration_seconds"
LINE = re.compile(r'^([a-zA-Z_:][\w:]*)\s*(\{.*?\})?\s+([-+\w.Ee]+)(?:\s.*)?$')
LABEL = re.compile(r'(\w+)="((?:\\.|[^"])*)"')
SERVICE_NAMES = {"default": "Arquitectura.Host", "override": "Arquitectura.ObservabilityProof"}
OVERRIDE_VERSION = "proof-release-override"


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def read_url(base, path, *, params=None, payload=None, token=None, trace_id=None):
    require(base in (API, JAEGER, PROM), "Disposable local endpoint required")
    headers = {"Accept": "application/json"}
    if payload is not None:
        headers["Content-Type"] = "application/json"
    if token:
        headers["Authorization"] = "Bearer " + token
    if trace_id:
        headers["traceparent"] = "00-" + trace_id + "-" + secrets.token_hex(8) + "-01"
    url = base + path + ("?" + urllib.parse.urlencode(params) if params else "")
    request = urllib.request.Request(url, data=json.dumps(payload).encode() if payload is not None else None,
                                     headers=headers)
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            return response.status, response.read()
    except urllib.error.HTTPError as error:
        # Never retain or print an error body (it could contain rejected values).
        return error.code, b""


def actual_request(actions, name, path, expected, *, payload=None, token=None):
    trace_id = secrets.token_hex(16)
    status, data = read_url(API, path, payload=payload, token=token, trace_id=trace_id)
    require(status == expected, f"Real {name} returned HTTP {status}, expected {expected}")
    actions.append({"operation": name, "status": status, "traceId": trace_id})
    return json.loads(data) if data else None


def scrape():
    status, data = read_url(API, "/metrics")
    require(status == 200, "Result scrape endpoint unavailable")
    records = {}
    for line in data.decode().splitlines():
        match = LINE.match(line)
        if not match or match[1] not in (PREFIX + "_bucket", PREFIX + "_count", PREFIX + "_sum"):
            continue
        labels = dict(LABEL.findall(match[2] or ""))
        series = (labels.get("outcome"), labels.get("error_type"))
        require(series[0] in ("success", "failure"), "Unexpected Result outcome")
        require(series[1] is None if series[0] == "success" else series[1] in (
            "None", "Failure", "Validation", "NotFound", "Conflict", "Unauthorized",
            "Forbidden", "Timeout", "Cancelled", "Unexpected", "Unknown"), "Unbounded Result error type")
        require(set(labels) <= {"outcome", "error_type", "le", "otel_scope_name", "otel_scope_version"},
                "Unexpected Result histogram label")
        bound = float(labels["le"]) if match[1].endswith("_bucket") else None
        key = (series, match[1], bound)
        require(key not in records, "Unexpected duplicate histogram series")
        value = float(match[3])
        require(math.isfinite(value) and value >= 0, "Invalid histogram observation")
        records[key] = value
    return records


def histogram_delta(before, after):
    require(bool(after), "No actual Result histogram exported")
    series = sorted({key[0] for key in after}, key=lambda item: (item[0], item[1] or ""))
    aggregate = [0] * len(BOUNDS)
    total = duration = 0.0
    for label in series:
        matching = {k[2] for k in after if k[0] == label and k[1] == PREFIX + "_bucket"}
        require(matching == set(BOUNDS), "Result exporter did not expose exact second-based bucket boundaries")
        counts = []
        for bound in BOUNDS:
            key = (label, PREFIX + "_bucket", bound)
            delta = after[key] - before.get(key, 0)
            require(delta >= 0 and delta.is_integer(), "Histogram reset or noninteger bucket count in one process")
            counts.append(int(delta))
        require(counts == sorted(counts), "Histogram cumulative buckets not monotonic")
        count_key = (label, PREFIX + "_count", None)
        sum_key = (label, PREFIX + "_sum", None)
        count = after[count_key] - before.get(count_key, 0)
        seconds = after[sum_key] - before.get(sum_key, 0)
        require(counts[-1] == count and seconds >= 0, "Histogram count/sum mismatch")
        aggregate = [a + b for a, b in zip(aggregate, counts)]
        total += count
        duration += seconds
    disjoint = [n - (aggregate[i - 1] if i else 0) for i, n in enumerate(aggregate)]
    populated = sum(n > 0 for n in disjoint)
    require(total >= 12 and populated >= 2, "Real Result workload did not occupy multiple buckets")
    rank = math.ceil(total * 0.95)
    upper_index = next(i for i, count in enumerate(aggregate) if count >= rank)
    upper = BOUNDS[upper_index]
    require(math.isfinite(upper), "Observed p95 rank landed in the unbounded bucket")
    return {"countDelta": int(total), "sumSecondsDelta": duration, "meanSeconds": duration / total,
            "boundariesSeconds": [b if math.isfinite(b) else "+Inf" for b in BOUNDS],
            "cumulativeCounts": aggregate, "disjointCounts": disjoint, "populatedBuckets": populated,
            "p95RankBucketSeconds": [0 if upper_index == 0 else BOUNDS[upper_index - 1], upper]}


def wait_for_jaeger(trace_id, expected, expected_version):
    for _ in range(30):
        status, raw = read_url(JAEGER, "/api/traces/" + trace_id)
        if status == 200:
            traces = json.loads(raw).get("data", [])
            for trace in traces:
                for span in trace.get("spans", []):
                    tags = {t["key"]: t["value"] for t in span.get("tags", [])}
                    if span.get("traceID") != trace_id or tags.get("mediator.request") != "RegisterCommand":
                        continue
                    process = trace.get("processes", {}).get(span.get("processID"), {})
                    resource = {t["key"]: t["value"] for t in process.get("tags", [])}
                    service = process.get("serviceName")
                    version = resource.get("service.version")
                    environment = resource.get("deployment.environment.name")
                    require(service == expected, "Jaeger service identity does not match configured/default name")
                    require(version == expected_version, "Jaeger service version does not match artifact metadata or explicit override")
                    require(environment == "Development", "Jaeger deployment environment missing or incorrect")
                    require("service.instance.id" not in resource, "Unexpected generated service instance ID")
                    return {"traceId": trace_id, "serviceName": service, "serviceVersion": version,
                            "deploymentEnvironment": environment, "mediatorSpan": "RegisterCommand"}
        time.sleep(2)
    raise RuntimeError("No matching real mediator span reached Jaeger")


def wait_for_prometheus(min_timestamp):
    # Read actual sampled series only; no interpolated percentile is asserted during a short run.
    # Require a fresh scrape of this process (the previous process may remain in TSDB).
    query = PREFIX + '_bucket{job="arquitectura-api",instance="api:8080"}'
    for _ in range(30):
        status, raw = read_url(PROM, "/api/v1/query", params={"query": query})
        if status == 200:
            entries = json.loads(raw).get("data", {}).get("result", [])
            bounds = {float(e["metric"]["le"]) for e in entries}
            _, timestamps_raw = read_url(PROM, "/api/v1/query", params={"query": "timestamp(" + query + ")"})
            timestamps = json.loads(timestamps_raw).get("data", {}).get("result", []) if timestamps_raw else []
            if bounds == set(BOUNDS) and entries and timestamps and min(float(e["value"][1]) for e in timestamps) >= min_timestamp:
                return {"sampledSeries": len(entries), "freshSampleMinUnixSeconds": min(float(e["value"][1]) for e in timestamps),
                        "boundariesSeconds": [b if math.isfinite(b) else "+Inf" for b in sorted(bounds)]}
        time.sleep(2)
    raise RuntimeError("Prometheus did not independently scrape the configured Result histogram")


def main():
    require(os.environ.get("OBS_DISPOSABLE") == "1" and os.environ.get("CI") == "true",
            "Disposable CI only")
    phase = sys.argv[1]
    require(phase in SERVICE_NAMES, "Expected default or override phase")
    out = pathlib.Path(os.environ["OBS_EVIDENCE"])
    out.mkdir(parents=True, exist_ok=True)
    metadata = json.loads((out / "assembly-metadata.json").read_text())
    artifact_version = metadata.get("effectiveVersion")
    require(isinstance(artifact_version, str) and bool(re.fullmatch(r"[A-Za-z0-9._+\-]{1,160}", artifact_version)),
            "Entry assembly metadata is missing or unsafe")
    expected_version = artifact_version if phase == "default" else OVERRIDE_VERSION
    before = scrape()
    actions = []
    password = "Fixture-" + secrets.token_hex(16) + "!7a"
    email = "obs-" + secrets.token_hex(12) + "@example.invalid"
    auth = actual_request(actions, "register", "/api/auth/register", 201,
                          payload={"email": email, "password": password, "firstName": "Observability", "lastName": "Fixture"})
    token = auth.get("accessToken")
    require(isinstance(token, str) and bool(token), "Disposable registered account has no authentication token")
    actual_request(actions, "invalid login", "/api/auth/login", 400, payload={"email": "invalid", "password": ""})
    # Actual reads exercise mediator/cache/SQL with distinct latency from password hashing.
    for _ in range(12):
        actual_request(actions, "weather read", "/api/weatherforecast/?page=1&pageSize=10", 200, token=token)
    after = scrape()
    result = histogram_delta(before, after)
    trace = wait_for_jaeger(actions[0]["traceId"], SERVICE_NAMES[phase], expected_version)
    prom = wait_for_prometheus(time.time() - 0.5)
    (out / f"{phase}.json").write_text(json.dumps({"phase": phase, "actualRequests": actions, "histogram": result,
                                                  "jaeger": trace, "prometheus": prom}, indent=2) + "\n")
    print(f"{phase}: {len(actions)} actual API requests; {result['countDelta']} results in "
          f"{result['populatedBuckets']} populated buckets; Jaeger service {trace['serviceName']}")


if __name__ == "__main__":
    main()
