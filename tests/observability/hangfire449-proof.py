"""Disposable CI proof: extract only span identities, reference types and kinds.
Never write raw Jaeger response, tags, headers, payloads, user identifiers or secrets.
"""
import json
import sys
import time
import urllib.parse
import urllib.request

base = "http://localhost:16686/api/"
service = "arquitectura-outbox-proof"

def get(path, params=None):
    url = base + path
    if params:
        url += "?" + urllib.parse.urlencode(params)
    with urllib.request.urlopen(url, timeout=5) as response:
        return json.load(response)["data"]

def tag(span, key):
    return next((value["value"] for value in span.get("tags", []) if value["key"] == key), None)

deadline = time.monotonic() + 90
while True:
    try:
        # A true independent worker root must have no CHILD_OF parent and a single
        # FOLLOWS_FROM link to a real HTTP server span from a different trace.
        expected = {"lab-request.outbox.consume": 2, "datatable.export.consume": 4, "documents.pdf.consume": 2}
        traces = [trace for operation in expected for trace in get("traces", {"service": service, "operation": operation, "lookback": "1h", "limit": 100})]
        links = []
        for trace in traces:
            for span in trace["spans"]:
                if span["operationName"] not in expected or tag(span, "span.kind") != "consumer":
                    continue
                refs = span.get("references", [])
                if any(ref["refType"] == "CHILD_OF" for ref in refs):
                    raise AssertionError("Worker span inherited a parent")
                if len(refs) != 1 or refs[0]["refType"] != "FOLLOWS_FROM":
                    continue
                ref = refs[0]
                if ref["traceID"] == span["traceID"]:
                    raise AssertionError("Worker span was not an independent root")
                origin_traces = get("traces/" + ref["traceID"])
                origins = [origin for item in origin_traces for origin in item["spans"]
                           if origin["spanID"] == ref["spanID"] and tag(origin, "span.kind") == "server"]
                if len(origins) == 1:
                    links.append({"operation": span["operationName"], "workerTraceId": span["traceID"], "workerSpanId": span["spanID"],
                                  "originTraceId": ref["traceID"], "originSpanId": ref["spanID"],
                                  "referenceType": ref["refType"], "originKind": "server", "workerKind": "consumer"})
        # Distinct worker roots; each scope must meet actual fresh/upgrade execution counts.
        links = list({link["workerTraceId"]: link for link in links}.values())
        counts = {operation: sum(link["operation"] == operation for link in links) for operation in expected}
        if all(counts[operation] >= required for operation, required in expected.items()):
            with open(sys.argv[1], "w", encoding="utf-8") as output:
                json.dump({"service": service, "verifiedLinks": links, "count": len(links), "perOperation": counts}, output, indent=2)
            print(f"Verified {len(links)} independent exported consumer roots linked to observed HTTP server spans: {counts}")
            break
    except (OSError, KeyError) as error:
        # Exporter batches asynchronously; do not dump response or sensitive fields.
        if time.monotonic() >= deadline:
            raise RuntimeError("Jaeger query not available") from error
    if time.monotonic() >= deadline:
        raise AssertionError("Expected at least two actual exported consumer links to server spans")
    time.sleep(3)
