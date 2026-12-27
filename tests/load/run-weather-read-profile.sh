#!/usr/bin/env bash
# Called only by the audited manual disposable workflow. Captures numeric/categorical diagnostics, never raw API/k6 logs.
set -euo pipefail
[[ "${K6_DISPOSABLE_LAB:-}" == 1 && "${K6_NO_USAGE_REPORT:-}" == true ]]
[[ "${LAB_ROWS:-}" =~ ^(100000|1000000|10000000)$ ]]
[[ "${LAB_MODE:-}" =~ ^(smoke|legacy-ramp|rampup|load|stress|spike|soak|soak-long|breakpoint|scale|mixed|mixed-long)$ ]]
[[ "${LAB_STAGE:-}" =~ ^(main|step-1|step-2|step-5|step-10|step-20|step-40)$ ]]
[[ "${CI_SQL_CONTAINER:-}" =~ ^[0-9a-f]{12,64}$ ]]
results="$RUNNER_TEMP/k6-results"
prefix="$results/$LAB_MODE-$LAB_STAGE"
mkdir -p "$results"
sql() { timeout --kill-after=2s 12s docker exec -i -e SQLCMDPASSWORD "$CI_SQL_CONTAINER" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -d Arquitectura -I -b -r1 -h -1 -W -s '|' -t 8 "$@"; }
# Independent session scoped to this disposable SQL instance; no user database/production endpoint.
if ! sql -Q "IF EXISTS (SELECT 1 FROM sys.server_event_sessions WHERE name='k6_lab_contention') DROP EVENT SESSION k6_lab_contention ON SERVER;
CREATE EVENT SESSION k6_lab_contention ON SERVER
 ADD EVENT sqlserver.xml_deadlock_report,
 ADD EVENT sqlserver.error_reported(WHERE ([error_number]=(1205) OR [error_number]=(1222))),
 ADD EVENT sqlserver.attention
 ADD TARGET package0.ring_buffer(SET max_memory=4096)
 WITH (MAX_MEMORY=4096 KB,EVENT_RETENTION_MODE=ALLOW_SINGLE_EVENT_LOSS,MAX_DISPATCH_LATENCY=1 SECONDS);
ALTER EVENT SESSION k6_lab_contention ON SERVER STATE=START;" >/dev/null 2>"$RUNNER_TEMP/k6-xe-start.err"; then
  printf 'xe_capture_unavailable\n' > "$prefix-xe-status.txt"
  grep -E '^Msg [0-9]+, Level [0-9]+, State [0-9]+' "$RUNNER_TEMP/k6-xe-start.err" || true
else
  printf 'xe_capture_started\n' > "$prefix-xe-status.txt"
fi
snapshot_file() {
  local name="$1" script="$2" tmp="$prefix-$1.tmp"
  if sql < "$GITHUB_WORKSPACE/tests/load/$script" > "$tmp" 2>"$RUNNER_TEMP/k6-snapshot.err"; then
    mv "$tmp" "$prefix-$name.txt"
  else
    rm -f "$tmp"
    printf 'capture_unavailable\n' > "$prefix-$name.txt"
    printf '%s: capture_unavailable\n' "$name"
    grep -E '^Msg [0-9]+, Level [0-9]+, State [0-9]+' "$RUNNER_TEMP/k6-snapshot.err" || true
  fi
}
snapshot() {
  snapshot_file "$1" weather-sql-snapshot.sql
  snapshot_file "$1-xe" weather-xe-snapshot.sql
}
snapshot before
offset=$(wc -c < "$RUNNER_TEMP/k6-api.log")
df -Pk / | tail -1 | awk '{print $4}' > "$prefix-disk-before-kib.txt"
[[ $(cat "$prefix-disk-before-kib.txt") -ge 2097152 ]] || { echo 'Disk safety cap reached before workload'; exit 1; }
# k6 output is private temp; only its allowlisted summary JSON and categorical result are persisted.
cd "$results"
set +e
script=weather-read-profiles.k6.js
command_mode="$LAB_MODE"
if [[ "$LAB_MODE" == smoke || "$LAB_MODE" == legacy-ramp ]]; then
  script=weather-grid.k6.js
  [[ "$LAB_MODE" == smoke ]] || command_mode=load
elif [[ "$LAB_MODE" == mixed || "$LAB_MODE" == mixed-long ]]; then
  script=weather-mixed.k6.js
fi
# Only endurance/mixed profiles capture time-series; raw k6 stream is private and deleted.
raw="$RUNNER_TEMP/k6-$LAB_MODE-$LAB_STAGE-raw.json"
series=false
case "$LAB_MODE" in soak-long|mixed|mixed-long) series=true ;; esac
args=()
if [[ "$series" == true ]]; then
  args+=(--out "json=$raw")
  date -u +%s.%N > "$prefix-launch-epoch.txt"
