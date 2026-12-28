"""Cold/warm exact metric evidence for the original 13 real browser actions (disposable CI)."""
import collections
import json
import math
import os
import pathlib
import re
import sys
import time
import urllib.parse
import urllib.request

if os.environ.get("CI") != "true" or os.environ.get("OBS_DISPOSABLE") != "1":
    raise SystemExit("Disposable CI only")

OUT = pathlib.Path(os.environ["OBS_EVIDENCE"])
TMP = pathlib.Path(os.environ["RUNNER_TEMP"])
PREFIX = "resul_tus_result_duration_seconds"
COUNTER = "resul_tus_result_outcomes_total"
HTTP = "http_server_request_duration_seconds"
INSTANCE = 'job="arquitectura-api",instance="api:8080"'
EXPECTED = {("success", None)} | {("failure", t) for t in (
    "None", "Failure", "Validation", "NotFound", "Conflict", "Unauthorized", "Forbidden",
    "Timeout", "Cancelled", "Unexpected", "Unknown")}
EXPECTED_BUSINESS = {"Validation", "NotFound", "Conflict", "Unauthorized", "Forbidden"}
BOUNDS = (0.001, 0.005, 0.01, 0.025, 0.05, 0.075, 0.1, 0.15, 0.25, 0.5, 0.75,
          1, 2.5, 5, 10, 15, 30, 60, math.inf)
LINE = re.compile(r'^([a-zA-Z_:][\w:]*)\s*(\{.*?\})?\s+([-+\w.Ee]+)(?:\s.*)?$')
LABEL = re.compile(r'(\w+)="((?:\\.|[^"])*)"')
ALLOWED_RESULT_LABELS = {"outcome", "error_type", "le", "otel_scope_name", "otel_scope_version"}
ALLOWED_PROM_LABELS = {"job", "instance", "outcome", "error_type", "le", "http_route",
                       "http_request_method", "http_response_status_code"}


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def fetch(base, path, params=None):
    require(base in ("http://localhost:8080", "http://localhost:9090"), "Disposable local endpoint required")
    url = base + path + ("?" + urllib.parse.urlencode(params) if params else "")
    with urllib.request.urlopen(url, timeout=15) as result:
        return result.read()


def query(expression):
    response = json.loads(fetch("http://localhost:9090", "/api/v1/query", {"query": expression}))
    require(response.get("status") == "success", "Prometheus query rejected")
    return response["data"]["result"]


def route_label(route):
    route = str(route).split("?", 1)[0]
    route = re.sub(r"[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}", "{guid}", route, flags=re.I)
    route = re.sub(r"/\d+(?=/|$)", "/{id}", route)
    return route if re.fullmatch(r"[a-zA-Z0-9_{}:/().*? -]{0,200}", route) and "@" not in route else "(redacted)"


def labels_safe(labels):
    output = {}
    for key, value in labels.items():
        if key not in ALLOWED_PROM_LABELS:
            continue
        if key == "http_route":
            output[key] = route_label(value)
        else:
            output[key] = value if re.fullmatch(r"[A-Za-z0-9_:/.+\-]{1,160}", str(value)) else "(redacted)"
    return output


def metrics(path):
    counters, hist, http = {}, {}, collections.defaultdict(float)
    for line in path.read_text().splitlines():
        match = LINE.match(line)
        if not match:
            continue
        name = match[1]
        if name not in (COUNTER, PREFIX + "_bucket", PREFIX + "_count", PREFIX + "_sum",
                        HTTP + "_count", HTTP + "_sum"):
            continue
        labels = dict(LABEL.findall(match[2] or ""))
        value = float(match[3])
        require(math.isfinite(value) and value >= 0, "Invalid metric value")
        if name.startswith(HTTP):
            route = route_label(labels.get("http_route", ""))
            status = labels.get("http_response_status_code", "unknown")
            require(status == "unknown" or bool(re.fullmatch(r"[1-5][0-9]{2}", status)), "Invalid HTTP status")
            group = ("hub" if re.match(r"^/api/organizations/notifications-hub(?:/.*)?$", route)
                     else "app-api" if route.startswith("/api/") else "other")
            http[(group, route, status, name)] += value
            continue
        require(set(labels) <= ALLOWED_RESULT_LABELS, "Unexpected Result metric label")
        series = (labels.get("outcome"), labels.get("error_type"))
        require(series in EXPECTED, "Unexpected Result outcome/error_type")
        if name == COUNTER:
            require(series not in counters and value.is_integer(), "Unexpected duplicate/noninteger Result counter")
            counters[series] = int(value)
        else:
            bound = float(labels["le"]) if name.endswith("_bucket") else None
            key = (series, name, bound)
            require(key not in hist, "Duplicate Result histogram series")
            hist[key] = value
    return counters, hist, http


