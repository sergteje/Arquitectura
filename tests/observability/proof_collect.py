"""Disposable CI-only telemetry evidence; no raw events, headers, bodies, SQL text or tokens."""
import collections, concurrent.futures, json, math, os, pathlib, re, time, urllib.parse, urllib.request

if os.environ.get("OBS_DISPOSABLE") != "1" or os.environ.get("CI") != "true":
    raise SystemExit("Disposable CI only")
out = pathlib.Path(os.environ["OBS_EVIDENCE"])
tmp = pathlib.Path(os.environ["RUNNER_TEMP"])
out.mkdir(parents=True, exist_ok=True)
data = json.loads((out / "actions.json").read_text())
expected_actions = ['01-login','02-weather-read-filter-page','03-weather-create','04-export-csv-job',
                    '05-weather-rowversion-update-conflict','06-weather-delete','07-validation-400',
                    '08-company-context-request-create','09-request-submit','10-request-approve',
                    '11-request-execute','12-inbox-outbox-terminal','13-grafana-existing-dashboard']
if [a["name"] for a in data["actions"]] != expected_actions or not all(a.get("passed") for a in data["actions"]):
    raise RuntimeError("The exact original thirteen actions did not all succeed")
metadata = json.loads((out / "assembly-metadata.json").read_text())
expected_version = metadata.get("effectiveVersion")
if not isinstance(expected_version, str) or not re.fullmatch(r"[A-Za-z0-9._+\-]{1,160}", expected_version):
    raise RuntimeError("Missing or unsafe actual assembly metadata")

def get(base, path, params=None):
    if base not in ("http://localhost:5342", "http://localhost:16686", "http://localhost:9090"):
        raise ValueError("Unexpected local endpoint")
    url = base + path + ("?" + urllib.parse.urlencode(params) if params else "")
    with urllib.request.urlopen(url, timeout=12) as r:
        return json.load(r)

def safe_route(x):
    x = str(x).split("?", 1)[0]
    x = re.sub(r"[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}", "{guid}", x, flags=re.I)
    x = re.sub(r"/\d+(?=/|$)", "/{id}", x)
    return x if re.fullmatch(r"[a-zA-Z0-9_{}:/().*? -]{1,200}", x) and "@" not in x else "(redacted)"

def safe_text(x):
    x = str(x)
    return x if re.fullmatch(r"[A-Za-z0-9_.:\-/{}() ]{1,160}", x) and "@" not in x else "(redacted)"

def safe_hex(x):
    return str(x) if re.fullmatch(r"[0-9a-f]{32}",str(x),re.I) else None

def objects(obj):
    if isinstance(obj, dict):
        yield obj
        for v in obj.values():
            yield from objects(v)
    elif isinstance(obj, list):
        for v in obj:
            yield from objects(v)

def fields(event):
    result = dict(event)
    props = event.get("Properties", event.get("properties", {}))
    if isinstance(props,dict): result.update(props)
    if isinstance(props,list):
        for p in props:
            if isinstance(p,dict) and ("Name" in p or "name" in p):
                result[p.get("Name",p.get("name"))]=p.get("Value",p.get("value"))
    return {str(k).lower():v for k,v in result.items()}

def seq_record(req):
    correlation = req.get("correlationId")
    if not correlation or not re.fullmatch(r"(?:obs-)?[0-9a-f-]{36}",correlation,re.I):
        return {"error":"no correlation header"}
    for attempt in range(3):
        try:
            events = get("http://localhost:5342","/api/events/signal",{
                "filter":f"CorrelationId = '{correlation}' and SourceContext = 'Arquitectura.Host.Web.Middleware.AuditTrailMiddleware'",
                "count":"10","render":"true"})
            for obj in objects(events):
                f = fields(obj)
                msg = str(f.get("renderedmessage",""))
                # The query itself is exact; use structured fields, never persist RenderedMessage.
                if f.get("correlationid")==correlation and (msg.startswith("AUDIT:") or "durationms" in f):
                    status=f.get("statuscode")
                    if isinstance(status,str) and status.isdigit():status=int(status)
                    duration=f.get("durationms")
                    if isinstance(duration,str) and duration.isdigit():duration=int(duration)
                    trace=safe_hex(f.get("traceid",f.get("@tr","")))
                    ts=str(f.get("timestamp",f.get("@t","")))
                    return {"found":True,"correlationId":correlation,"traceId":trace,
                            "timestamp":ts if re.fullmatch(r"[0-9T:Z.+-]*",ts) else None,
                            "method":safe_text(f.get("method","")),
                            "route":safe_route(f.get("path","")),
                            "status":status if isinstance(status,int) else None,
                            "durationMs":duration if isinstance(duration,(int,float)) else None,
                            "auditRecord":True}
        except Exception:
            pass
        time.sleep(1)
    return {"found":False,"correlationId":correlation}

