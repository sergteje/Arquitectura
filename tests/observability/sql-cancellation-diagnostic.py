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


def main():
    require(os.environ.get("CANCEL_DIAGNOSTIC_DISPOSABLE")=="1" and os.environ.get("CI")=="true","Disposable CI only")
    out=pathlib.Path(os.environ["CANCEL_DIAGNOSTIC_EVIDENCE"])
    status, raw=read(API, "/api/auth/register", payload={
        "email":"cancel-diag-"+secrets.token_hex(12)+"@example.invalid",
        "password":"Fixture-"+secrets.token_hex(16)+"!7a",
        "firstName":"Proof","lastName":"Fixture"})
    require(status==201,"Disposable register failed")
    token=json.loads(raw).get("accessToken")
    require(bool(token),"Disposable account not authenticated")
    body={"date":(dt.datetime.now(dt.timezone.utc).date()+dt.timedelta(days=1)).isoformat(),
          "temperatureC":20,"summary":"cancel diagnostic fixture"}
    blocked, trace=cancel_weather(token,body)
    written=sql_count("SELECT COUNT(*) FROM dbo.WeatherForecasts WHERE Summary=N'cancel diagnostic fixture'")
    require(blocked and written==0,"Actual client abort was not blocked or unexpectedly wrote a forecast")
    # Read only exact own trace and exact safe structured mapper marker. Never export raw log lines.
    evidence=cancellation_trace(trace)
    require(len(evidence["mediatorSpans"])==1,"Expected exact mediator cancellation observation")
    fields={"type","number","errors","callerCancelled","elapsedMs","traceId","code"}
    deadline=time.monotonic()+15
    markers=[]
    while time.monotonic()<deadline:
        logs=subprocess.run(["docker","compose","logs","--no-color","--no-log-prefix","api"],
            capture_output=True,text=True,timeout=10)
        require(logs.returncode==0,"Disposable API logs unavailable")
        markers=[]
        for line in logs.stdout.splitlines():
            if "CANCEL_DIAGNOSTIC " not in line: continue
            try: value=json.loads(line.split("CANCEL_DIAGNOSTIC ",1)[1])
            except (ValueError,TypeError): continue
            if value.get("traceId")!=trace: continue
            require(set(value)==fields,"Unexpected diagnostic dimensions")
            require(re.fullmatch(r"[A-Za-z0-9_.+]{1,160}",value["type"]) is not None,"Unexpected exception type")
            require(value["number"] is None or type(value["number"]) is int,"Unexpected SQL primary number")
            require(value["errors"] is None or all(set(e)=={"number","severity","state"} and all(type(x) is int for x in e.values()) for e in value["errors"]),"Unexpected SQL error dimensions")
            require(type(value["callerCancelled"]) is bool and type(value["elapsedMs"]) in (int,float) and math.isfinite(value["elapsedMs"]) and value["elapsedMs"]>=0,"Unexpected diagnostic scalar")
            require(re.fullmatch(r"[A-Z0-9_]{1,80}",value["code"]) is not None,"Unexpected Result code")
            markers.append(value)
        if markers: break
        time.sleep(1)
    require(len(markers)==1,"Exact mapper diagnostic missing or duplicated")
    require(markers[0]["code"]==evidence["mediatorSpans"][0]["errorCode"],"Mapper and mediator classifications differed")
    result={"actualBlocked":blocked,"writtenRows":written,"actualTrace":evidence,"mapper":markers[0]}
    (out/"http-mapper.json").write_text(json.dumps(result,indent=2))
    print("CANCEL DIAGNOSTIC HTTP PASS")

if __name__=="__main__":
    main()