fi
LAB_MODE="$command_mode" timeout --kill-after=10s 1100s "$RUNNER_TEMP/k6" run --no-usage-report "${args[@]}" "$GITHUB_WORKSPACE/tests/load/$script" > "$RUNNER_TEMP/k6-$LAB_MODE-$LAB_STAGE.log" 2>&1 &
k6pid=$!
set -e
sample() {
  local next_sql=$(($(date +%s)+60)) snapshot_at=0
  while kill -0 "$k6pid" 2>/dev/null; do
    now=$(date -u +%FT%TZ)
    disk=$(df -Pk / | tail -1 | awk '{print $4}')
    mem=$(awk '/^MemAvailable:/{print $2}' /proc/meminfo)
    cpu=$(awk '/^cpu /{print $2"|"$3"|"$4"|"$5"|"$6"|"$7"|"$8}' /proc/stat)
    dockerstats=$(timeout 8s docker stats --no-stream --format '{{.CPUPerc}}|{{.MemUsage}}' "$CI_SQL_CONTAINER" 2>/dev/null || true)
    blocking=$(sql -Q 'SET NOCOUNT ON; SELECT COUNT_BIG(*) FROM sys.dm_exec_requests WHERE database_id=DB_ID() AND blocking_session_id>0;' 2>/dev/null | tr -d '[:space:]' || true)
    [[ "$blocking" =~ ^[0-9]+$ ]] || blocking=unavailable
    printf '%s|%s|%s|%s|%s|%s\n' "$now" "$disk" "$mem" "$cpu" "${dockerstats:-unavailable}" "$blocking" >> "$prefix-resources.txt"
    if [[ "$series" == true ]]; then
      epoch=$(date +%s)
      if ((epoch >= next_sql)); then
        snapshot_at=$((snapshot_at+1))
        snapshot_file "window-$(printf '%03d' "$snapshot_at")-sql" weather-sql-snapshot.sql
        next_sql=$((epoch+60))
      fi
      raw_bytes=$(stat -c '%s' "$raw" 2>/dev/null || echo 0)
      if ((raw_bytes > 268435456)); then
        printf 'raw_series_cap\n' > "$prefix-stop.txt"
        kill -TERM "$k6pid" 2>/dev/null || true
        break
      fi
      if ((mem < 524288)); then
        printf 'host_memory_cap\n' > "$prefix-stop.txt"
        kill -TERM "$k6pid" 2>/dev/null || true
        break
      fi
    fi
    if ((disk < 2097152)); then
      printf 'disk_cap\n' > "$prefix-stop.txt"
      kill -TERM "$k6pid" 2>/dev/null || true
      break
    fi
    sleep 5
  done
}
printf 'utc|disk_available_kib|host_mem_available_kib|host_cpu_user_ticks|host_cpu_nice_ticks|host_cpu_system_ticks|host_cpu_idle_ticks|host_cpu_iowait_ticks|host_cpu_irq_ticks|host_cpu_softirq_ticks|sql_cpu_pct|sql_mem|blocked_db_requests\n' > "$prefix-resource-schema.txt"
sample & sampler=$!
set +e
wait "$k6pid"; rc=$?
set -e
kill "$sampler" 2>/dev/null || true
wait "$sampler" 2>/dev/null || true
sleep 2 # allow XE dispatch; counters include this explicitly bounded drain window
snapshot after
sql -Q "IF EXISTS (SELECT 1 FROM sys.server_event_sessions WHERE name='k6_lab_contention') DROP EVENT SESSION k6_lab_contention ON SERVER;" >/dev/null 2>&1 || true
# Count only safe category matches, not raw strings or unique server incidents.
tail -c "+$((offset+1))" "$RUNNER_TEMP/k6-api.log" |
  awk 'BEGIN{n2=0;n1205=0;n1222=0;cto=0;cdl=0}
  /Error Number:[[:space:]]*-2([^0-9]|$)/{n2++}
  /Error Number:[[:space:]]*1205([^0-9]|$)/{n1205++}
  /Error Number:[[:space:]]*1222([^0-9]|$)/{n1222++}
  /DATABASE_TIMEOUT/{cto++}
  /DATABASE_DEADLOCK/{cdl++}
  END{print "sqlclient_-2_log_lines=" n2;print "sql_1205_log_lines=" n1205;print "sql_1222_log_lines=" n1222;print "DATABASE_TIMEOUT_log_lines=" cto;print "DATABASE_DEADLOCK_log_lines=" cdl}' > "$prefix-api-categories.txt"
# Deltas on exact before/after numeric evidence. Never coerce unavailable capture into zero.
if ! grep -q '^capture_unavailable' "$prefix-before.txt" "$prefix-after.txt"; then
  awk -F'|' 'NR==FNR {if ($1=="wait"){a[$2]=$3;b[$2]=$4;c[$2]=$5}
    else if($1=="io"||$1=="tempdb_io"){for(i=4;i<=10;i++)d[$1,$2,i]=$i}
    else if($1=="deadlock_perf_counter")dead=$2;next}
  $1=="wait"&&($2 in a){print "wait",$2,$3-a[$2],$4-b[$2],$5-c[$2]}
  ($1=="io"||$1=="tempdb_io")&&(($1 SUBSEP $2 SUBSEP 4) in d){r=$4-d[$1,$2,4];w=$7-d[$1,$2,7];print $1,$2,$3,"reads",r,"read_bytes",$5-d[$1,$2,5],"read_stall_ms",$6-d[$1,$2,6],"avg_read_ms",(r>0?($6-d[$1,$2,6])/r:"n/a"),"writes",w,"write_bytes",$8-d[$1,$2,8],"write_stall_ms",$9-d[$1,$2,9],"avg_write_ms",(w>0?($9-d[$1,$2,9])/w:"n/a"),"size_bytes",$10}
  $1=="deadlock_perf_counter"&&dead!=""{print "deadlock_perf_counter_delta",$2-dead}
  $1 ~ /^xe_/ {print $0}' OFS='|' "$prefix-before.txt" "$prefix-after.txt" > "$prefix-sql-deltas.txt"
  cat "$prefix-sql-deltas.txt"