TAG_KEYS={"mediator.request","resul_tus.success","resul_tus.error_type","resul_tus.error_code","http.route","http.request.method","http.method","http.response.status_code","http.status_code","db.system","db.system.name","db.operation","db.operation.name","cache.system","lab.audit.correlation","otel.status_code","span.kind","error"}
def sanitized_span(span,processes):
    tags={x.get("key"):x.get("value") for x in span.get("tags",[]) if x.get("key") in TAG_KEYS}
    for k,v in list(tags.items()):
        if k=="http.route": tags[k]=safe_route(v)
        elif k=="lab.audit.correlation":tags[k]=safe_hex(v)
        elif isinstance(v,(bool,int,float)): pass
        else: tags[k]=safe_text(v)
    op=span.get("operationName","")
    # SQL/Redis raw operation text may include schema, payload or a cache key; redact unconditionally.
    if any(k in tags for k in ("db.system","db.system.name","db.operation","db.operation.name","cache.system")):
        op=("DB/cache "+str(tags.get("db.system.name",tags.get("db.system",tags.get("cache.system","operation"))))+" "+str(tags.get("db.operation.name",tags.get("db.operation","")))).strip()
    elif "http.route" in tags:
        op=str(tags.get("http.request.method",tags.get("http.method","HTTP")))+" "+tags["http.route"]
    elif op.startswith("mediator "):op=safe_text(op)
    elif re.search(r"outbox|hangfire|worker|export|notification",str(op),re.I):op=safe_text(op) if len(str(op)) < 100 and not re.search(r"\b(select|insert|update|delete)\b",str(op),re.I) else "(worker operation redacted)"
    else:op="(operation redacted)"
    refs=[{"refType":safe_text(r.get("refType","")),"traceId":safe_hex(r.get("traceID")),
           "spanId":str(r.get("spanID",""))} for r in span.get("references",[])
          if re.fullmatch(r"[0-9a-f]{16}",str(r.get("spanID","")),re.I)]
    process=processes.get(span.get("processID",""),{})
    resource={t["key"]:t["value"] for t in process.get("tags",[]) if t.get("key") in ("service.version","deployment.environment.name")}
    return {"spanId":str(span.get("spanID","")),"parentRefs":refs,"service":safe_text(process.get("serviceName","")),
            "serviceVersion":resource.get("service.version") if re.fullmatch(r"[A-Za-z0-9._+\-]{1,160}", str(resource.get("service.version",""))) else "(redacted)",
            "deploymentEnvironment":safe_text(resource.get("deployment.environment.name","")),"operation":safe_text(op),
            "startUnixUs":span.get("startTime"),"durationUs":span.get("duration"),"tags":tags}

def trace_record(traceid):
    if not safe_hex(traceid):return {"found":False}
    try:
        result=get("http://localhost:16686","/api/traces/"+traceid)
        traces=result.get("data",[])
        if not traces:return {"found":False,"traceId":traceid}
        trace=traces[0]
        spans=[sanitized_span(s,trace.get("processes",{})) for s in trace.get("spans",[])]
        return {"found":bool(spans),"traceId":traceid,"spans":spans}
    except Exception:return {"found":False,"traceId":traceid}

# Select actual business operations and all errors, rather than hundreds of polling/read duplicates.
# Keep complete sanitized browser request table separately.
selected={}
for req in data["requests"]:
    if not req.get("correlationId"):continue
    key=(req["action"],req["method"],req["path"],req["status"])
    if key not in selected: selected[key]=req
selected=list(selected.values())[:180]
with concurrent.futures.ThreadPoolExecutor(max_workers=8) as executor:
    seq=list(executor.map(seq_record,selected))
correlated=[]
for req,event in zip(selected,seq):
    actual=event.get("traceId")
    trace=actual or req.get("suppliedTraceId")
    correlated.append({"request":req,"seq":event,"traceLookupId":trace,"seqTraceMatchesSupplied":bool(actual and actual==req.get("suppliedTraceId"))})
ids=list(dict.fromkeys(x["traceLookupId"] for x in correlated if safe_hex(x["traceLookupId"])))
with concurrent.futures.ThreadPoolExecutor(max_workers=8) as executor:
    traces=list(executor.map(trace_record,ids))
