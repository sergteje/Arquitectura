"""Disposable CI-only telemetry evidence; no raw events, headers, bodies, SQL text or tokens."""
import collections, concurrent.futures, json, math, os, pathlib, re, time, urllib.parse, urllib.request

if os.environ.get("OBS_DISPOSABLE") != "1" or os.environ.get("CI") != "true":
    raise SystemExit("Disposable CI only")
out = pathlib.Path(os.environ["OBS_EVIDENCE"])
tmp = pathlib.Path(os.environ["RUNNER_TEMP"])
out.mkdir(parents=True, exist_ok=True)
data = json.loads((out / "actions.json").read_text()) if (out / "actions.json").exists() else {"actions": [], "requests": [], "notes": {}}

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
                if (f.get("correlationid")==correlation or correlation in msg) and (msg.startswith("AUDIT:") or "durationms" in f):
                    status=f.get("statuscode")
                    if isinstance(status,str) and status.isdigit():status=int(status)
                    duration=f.get("durationms")
                    if isinstance(duration,str) and duration.isdigit():duration=int(duration)
                    trace=safe_hex(f.get("traceid",f.get("@tr","")))
                    ts=str(f.get("timestamp",f.get("@t","")))
                    return {"found":True,"correlationId":correlation,"traceId":trace,
                            "timestamp":ts if re.fullmatch(r"[0-9T:Z.+-]*",ts) else None,
                            "method":safe_text(f.get("method",req["method"])),
                            "route":safe_route(f.get("path",req["path"])),
                            "status":status if isinstance(status,int) else req["status"],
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
    refs=[{"refType":safe_text(r.get("refType","")),"spanId":str(r.get("spanID",""))} for r in span.get("references",[]) if re.fullmatch(r"[0-9a-f]{16}",str(r.get("spanID","")),re.I)]
    return {"spanId":str(span.get("spanID","")),"parentRefs":refs,"service":safe_text(processes.get(span.get("processID",""),{}).get("serviceName","")),"operation":safe_text(op),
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
# Inspect actual non-HTTP traces for optional async worker evidence. No claim of parent linkage.
workers=[]
for service in services:
    if service=="(redacted)":continue
    try:
        r=get("http://localhost:16686","/api/traces",{"service":service,"lookback":"1h","limit":"150"})
        for t in r.get("data",[]):
            t_id=safe_hex(t.get("traceID"))
            if not t_id or t_id in traces:continue
            spans=[sanitized_span(s,t.get("processes",{})) for s in t.get("spans",[])]
            if spans and any(re.search(r"worker|outbox|hangfire|notification|export",x["operation"],re.I) for x in spans):
                workers.append({"traceId":t_id,"spans":spans})
            if len(workers)>=12:break
    except Exception:pass
(out/"correlated-telemetry.json").write_text(json.dumps({"selectedRequests":len(selected),"seqAuditsFound":sum(x["seq"].get("found",False) for x in correlated),
    "jaegerTracesFound":sum(x.get("found",False) for x in traces.values()),"traceIdsQueried":len(ids),"services":services,
    "correlations":correlated,"traces":traces,"unlinkedWorkerTraceCandidates":workers},indent=2))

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
queries={
    "scrape_targets":"up{job=\"arquitectura-api\"}",
    "result_outcomes_5m":"sum by(outcome,error_type)(increase(resul_tus_result_outcomes_total[5m]))",
    "http_status_5m":"sum by(http_response_status_code)(increase(http_server_request_duration_seconds_count[5m]))",
    "result_p50_seconds":"histogram_quantile(0.50,sum by(le)(rate(resul_tus_result_duration_seconds_bucket[5m])))",
    "result_p95_seconds":"histogram_quantile(0.95,sum by(le)(rate(resul_tus_result_duration_seconds_bucket[5m])))",
    "result_p99_seconds":"histogram_quantile(0.99,sum by(le)(rate(resul_tus_result_duration_seconds_bucket[5m])))",
    "http_p95_by_route_seconds":"histogram_quantile(0.95,sum by(le,http_route)(rate(http_server_request_duration_seconds_bucket[5m])))"}
prom={}
for label,q in queries.items():
    try:
        r=get("http://localhost:9090","/api/v1/query",{"query":q})
        results=[]
        for item in r.get("data",{}).get("result",[]):
            l={k:(safe_route(v) if k=="http_route" else safe_text(v)) for k,v in item.get("metric",{}).items() if k in ALLOWED_LABELS|{"instance","job"}}
            v=item.get("value",[])
            results.append({"labels":l,"unixSeconds":v[0] if v else None,"value":v[1] if len(v)>1 else None})
        prom[label]={"query":q,"result":results}
    except Exception:prom[label]={"query":q,"error":"query unavailable"}
(out/"metrics-summary.json").write_text(json.dumps({"scope":"disposable stack, includes health/polling and fixture traffic where instrumented","beforeSeries":len(before),"afterSeries":len(after),
    "rows":rows,"prometheusQueries":prom,"warnings":["Prometheus 5m increase/rate extrapolates sparse short lab samples; use direct cumulative deltas for exact counts.","Histogram quantiles only if buckets actually exist; insufficient series/NaN is not zero latency.","No baseline A/B overhead measurement."]},indent=2))
print(f"Sanitized evidence: {len(data['actions'])} actions, {len(data['requests'])} API responses, {sum(x['seq'].get('found',False) for x in correlated)} exact Seq audits, {sum(x.get('found',False) for x in traces.values())} Jaeger traces, {len(rows)} metric series.")
