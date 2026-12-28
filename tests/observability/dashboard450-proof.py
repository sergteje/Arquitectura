"""Actual disposable dashboard/alert proof. Never emits auth material, raw logs or payloads."""
import base64
import collections
import datetime as dt
import http.client
import json
import math
import os
import pathlib
import re
import secrets
import socket
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

API = "http://localhost:8080"
PROM = "http://localhost:9090"
GRAFANA = "http://localhost:3000"
JAEGER = "http://localhost:16686"
COUNTER = "resul_tus_result_outcomes_total"
HIST = "resul_tus_result_duration_seconds_count"
HTTP_COUNT = "http_server_request_duration_seconds_count"
SEL = 'job="arquitectura-api",instance="api:8080"'
EXPECTED = {"None", "Failure", "Validation", "NotFound", "Conflict", "Unauthorized", "Forbidden", "Timeout", "Cancelled", "Unexpected", "Unknown"}
LINE = re.compile(r'^([a-zA-Z_:][\w:]*)\s*(\{.*?\})?\s+([-+\w.Ee]+)(?:\s.*)?$')
LABEL = re.compile(r'(\w+)="((?:\\.|[^"])*)"')
ALLOWED_LABELS = {"job", "instance", "outcome", "error_type", "http_route", "http_response_status_code", "le"}

def require(ok, message):
    if not ok:
        raise RuntimeError(message)

def read(base, path, *, params=None, payload=None, token=None, method=None, timeout=30):
    require(base in (API, PROM, GRAFANA, JAEGER), "Disposable local endpoint only")
    headers = {"Accept":"application/json"}
    if payload is not None:
        headers["Content-Type"] = "application/json"
    if token:
        headers["Authorization"] = "Bearer " + token
    if base == GRAFANA:
        headers["Authorization"] = "Basic " + base64.b64encode(("admin:"+os.environ["GF_SECURITY_ADMIN_PASSWORD"]).encode()).decode()
    url = base + path + ("?" + urllib.parse.urlencode(params) if params else "")
    request = urllib.request.Request(url, data=json.dumps(payload).encode() if payload is not None else None, headers=headers, method=method)
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            return response.status, response.read()
    except urllib.error.HTTPError as error:
        return error.code, b""

def direct():
    status, data = read(API, "/metrics")
    require(status == 200, "Real API scrape unavailable")
    counters, duration, code_counts = {}, {}, collections.defaultdict(float)
    for line in data.decode().splitlines():
        match = LINE.match(line)
        if not match or match[1] not in (COUNTER, HIST, HTTP_COUNT):
            continue
        labels = dict(LABEL.findall(match[2] or ""))
        value=float(match[3])
        require(math.isfinite(value) and value>=0, "Invalid metric sample")
        if match[1] == HTTP_COUNT:
            code_counts[(labels.get("http_route", ""), labels.get("http_response_status_code", ""))] += value
            continue
        series = labels.get("outcome"), labels.get("error_type")
        require(series == ("success",None) or series[0]=="failure" and series[1] in EXPECTED, "Unexpected Result dimensions")
        require(set(labels) <= {"outcome","error_type","otel_scope_name","otel_scope_version"}, "Unexpected counter label")
        mapping = counters if match[1]==COUNTER else duration
        require(series not in mapping, "Duplicate Result series")
        mapping[series]=value
    return counters,duration,code_counts

def assert_seed():
    counters,duration,_=direct()
    require(set(counters)=={("success",None)}|{("failure",c) for c in EXPECTED}, "Add(0) did not create exactly 12 declared counter dimensions")
    require(all(v==0 for v in counters.values()), "Startup counters already include outcomes; cannot assert zero initialization")
    require(sum(duration.values())==0, "Startup recorded fabricated duration observations")
    return counters,duration

def prom(query, *, timestamp=None, grafana=False):
    base=GRAFANA if grafana else PROM
    path="/api/datasources/proxy/uid/prometheus/api/v1/query" if grafana else "/api/v1/query"
    params={"query":query}
    if timestamp is not None:
        params["time"]=str(timestamp)
    status, raw=read(base,path,params=params)
    require(status==200, "Prometheus or Grafana proxy query failed")
    result=json.loads(raw)
    require(result["status"]=="success", "Prometheus query rejected")
    return result["data"]["result"]