def counter_rows(values):
    return [{"outcome": pair[0], "errorType": pair[1], "value": values[pair]}
            for pair in sorted(values, key=lambda x: (x[0], x[1] or ""))]


def wait_real_scrapes(min_time, *, cold=False):
    """Two distinct complete target scrapes, not two queries of one old sample."""
    expression = COUNTER + "{" + INSTANCE + "}"
    seen = []
    deadline = time.monotonic() + 100
    while time.monotonic() < deadline:
        values = query(expression)
        stamps = query("timestamp(" + expression + ")")
        up = query("up{" + INSTANCE + "}")
        pairs = {(item["metric"].get("outcome"), item["metric"].get("error_type")) for item in values}
        if (len(values) == len(stamps) == len(EXPECTED) and pairs == EXPECTED
                and len(up) == 1 and float(up[0]["value"][1]) == 1):
            t = min(float(item["value"][1]) for item in stamps)
            if t >= min_time and (not seen or t > seen[-1]):
                if cold:
                    require(all(float(item["value"][1]) == 0 for item in values),
                            "Cold sampled counters were not zero")
                seen.append(t)
                if len(seen) == 2:
                    return seen
        time.sleep(2)
    raise RuntimeError("Two distinct fresh complete Prometheus scrapes were not observed")


def cold():
    before_path = TMP / "metrics-before.txt"
    before_path.write_bytes(fetch("http://localhost:8080", "/metrics"))
    counters, hist, _ = metrics(before_path)
    require(set(counters) == EXPECTED and all(v == 0 for v in counters.values()), "Cold counters not exactly twelve zero series")
    require(all(v == 0 for (series, name, bound), v in hist.items()), "Result histogram already has cold observations")
    samples = wait_real_scrapes(time.time() - 0.5, cold=True)
    prom_hist = query(PREFIX + "_count{" + INSTANCE + "}")
    require(all(float(item["value"][1]) == 0 for item in prom_hist), "Cold Prometheus histogram contains observations")
    (OUT / "cold-metrics.json").write_text(json.dumps({
        "counterSeries": counter_rows(counters), "histogramSeries": len(hist),
        "histogramCount": 0, "prometheusScrapeUnixSeconds": samples,
        "prometheusHistogramCountSeries": len(prom_hist)}, indent=2) + "\n")
    print("Cold: twelve real zero counters, no Result histogram observations, two independent scrapes")


def histogram_delta(before, after, counter_delta):
    require(bool(after), "No actual Result histogram")
    series = {key[0] for key in after}
    cumulative = [0] * len(BOUNDS)
    total = duration = 0.0
    for label in sorted(series, key=lambda x: (x[0], x[1] or "")):
        actual_bounds = {key[2] for key in after if key[0] == label and key[1] == PREFIX + "_bucket"}
        require(actual_bounds == set(BOUNDS), "Result histogram boundary mismatch")
        buckets = [after[(label, PREFIX + "_bucket", b)] - before.get((label, PREFIX + "_bucket", b), 0)
                   for b in BOUNDS]
        require(all(v >= 0 and v.is_integer() for v in buckets) and buckets == sorted(buckets),
                "Nonmonotonic histogram delta")
        count = after[(label, PREFIX + "_count", None)] - before.get((label, PREFIX + "_count", None), 0)
        seconds = after[(label, PREFIX + "_sum", None)] - before.get((label, PREFIX + "_sum", None), 0)
        require(count == buckets[-1] == counter_delta[label] and seconds >= 0, "Histogram/count/outcome mismatch")
        cumulative = [a + int(b) for a, b in zip(cumulative, buckets)]
        total += count
        duration += seconds
    require(total == sum(counter_delta.values()) and total >= 12, "Unaccounted Result observations")
    disjoint = [n - (cumulative[i - 1] if i else 0) for i, n in enumerate(cumulative)]
    require(sum(n > 0 for n in disjoint) >= 2, "All real workload observations collapsed into one bucket")
    def bounds_for(q):
        rank = math.ceil(total * q)
        i = next(i for i, n in enumerate(cumulative) if n >= rank)
        return [0 if i == 0 else BOUNDS[i-1], BOUNDS[i] if math.isfinite(BOUNDS[i]) else "+Inf"]
    return {"countDelta": int(total), "sumSecondsDelta": duration, "meanSeconds": duration / total,
            "boundariesSeconds": [b if math.isfinite(b) else "+Inf" for b in BOUNDS],
            "cumulativeCounts": cumulative, "disjointCounts": disjoint,
            "populatedBuckets": sum(n > 0 for n in disjoint),
            "rankIntervalsSeconds": {str(q): bounds_for(q) for q in (0.5, 0.95, 0.99)}}