traces={x.get("traceId"):x for x in traces if x.get("traceId")}
services=[]
try:services=[safe_text(x) for x in get("http://localhost:16686","/api/services").get("data",[])]
except Exception:pass
# Require honest, exact HTTP correlation for the current actual representative request set.
for row in correlated:
    req,event=row["request"],row["seq"]
    trace=traces.get(row["traceLookupId"],{})
    server=[span for span in trace.get("spans",[]) if span["tags"].get("span.kind")=="server"
            and span["service"]=="Arquitectura.Host"
            and span["tags"].get("http.response.status_code",span["tags"].get("http.status_code"))==req["status"]]
    if not (event.get("found") and row["seqTraceMatchesSupplied"] and event["status"]==req["status"]
            and len(server)==1 and server[0]["serviceVersion"]==expected_version
            and server[0]["deploymentEnvironment"]=="Development"):
        raise RuntimeError("A representative actual Seq/Jaeger correlation or service identity was not proven")
if not correlated:
    raise RuntimeError("No representative real request correlation")

# The SQL evidence records precisely the four outbox origins and the single filtered export.
# Only these origins count, regardless of unrelated background activity or polling volume.
wanted={}
audit_correlations={}
for row in data["notes"]["audit"]:
    match=re.fullmatch(r"00-([0-9a-f]{32})-([0-9a-f]{16})-[0-9a-f]{2}",row[8])
    if not match or not safe_hex(row[2]) or row[4]!="completed" or row[6]!="1":
        raise RuntimeError("Missing durable outbox origin/receipt")
    wanted[(match[1],match[2])]=("lab-request.outbox.consume",row[0])
    audit_correlations[(match[1],match[2])]=row[2]
for row in data["notes"]["export"]:
    match=re.fullmatch(r"00-([0-9a-f]{32})-([0-9a-f]{16})-[0-9a-f]{2}",row[5])
    if not match or row[0]!="Completed":
        raise RuntimeError("Missing durable export origin")
    wanted[(match[1],match[2])]=("datatable.export.consume","filtered-csv")
if len(wanted)!=5 or len(set(audit_correlations.values()))!=4:
    raise RuntimeError("Expected five distinct persisted HTTP origins and four independent audit correlations")

browser_trace_ids={r["suppliedTraceId"] for r in data["requests"] if r.get("suppliedTraceId")}
if any(trace_id not in browser_trace_ids for trace_id,span_id in wanted):
    raise RuntimeError("Persisted origin is not an actual instrumented browser request")
def tag(span,key):
    return next((t["value"] for t in span.get("tags",[]) if t.get("key")==key),None)

links={}
deadline=time.monotonic()+90
while time.monotonic()<deadline and set(links)!=set(wanted):
    for operation in ("lab-request.outbox.consume","datatable.export.consume"):
        try:
            candidates=get("http://localhost:16686","/api/traces",{"service":"Arquitectura.Host",
                           "operation":operation,"lookback":"1h","limit":"100"}).get("data",[])
            for trace in candidates:
                for span in trace.get("spans",[]):
                    if span.get("operationName")!=operation or tag(span,"span.kind")!="consumer":
                        continue
                    refs=span.get("references",[])
                    matches=[r for r in refs if (r.get("traceID"),r.get("spanID")) in wanted]
                    if not matches:
                        continue
                    ref=matches[0]
                    origin=(ref["traceID"],ref["spanID"])
                    if (len(refs)!=1 or ref.get("refType")!="FOLLOWS_FROM"
                            or span.get("traceID")==origin[0] or wanted[origin][0]!=operation):
                        raise RuntimeError("Persisted origin did not produce an independent consumer root")
                    worker_trace=safe_hex(span.get("traceID"))
                    worker_span=span.get("spanID","")
                    if not worker_trace or not re.fullmatch(r"[0-9a-f]{16}",worker_span):
                        raise RuntimeError("Invalid worker identity")
                    source_trace=traces.get(origin[0]) or trace_record(origin[0])
                    origins=[s for s in source_trace.get("spans",[]) if s["spanId"]==origin[1]
                             and s["tags"].get("span.kind")=="server" and s["service"]=="Arquitectura.Host"
                             and s["serviceVersion"]==expected_version]
                    if len(origins)==1:
                        audit_id=audit_correlations.get(origin)
                        # LabRequestCorrelation.Generate is an independent opaque server-generated
                        # GUID. SetEffective tags the committed correlation on the mediator activity.
                        # It is not the W3C trace ID, which comes from the actual local server span.
                        if audit_id is not None and not any(s["tags"].get("lab.audit.correlation")==audit_id
                                                           for s in source_trace.get("spans",[])):
                            raise RuntimeError("Persisted domain audit correlation absent from origin trace")
                        links.setdefault(origin,{})
                        links[origin][worker_trace]={"operation":operation,"action":wanted[origin][1],
                            "auditCorrelationId":audit_id,
                            "workerTraceId":worker_trace,"workerSpanId":worker_span,
                            "originTraceId":origin[0],"originSpanId":origin[1],
                            "referenceType":"FOLLOWS_FROM","originKind":"server","workerKind":"consumer"}
        except (OSError, KeyError):
            pass
    if set(links)!=set(wanted):
        time.sleep(3)