def samples(query, timestamp=None, grafana=False):
    rows=prom(query,timestamp=timestamp,grafana=grafana)
    # Strictly allowlist label fields in evidence; no trace/user/token or arbitrary text.
    return sorted([{"labels":{k:str(v) for k,v in row["metric"].items() if k in ALLOWED_LABELS},
        "value":float(row["value"][1]) if math.isfinite(float(row["value"][1])) else str(row["value"][1])}
        for row in rows],key=lambda row:json.dumps(row["labels"],sort_keys=True))

def wait_scrape(previous=0, require_zero=False):
    deadline=time.monotonic()+70
    while time.monotonic()<deadline:
        rows=prom('timestamp('+COUNTER+'{'+SEL+'})')
        if len(rows)==12:
            minimum=min(float(row["value"][1]) for row in rows)
            if minimum>previous:
                if not require_zero or all(float(row["value"][1])==0 for row in prom(COUNTER+'{'+SEL+'}')):
                    return minimum
        time.sleep(2)
    raise RuntimeError("Prometheus did not independently scrape all 12 Result counter dimensions")

def wait_up(expected):
    deadline=time.monotonic()+70
    while time.monotonic()<deadline:
        rows=prom('up{'+SEL+'}')
        if len(rows)==1 and float(rows[0]["value"][1])==expected:
            return
        time.sleep(2)
    raise RuntimeError("Required scrape target state did not change")

def actual_dashboard():
    status,raw=read(GRAFANA,"/api/dashboards/uid/arq-results")
    require(status==200,"Provisioned Grafana dashboard unavailable")
    dashboard=json.loads(raw)["dashboard"]
    require(dashboard["uid"]=="arq-results" and len(dashboard["panels"])==14, "Unexpected dashboard definition")
    return dashboard

def dashboard_values():
    dashboard=actual_dashboard()
    now=time.time()
    evidence={}
    for panel in dashboard["panels"]:
        if panel["type"]!="stat":
            continue
        data=[]
        for target in panel["targets"]:
            require(target.get("instant") and not target.get("range"), "Headline stat does not use a current instant query")
            expr=target["expr"].replace("$api_instance","api:8080")
            direct_rows=samples(expr,now)
            grafana_rows=samples(expr,now,True)
            require(direct_rows==grafana_rows, "Grafana's actual Prometheus datasource returned different results")
            data.append({"legend":target.get("legendFormat"),"samples":direct_rows})
        evidence[str(panel["id"])]=data
    return {"timestamp":now,"statPanels":evidence}

def counter_json(values):
    return {outcome+("/"+error if error else ""):value for (outcome,error),value in values.items()}

def actual(actions,name,path,expected,*,payload=None,token=None,method=None):
    status,data=read(API,path,payload=payload,token=token,method=method)
    require(status==expected, f"Real {name} HTTP {status}, expected {expected}")
    actions.append({"operation":name,"httpStatus":status})
    return json.loads(data) if data else None