def dashboard_queries():
    dashboard = json.loads(pathlib.Path("grafana/dashboards/result-observability.json").read_text())
    require(dashboard["uid"] == "arq-results", "Unexpected dashboard")
    rows = []
    for panel in dashboard["panels"]:
        for target in panel.get("targets", []):
            expr = target.get("expr", "").replace("$api_instance", "api:8080")
            require(bool(expr) and "$" not in expr, "Unexpected dashboard query template")
            result = query(expr)
            values = []
            for item in result:
                v = float(item["value"][1])
                values.append({"labels": labels_safe(item.get("metric", {})),
                               "unixSeconds": item["value"][0], "value": v if math.isfinite(v) else None})
            rows.append({"panel": panel["title"], "refId": target["refId"], "query": expr,
                         "samples": values, "available": any(item["value"] is not None for item in values)})
    return rows


def warm():
    before = metrics(TMP / "metrics-before.txt")
    after_path = TMP / "metrics-after.txt"
    after_path.write_bytes(fetch("http://localhost:8080", "/metrics"))
    after = metrics(after_path)
    require(set(before[0]) == set(after[0]) == EXPECTED, "Counter series disappeared or changed")
    deltas = {key: after[0][key] - before[0][key] for key in EXPECTED}
    require(all(v >= 0 for v in deltas.values()), "Counter reset during one process proof")
    require(deltas[("failure", "Validation")] >= 1 and deltas[("failure", "Conflict")] >= 1,
            "Controlled original 400/409 absent from Result metrics")
    histogram = histogram_delta(before[1], after[1], deltas)
    samples = wait_real_scrapes(time.time() - 0.5)
    prom_bounds = {float(item["metric"]["le"]) for item in query(PREFIX + "_bucket{" + INSTANCE + "}")}
    require(prom_bounds == set(BOUNDS), "Prometheus independent histogram boundary mismatch")
    http = []
    for key in sorted(set(before[2]) | set(after[2])):
        v = after[2].get(key, 0) - before[2].get(key, 0)
        require(v >= 0, "HTTP histogram reset within same process")
        group, route, status, name = key
        http.append({"group": group, "route": route, "status": status, "metric": name, "delta": v})
    # Dashboard evaluations are estimates/windowed; absence remains explicitly unavailable.
    (OUT / "result-comparison.json").write_text(json.dumps({
        "baselineCheckout": "b72728dc2144462834f4d2df7d97ebf50977ad8b",
        "outcomesDirectDelta": counter_rows(deltas),
        "technicalDirectDelta": sum(v for (outcome, error), v in deltas.items()
                                     if outcome == "failure" and error not in EXPECTED_BUSINESS | {"Cancelled"}),
        "expectedDirectDelta": sum(v for (outcome, error), v in deltas.items()
                                    if outcome == "failure" and error in EXPECTED_BUSINESS),
        "cancelledResultDirectDelta": deltas[("failure", "Cancelled")],
        "histogram": histogram, "prometheusFreshScrapeUnixSeconds": samples,
        "httpDirectDeltas": http, "dashboardQueries": dashboard_queries(),
        "limitations": ["One disposable observed workload; no causal A/B performance claim.",
                        "Direct cumulative deltas are exact within this process. PromQL rate/increase and histogram percentiles are estimates.",
                        "Unavailable/sparse dashboard samples remain unavailable; never substitute zero.",
                        "HTTP 499 is separate from Result.Cancelled; cancellation classifier not changed." ]},
        indent=2, allow_nan=False) + "\n")
    print("Warm: exact counter/histogram agreement, multiple real buckets, fresh Prometheus and accepted queries")


if __name__ == "__main__":
    require(len(sys.argv) == 2 and sys.argv[1] in ("cold", "warm"), "Expected cold or warm")
    (cold if sys.argv[1] == "cold" else warm)()