if set(links)!=set(wanted):
    raise RuntimeError("Not every persisted origin has an exported Jaeger worker link")
verified_links=[link for workers in links.values() for link in workers.values()]
if len({link["workerTraceId"] for link in verified_links})!=len(verified_links):
    raise RuntimeError("A worker root was reused between origins")
(out/"correlated-telemetry.json").write_text(json.dumps({"selectedRequests":len(selected),
    "seqAuditsFound":sum(x["seq"].get("found",False) for x in correlated),
    "jaegerTracesFound":sum(x.get("found",False) for x in traces.values()),"traceIdsQueried":len(ids),
    "services":services,"actualServiceVersion":expected_version,
    "correlations":correlated,"traces":traces,"verifiedPersistedOrigins":len(links),
    "verifiedWorkerLinks":verified_links,"unlinkedWorkerTraceCandidates":[]},indent=2))
# Actual scrape text is kept only in the runner temp directory; retain allowlisted metrics and labels.
METRIC=re.compile(r'^([a-zA-Z_:][\w:]*)\s*(\{.*?\})?\s+([-+\w.Ee]+)(?:\s.*)?$')
LABEL=re.compile(r'(\w+)="((?:\\.|[^"])*)"')
ALLOWED_LABELS={"http_route","http_request_method","http_response_status_code","outcome","error_type","le","gc_generation","generation","state","type","name"}
def metric_allowed(n):
    return n.startswith(("http_server_request_duration_seconds","resul_tus_result_","process_runtime_dotnet_","dotnet_","process_cpu_","process_working_set","process_memory"))
def parse_metrics(path):
    out={}
    if not path.exists():return out
    for line in path.read_text().splitlines():
        m=METRIC.match(line)
        if not m or not metric_allowed(m.group(1)):continue
        n=m.group(1)
        try:v=float(m.group(3))
        except ValueError:continue
        if not math.isfinite(v):continue
        labels={}
        for k,x in LABEL.findall(m.group(2) or ""):
            if k not in ALLOWED_LABELS:continue
            labels[k]=safe_route(x) if k=="http_route" else safe_text(x) if k!="le" else x
        key=(n,tuple(sorted(labels.items())))
        out[key]=out.get(key,0)+v
    return out

before=parse_metrics(tmp/"metrics-before.txt")
after=parse_metrics(tmp/"metrics-after.txt")
rows=[]
for key,v in sorted(after.items()):
    n,labels=key
    b=before.get(key,0)
    # Counter/histogram cumulative series and gauges are both reported explicitly.
    rows.append({"metric":n,"labels":dict(labels),"before":b if key in before else None,"after":v,"delta":v-b})
# Direct runtime/HTTP/Result snapshots are retained for baseline-compatible descriptive
# charts. The guarded PromQL dashboard evaluations and exact Result deltas are in
# result-comparison.json; do not reuse the original unguarded percentile expressions.
(out/"metrics-summary.json").write_text(json.dumps({
    "scope":"disposable stack, includes health/polling and fixture traffic where instrumented",
    "beforeSeries":len(before),"afterSeries":len(after),"rows":rows,
    "prometheusQueries":{},"guardedDashboardEvidence":"result-comparison.json",
    "warnings":["Prometheus estimates are separate from exact direct cumulative deltas.",
                "No baseline A/B overhead measurement."]},indent=2))
print(f"Sanitized evidence: {len(data['actions'])} actions, {len(data['requests'])} API responses, {sum(x['seq'].get('found',False) for x in correlated)} exact Seq audits, {sum(x.get('found',False) for x in traces.values())} Jaeger traces, {len(rows)} metric series.")