else
  printf 'capture_unavailable\n' > "$prefix-sql-deltas.txt"
fi
printf 'XE before/after (unavailable or incomplete is not zero):\n'
cat "$prefix-before-xe.txt" "$prefix-after-xe.txt"
cat "$prefix-api-categories.txt"
printf '%s\n' "$rc" > "$prefix-k6-exit-code.txt"
summary="$prefix.json"
if [[ "$LAB_MODE" == smoke || "$LAB_MODE" == legacy-ramp || "$LAB_MODE" == mixed || "$LAB_MODE" == mixed-long ]]; then
  original="$results/k6-$command_mode.json"
  if [[ -s "$original" ]]; then
    jq --arg profile "$LAB_MODE" --arg stage "$LAB_STAGE" --argjson rows "$LAB_ROWS" '.+{profile:$profile,stage:$stage,rows:$rows}' "$original" > "$summary"
    rm -f "$original"
  fi
fi
if [[ ! -s "$summary" ]]; then rm -f "$raw"; echo "Missing safe summary for $LAB_MODE/$LAB_STAGE, k6 exit $rc"; exit 1; fi
if [[ "$series" == true ]]; then
  if ! (cd "$GITHUB_WORKSPACE" && DOTNET_CLI_TELEMETRY_OPTOUT=1 dotnet run --file tests/load/WeatherTimeSeries.cs -- "$raw" "$summary" "$prefix"); then
    rm -f "$raw"
    echo "Missing/inconsistent sanitized k6 time-series; workload evidence incomplete"
    exit 1
  fi
  rm -f "$raw"
  (
    cd "$results"
    name=$(basename "$prefix")
    sha256sum "$name-requests-raw.csv" "$name-counters-raw.csv" "$name-windows.csv" "$name-counter-windows.csv" \
      "$name-resources.csv" "$name-sql-io-windows.csv" "$name-sql-wait-windows.csv" "$name-trend.svg" \
      "$name-sql-trend.svg" "$name-series-summary.json" > "$prefix-series.sha256"
  )
  (
    cd "$GITHUB_WORKSPACE"
    printf 'dotnet_sdk=%s\n' "$(dotnet --version)"
    sha256sum tests/load/WeatherTimeSeries.cs
  ) > "$prefix-series-toolchain.txt"
fi
# Public logs contain only exact numeric metrics, for reproducible evidence even if ZIP transfer is unavailable.
jq -c '{profile,stage,rows,scenarios,durationMs,metrics:(.metrics|with_entries(select(.key|test("^(http_req_duration|http_reqs|lab_|checks|iterations|vus_max)")))|with_entries(.value={values:.value.values}))}' "$summary"
# Graph-friendly measured per-endpoint/phase percentiles and counters, no raw request or response records.
jq -r '
  ["profile","stage","rows","tags","samples","p50_ms","p95_ms","p99_ms","max_ms","requests","rps_whole_run","duration_ms","vus_allocated_max","vus_active_max","transport_errors","client_timeouts","sql_timeout_response","sql_deadlock_response","rate_limited","unexpected_4xx","http_5xx"],
  (. as $s|.metrics|to_entries[]|select(.key|startswith("http_req_duration{") and contains("name:"))|
    (.key|sub("^http_req_duration";"")) as $tags|
    [$s.profile,$s.stage,$s.rows,$tags,.value.values.count,.value.values.med,.value.values["p(95)"],.value.values["p(99)"],.value.values.max,
     $s.metrics["http_reqs"+$tags].values.count,$s.metrics["http_reqs"+$tags].values.rate,$s.durationMs,$s.metrics.vus_max.values.max,$s.metrics.vus.values.max,
     $s.metrics["lab_transport_errors"+$tags].values.count,$s.metrics["lab_client_timeouts"+$tags].values.count,
     $s.metrics["lab_sql_timeout_response"+$tags].values.count,$s.metrics["lab_sql_deadlock_response"+$tags].values.count,
     $s.metrics["lab_rate_limited"+$tags].values.count,$s.metrics["lab_response_4xx_unexpected"+$tags].values.count,$s.metrics["lab_response_5xx"+$tags].values.count])
  | @csv' "$summary" > "$prefix-endpoints.csv"
cat "$prefix-endpoints.csv"
if [[ -f "$prefix-stop.txt" ]]; then echo 'Resource safety cap reached'; exit 1; fi
exit "$rc"