def sql(command, *, asynchronous=False):
    args=["docker","exec",os.environ["CI_SQL_CONTAINER"],"/opt/mssql-tools18/bin/sqlcmd",
          "-S","localhost","-U","sa","-P",os.environ["SA_PASSWORD"],"-C","-d","Arquitectura","-b","-h","-1","-W","-Q",command]
    if asynchronous:
        return subprocess.Popen(args,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
    result=subprocess.run(args,capture_output=True,text=True,timeout=30)
    require(result.returncode==0,"Disposable SQL fixture operation failed")
    return result.stdout.strip()

def sql_count(command):
    return int(sql("SET NOCOUNT ON; "+command).splitlines()[0].strip())

def cancel_weather(token,body):
    # Hold a real SQL table X lock; only cancel after observing an actual blocked request.
    lock=sql("SET NOCOUNT ON; BEGIN TRANSACTION; SELECT TOP(1) Id FROM dbo.WeatherForecasts WITH(TABLOCKX,HOLDLOCK); WAITFOR DELAY '00:00:18'; ROLLBACK TRANSACTION;",asynchronous=True)
    data=json.dumps(body).encode()
    client=None
    observed=False
    trace_id=secrets.token_hex(16)
    span_id=secrets.token_hex(8)
    try:
        query="SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_associated_entity_id=OBJECT_ID('dbo.WeatherForecasts') AND resource_type='OBJECT' AND request_mode='X' AND request_status='GRANT'"
        deadline=time.monotonic()+8
        while time.monotonic()<deadline:
            if sql_count(query)>0: break
            time.sleep(.25)
        else: raise RuntimeError("Actual SQL lock not observed")
        client=socket.create_connection(("localhost",8080),timeout=10)
        head=f"POST /api/weatherforecast/ HTTP/1.1\r\nHost: localhost:8080\r\nAuthorization: Bearer {token}\r\ntraceparent: 00-{trace_id}-{span_id}-01\r\nContent-Type: application/json\r\nContent-Length: {len(data)}\r\nConnection: close\r\n\r\n".encode()
        client.sendall(head+data)
        wait_query="""SELECT COUNT(*) FROM sys.dm_exec_requests r WHERE r.blocking_session_id IN (
            SELECT request_session_id FROM sys.dm_tran_locks WHERE resource_associated_entity_id=OBJECT_ID('dbo.WeatherForecasts')
            AND resource_type='OBJECT' AND request_mode='X' AND request_status='GRANT')"""
        deadline=time.monotonic()+8
        while time.monotonic()<deadline:
            if sql_count(wait_query)>0:
                observed=True;break
            time.sleep(.25)
        require(observed,"Cancellation proof failed to observe actual blocked SQL request")
        client.shutdown(socket.SHUT_RDWR)
        client.close();client=None
    finally:
        if client:
            client.close()
        lock.wait(timeout=30)
    return observed,trace_id

def cancellation_trace(trace_id):
    # Fetch only exact own trace, redact all other tags/body/SQL/log values.
    deadline=time.monotonic()+30
    while time.monotonic()<deadline:
        status,raw=read(JAEGER,"/api/traces/"+trace_id)
        if status==200:
            results=[]
            for trace in json.loads(raw).get("data",[]):
                for span in trace.get("spans",[]):
                    tags={t["key"]:t["value"] for t in span.get("tags",[])}
                    if tags.get("mediator.request")=="CreateWeatherForecastCommand":
                        results.append({"spanId":span["spanID"],"operation":span["operationName"],
                            "success":tags.get("resul_tus.success"),"errorType":tags.get("resul_tus.error_type"),
                            "errorCode":tags.get("resul_tus.error_code")})
            if results:
                return {"traceId":trace_id,"mediatorSpans":results}
        time.sleep(2)
    return {"traceId":trace_id,"mediatorSpans":[],"note":"No exact cancelled mediator span observed; no inference made."}

def capture(phase):
    browser=pathlib.Path(os.environ["OBS_BROWSER_DIR"])
    subprocess.run(["node","dashboard450-screenshot.mjs",phase],cwd=browser,check=True)

def main():
    require(os.environ.get("OBS_DISPOSABLE")=="1" and os.environ.get("CI")=="true","Disposable CI only")
    out=pathlib.Path(os.environ["OBS_EVIDENCE"])
    phase=sys.argv[1]
    require(phase in ("idle","workload","down","down-visual","reset"),"Unknown phase")
    if phase=="idle":
        counters,duration=assert_seed()
        first=wait_scrape(require_zero=True)
        second=wait_scrape(first,require_zero=True)
        require(second-first>=14,"Need two independent Prometheus scrapes before any outcome")
        # Query at current wall time; evaluating one second in the past can exclude the
        # just-observed second scrape, leaving rate() with only its first sample.
        deadline=time.monotonic()+40
        while True:
            values=dashboard_values()
            stats=values["statPanels"]
            if stats["2"][0]["samples"]:
                break
            require(time.monotonic()<deadline,"Idle rate still missing after independent scrapes")
            time.sleep(2)
        for id in ("1","8","9","3"):
            require(all(not target["samples"] for target in stats[id]),"Idle headline ratio/latency falsely reports a value")
        require(stats["2"][0]["samples"][0]["value"]==0,"Idle rate should be measured zero")
        result={"phase":phase,"directCounters":counter_json(counters),"histogramObservationCount":sum(duration.values()),
                "scrapeTimestamps":[first,second],"dashboard":values}
    elif phase=="workload":
        before,beforehist,beforehttp=direct()
        require(all(v==0 for v in before.values()),"Measured workload did not begin at zero")
        actions=[]
        secret="Fixture-"+secrets.token_hex(16)+"!7a"
        email="obs450-"+secrets.token_hex(12)+"@example.invalid"
        auth=actual(actions,"register","/api/auth/register",201,payload={"email":email,"password":secret,"firstName":"Proof","lastName":"Fixture"})
        token=auth.get("accessToken")
        require(bool(token),"Disposable account not authenticated")
        actual(actions,"invalid login","/api/auth/login",400,payload={"email":"invalid","password":""})
        tomorrow=(dt.datetime.now(dt.timezone.utc).date()+dt.timedelta(days=1)).isoformat()
        body={"date":tomorrow,"temperatureC":20,"summary":"proof450 weather fixture"}
        created=actual(actions,"create forecast","/api/weatherforecast/",201,payload=body,token=token)
        path="/api/weatherforecast/"+str(created["id"])
        updated=actual(actions,"update forecast",path,200,payload={**body,"summary":"proof450 updated fixture","expectedVersion":created["version"]},token=token,method="PUT")
        actual(actions,"stale forecast version",path,409,payload={**body,"expectedVersion":created["version"]},token=token,method="PUT")
        actual(actions,"delete forecast",path+"?expectedVersion="+updated["version"],204,token=token,method="DELETE")
        actual(actions,"not found forecast",path,404,token=token)
        for _ in range(16):
            actual(actions,"weather read","/api/weatherforecast/?page=1&pageSize=10",200,token=token)
        # Actual request cancellation (client abort), not a manufactured Cancelled Result value.
        cb,_,chttp=direct()
        blocked,cancel_trace_id=cancel_weather(token,{**body,"summary":"proof450 cancellation fixture"})
        time.sleep(2)
        ca,_,cahttp=direct()
        cancellation={"observedSqlBlocking":blocked,
            "resultDeltasByCategory":counter_json({k:v-cb[k] for k,v in ca.items() if v!=cb[k]}),
            "cancelledResultDelta":ca[("failure","Cancelled")]-cb[("failure","Cancelled")],
            "httpStatusDeltas":{route+" / "+code:v-chttp.get((route,code),0) for (route,code),v in cahttp.items() if v!=chttp.get((route,code),0) and route.startswith("/api/")},
            "http499Delta":sum(v-chttp.get(k,0) for k,v in cahttp.items() if k[1]=="499"),
            "writtenRows":sql_count("SELECT COUNT(*) FROM dbo.WeatherForecasts WHERE Summary=N'proof450 cancellation fixture'"),
            "actualTrace":cancellation_trace(cancel_trace_id)}
        # Real database fault injection: rename only the disposable create procedure, then restore.
        pre_fault,_,_=direct()
        sql("EXEC sys.sp_rename N'dbo.WeatherForecast_Create',N'WeatherForecast_Create_Proof450';")
        try:
            actual(actions,"technical SQL procedure missing","/api/weatherforecast/",500,payload=body,token=token)
        finally:
            sql("EXEC sys.sp_rename N'dbo.WeatherForecast_Create_Proof450',N'WeatherForecast_Create';")
        after,afterhist,afterhttp=direct()
        require(after[("failure","Validation")]-before[("failure","Validation")]==1,"Expected first Validation not counted")
        require(after[("failure","Conflict")]-before[("failure","Conflict")]==1,"Expected first Conflict not counted")
        require(after[("failure","NotFound")]-before[("failure","NotFound")]==1,"Expected first NotFound not counted")
        fault_deltas=counter_json({k:v-pre_fault[k] for k,v in after.items() if v!=pre_fault[k]})
        # Client cancellation can itself produce a classified SQL failure. The separate
        # snapshot is required to attribute only the actual missing-procedure failure.
        (out/"workload-direct.json").write_text(json.dumps({"actions":actions,"cancellation":cancellation,
            "technicalFaultResultDeltas":fault_deltas,"directCounters":counter_json(after),
            "histogramObservationCount":sum(afterhist.values())},indent=2,allow_nan=False)+"\n")
        require(fault_deltas=={"failure/Unexpected":1.0},"Actual technical SQL fault did not generate exactly one Unexpected Result")
        require(sum(afterhist.values())-sum(beforehist.values())==sum(after.values())-sum(before.values()),"Actual outcome/duration counts disagree")
        first=wait_scrape(time.time()-1)
        second=wait_scrape(first)
        values=dashboard_values();stats=values["statPanels"]
        require(stats["1"][0]["samples"][0]["value"]>0 and stats["8"][0]["samples"][0]["value"]>0,"First technical/expected event has vanished from Prometheus rate")
        require(stats["9"][0]["samples"][0]["value"]>=0,"Cancellation ratio missing after actual traffic")
        # No fake startup histogram. First sampled series lose initial observations; the
        # actual guard should suppress unstable cold histogram p50/p95 when coverage is inadequate.
        cold_hist=stats["10"][0]["samples"][0]["value"] if stats["10"][0]["samples"] else 0
        cold_outcomes=stats["10"][1]["samples"][0]["value"]
        require(cold_hist<10 or cold_hist/cold_outcomes<0.8,"Cold fixture unexpectedly had adequate sample coverage")
        require(all(not target["samples"] for target in stats["3"]),"Cold incomplete histogram falsely shows a percentile")
        # No raw response stored, only actual observed quantities.
        result={"phase":phase,"actions":actions,"cancellation":cancellation,"technicalFaultResultDeltas":fault_deltas,"directCounters":counter_json(after),
            "histogramObservationCount":sum(afterhist.values()),"scrapeTimestamps":[first,second],
            "prometheusFirstFailureIncrease":{name:samples(f'increase({COUNTER}{{{SEL},outcome="failure",error_type="{name}"}}[5m])') for name in ("Validation","Conflict","NotFound","Unexpected","Cancelled")},
            "dashboard":values}
        for name in ("Validation","Conflict","NotFound","Unexpected"):
            require(result["prometheusFirstFailureIncrease"][name][0]["value"]>0, "A seeded first failure was not visible in increase")
        (out/"cold.json").write_text(json.dumps(result,indent=2,allow_nan=False)+"\n")
        capture("cold")
        warm_actions=[]
        # Repeat the already-observed success dimension. 120 real reads make the retained
        # sampled histogram count large enough despite the initial 25 cold outcomes.
        for _ in range(120):
            actual(warm_actions,"warm weather read","/api/weatherforecast/?page=1&pageSize=10",200,token=token)
        warm_after,warm_hist,_=direct()
        require(warm_after[("success",None)]-after[("success",None)]==120,"Warm reads did not record exactly 120 successes")
        require(sum(warm_hist.values())-sum(afterhist.values())==120,"Warm reads did not record 120 actual durations")
        warm_first=wait_scrape(time.time()-1)
        warm_second=wait_scrape(warm_first)
        warm_values=dashboard_values();warm_stats=warm_values["statPanels"]
        observed=warm_stats["10"][0]["samples"][0]["value"]
        estimated=warm_stats["10"][1]["samples"][0]["value"]
        require(observed>=10 and observed/estimated>=0.8,"Warm measured histogram sample coverage still insufficient")
        require(all(target["samples"] and isinstance(target["samples"][0]["value"],(int,float))
                    for target in warm_stats["3"]),"Warm valid histogram quantiles unavailable")
        result={"phase":"warm","actions":warm_actions,"directCounters":counter_json(warm_after),
                "histogramObservationCount":sum(warm_hist.values()),"sampledHistogramEstimate":observed,
                "estimatedOutcomeCount":estimated,"sampleCoverageRatio":observed/estimated,
                "scrapeTimestamps":[warm_first,warm_second],"dashboard":warm_values}
        (out/"warm.json").write_text(json.dumps(result,indent=2,allow_nan=False)+"\n")
    elif phase in ("down","down-visual"):
        wait_up(0)
        values=dashboard_values()
        for id in ("1","2","3","8","9","10"):
            require(all(not target["samples"] for target in values["statPanels"][id]),"Down target falsely reports current application metrics")
        require(values["statPanels"]["11"][0]["samples"][0]["value"]==0,"Down target scrape indicator missing")
        if phase=="down":
            deadline=time.monotonic()+175
            state=""
            while time.monotonic()<deadline:
                status,raw=read(PROM,"/api/v1/alerts")
                if status==200:
                    state=next((item["state"] for item in json.loads(raw)["data"]["alerts"] if item["labels"].get("alertname")=="ArquitecturaApiScrapeUnavailable"),"")
                    if state=="firing":break
                time.sleep(5)
            require(state=="firing","Actual local scrape alert did not fire after outage threshold")
            result={"phase":phase,"alert":"ArquitecturaApiScrapeUnavailable","state":state,"dashboard":values}
        else:
            result={"phase":phase,"dashboard":values,"note":"Visual recapture only; exact unchanged alert tested firing in V4 run 52352678520."}
    else:
        counters,duration=assert_seed()
        first=wait_scrape(time.time()-1,require_zero=True)
        second=wait_scrape(first,require_zero=True)
        resets=samples(f'sum(resets({COUNTER}{{{SEL}}}[5m]))')
        require(resets and resets[0]["value"]>0,"Prometheus did not detect actual counter reset")
        result={"phase":phase,"directCounters":counter_json(counters),"histogramObservationCount":sum(duration.values()),
                "scrapeTimestamps":[first,second],"actualCounterResets":resets,
                "note":"Previous samples still inside the current 5m window may contribute to rate after a reset; direct fresh process counters are zero."}
    (out/(phase+".json")).write_text(json.dumps(result,indent=2,allow_nan=False)+"\n")
    print(f"Actual dashboard proof {phase}: verified")

if __name__=="__main__":
    main()
