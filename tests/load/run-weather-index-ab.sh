#!/usr/bin/env bash
# Exact actual SP A1/B/A2 measurement; only called from the isolated CI workflow.
set -euo pipefail
[[ "${GITHUB_ACTIONS:-}" == true && "${WEATHER_INDEX_AB_DISPOSABLE:-}" == 1 && "${CI_SQL_CONTAINER:-}" == weather-index-ab-* && -d "${AB_RESULTS:-}" ]]
[[ $(docker inspect --format '{{.HostConfig.NanoCpus}} {{.HostConfig.Memory}}' "$CI_SQL_CONTAINER") == '2000000000 6442450944' ]]
sqlcmd() {
  local deadline=$1; shift
  timeout --kill-after=3s "$((deadline+5))s" docker exec -i -e SQLCMDPASSWORD "$CI_SQL_CONTAINER" /opt/mssql-tools18/bin/sqlcmd \
    -S localhost -U sa -C -l 5 -d Arquitectura -I -b -r1 -t "$deadline" "$@"
}
case "${LAB_AB_CANDIDATE:-}" in
  cover) index=IX_WeatherForecasts_LabAB_TemperatureC_Id
         include_sql=' INCLUDE([Date],Summary,CreatedAt,UpdatedAt,CreatedBy,UpdatedBy,[Version])' ;;
  narrow) index=IX_WeatherForecasts_LabAB_TemperatureC_Id_Narrow
          include_sql='' ;;
  adopted) index=IX_WeatherForecasts_TemperatureC_Id
           include_sql='' ;;
  *) echo 'Unknown disposable A/B candidate'; exit 1 ;;
esac
fixture_guard="IF DB_NAME()<>N'Arquitectura' OR (SELECT COUNT_BIG(*) FROM dbo.WeatherForecasts)<>10000000 OR (SELECT COUNT_BIG(*) FROM dbo.WeatherForecasts WHERE TemperatureC=0)<>400000 OR (SELECT COUNT_BIG(*) FROM dbo.WeatherForecasts WHERE Summary IS NULL)<>100000 THROW 51000,'Invalid disposable 10M fixture',1;"
base_guard="IF (SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.WeatherForecasts') AND index_id>0)<>1 OR NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.WeatherForecasts') AND index_id=1 AND is_primary_key=1 AND type=1) THROW 51000,'Expected only clustered PK',1;"
deployed=IX_WeatherForecasts_TemperatureC_Id
deployed_guard="IF (SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.WeatherForecasts') AND index_id>0)<>2 OR NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.WeatherForecasts') AND index_id=1 AND is_primary_key=1 AND type=1) THROW 51000,'Expected clustered PK and deployed narrow index only',1;"
sqlcmd 25 -Q "SET NOCOUNT ON; $fixture_guard $deployed_guard SELECT @@VERSION AS sql_version; SELECT count_big(*) AS rows,min(Id) AS min_id,max(Id) AS max_id FROM dbo.WeatherForecasts;" > "$AB_RESULTS/initial.txt"
sqlcmd 25 < tests/load/weather-index-shape.sql > "$AB_RESULTS/deployed-shape-before.txt"
if [[ "$LAB_AB_CANDIDATE" != adopted ]]; then
  # Restore an original PK-only comparison on this disposable CI container only.
  # Shape and count have been verified; never drop arbitrary or production indexes.
  sqlcmd 60 -Q "SET NOCOUNT ON; $fixture_guard $deployed_guard DROP INDEX [$deployed] ON dbo.WeatherForecasts; $base_guard" > "$AB_RESULTS/deployed-index-disposable-drop.txt"
fi
queries_sort="EXEC dbo.sp_WeatherForecast_GridData @Page=1000,@PageSize=20,@SortingJson=N'[{\"id\":\"TemperatureC\",\"desc\":false}]';"
queries_filter="EXEC dbo.sp_WeatherForecast_GridData @Page=1000,@PageSize=20,@SortingJson=N'[{\"id\":\"Id\",\"desc\":false}]',@FiltersJson=N'[{\"id\":\"TemperatureC\",\"operator\":\"equals\",\"value\":0}]';"
printf 'phase,query,iteration,kind,wall_ms,outcome\n' > "$AB_RESULTS/timings.csv"
printf 'phase,query,successful_n,timeout_n,wall_p50_ms,wall_p95_ms\n' > "$AB_RESULTS/summary.csv"
printf 'phase,query,sha256\n' > "$AB_RESULTS/result-hashes.csv"
# Exact projection and separate total; sqlcmd delimiters are unambiguous in this synthetic dataset.
canonicalize() {
  local source=$1 output=$2 query=$3 total=10000000
  [[ "$query" == sort ]] || total=400000
  tr -d '\r' < "$source" | awk -F'|' -v total="$total" -v query="$query" '
    { gsub(/^[[:space:]]+|[[:space:]]+$/, "", $0) }
    NF==9 && $1 ~ /^[[:space:]]*[0-9]+[[:space:]]*$/ {
      if ($3 !~ /^[[:space:]]*[0-9]+[[:space:]]*$/ || (query=="filter" && $3!=0) ||
          (rows>0 && ((query=="sort" && ($3+0 < prevtemp || ($3+0==prevtemp && $1+0<=previd))) ||
                      (query=="filter" && $1+0<=previd)))) bad=1
      prevtemp=$3+0; previd=$1+0; rows++; print
    }
    NF==1 && $1 ~ /^[0-9]+$/ { if ($1!=total) bad=1; totals++; print }
    END { if (rows!=20 || totals!=1 || bad) exit 1 }
  ' > "$output"
}
snapshot() {
  local phase=$1
  sqlcmd 25 -s '|' -Q "SET NOCOUNT ON; SELECT i.name,i.type_desc,i.is_primary_key, ic.key_ordinal,ic.is_included_column,c.name AS column_name FROM sys.indexes i JOIN sys.index_columns ic ON i.object_id=ic.object_id AND i.index_id=ic.index_id JOIN sys.columns c ON ic.object_id=c.object_id AND ic.column_id=c.column_id WHERE i.object_id=OBJECT_ID(N'dbo.WeatherForecasts') ORDER BY i.index_id,ic.key_ordinal,ic.index_column_id; SELECT i.name,SUM(p.row_count) AS rows,SUM(p.used_page_count)*8 AS used_kib,SUM(p.reserved_page_count)*8 AS reserved_kib FROM sys.indexes i JOIN sys.dm_db_partition_stats p ON i.object_id=p.object_id AND i.index_id=p.index_id WHERE i.object_id=OBJECT_ID(N'dbo.WeatherForecasts') GROUP BY i.name; SELECT name,type_desc,size*8 AS allocated_kib,max_size FROM sys.database_files;" > "$AB_RESULTS/$phase-index.txt"
  docker stats --no-stream --format 'cpu={{.CPUPerc}} memory={{.MemUsage}} block_io={{.BlockIO}}' "$CI_SQL_CONTAINER" > "$AB_RESULTS/$phase-resource.txt"
}
# Report actual SQL client timeout distinctly from outer watchdog; other failures stop.
sample() {
  local phase=$1 query=$2 iteration=$3 kind=$4 statement=$5
  local stem="$AB_RESULTS/$phase-$query-$kind-$iteration" started rc=0 outcome=ok
  started=$(date +%s%3N)
  sqlcmd 15 -w 65535 -h -1 -s '|' -W -Q "SET NOCOUNT ON; SET STATISTICS IO ON; SET STATISTICS TIME ON; $statement" > "$stem.rows" 2> "$stem.stats" || rc=$?
  local elapsed=$(( $(date +%s%3N) - started ))
  if (( rc != 0 )); then
    if grep -qi 'query timeout expired' "$stem.stats"; then outcome=sql_command_timeout
    elif (( rc == 124 || rc == 137 )); then outcome=watchdog_timeout
    else outcome=other_failure
    fi
    printf '%s,%s,%s,%s,%s,%s\n' "$phase" "$query" "$iteration" "$kind" "$elapsed" "$outcome" >> "$AB_RESULTS/timings.csv"
    [[ "$outcome" == sql_command_timeout ]] || { echo "$phase $query failed ($outcome)"; return 1; }
    return 0
  fi
  canonicalize "$stem.rows" "$stem.canonical" "$query"
  local reference="$AB_RESULTS/$query-reference.txt"
  if [[ ! -e "$reference" ]]; then cp "$stem.canonical" "$reference"; fi
  cmp "$stem.canonical" "$reference"
  printf '%s,%s,%s,%s,%s,ok\n' "$phase" "$query" "$iteration" "$kind" "$elapsed" >> "$AB_RESULTS/timings.csv"
}
diagnostic() {
  local phase=$1 query=$2 statement=$3
  # The XML/IO/time diagnostic has its own 25s deadline; never added to timed HTTP/SQL samples.
  sqlcmd 25 -y 0 -Q "SET NOCOUNT ON; SET STATISTICS IO ON; SET STATISTICS TIME ON; SET STATISTICS XML ON; $statement; SET STATISTICS XML OFF;" > "$AB_RESULTS/$phase-$query-plan.log" 2>&1
  grep -q 'ShowPlanXML' "$AB_RESULTS/$phase-$query-plan.log"
  # Separate correctness-only probe permits equality even when timed 15s commands time out.
  sqlcmd 25 -w 65535 -h -1 -s '|' -W -Q "SET NOCOUNT ON; $statement" > "$AB_RESULTS/$phase-$query-equality.rows" 2> "$AB_RESULTS/$phase-$query-equality.stats"
  canonicalize "$AB_RESULTS/$phase-$query-equality.rows" "$AB_RESULTS/$phase-$query-equality.txt" "$query"
  local reference="$AB_RESULTS/$query-reference.txt"
  if [[ ! -e "$reference" ]]; then cp "$AB_RESULTS/$phase-$query-equality.txt" "$reference"; fi
  cmp "$AB_RESULTS/$phase-$query-equality.txt" "$reference"
  printf '%s,%s,%s\n' "$phase" "$query" "$(sha256sum "$reference" | cut -d' ' -f1)" >> "$AB_RESULTS/result-hashes.csv"
  local count timeout_count
  count=$(awk -F, -v p="$phase" -v q="$query" '$1==p&&$2==q&&$4=="timed"&&$6=="ok"{n++} END{print n+0}' "$AB_RESULTS/timings.csv")
  timeout_count=$(awk -F, -v p="$phase" -v q="$query" '$1==p&&$2==q&&$4=="timed"&&$6=="sql_command_timeout"{n++} END{print n+0}' "$AB_RESULTS/timings.csv")
  if (( count == 0 )); then
    printf '%s,%s,0,%s,NA,NA\n' "$phase" "$query" "$timeout_count" >> "$AB_RESULTS/summary.csv"
  else
    awk -F, -v p="$phase" -v q="$query" '$1==p&&$2==q&&$4=="timed"&&$6=="ok"{print $5}' "$AB_RESULTS/timings.csv" | sort -n > "$AB_RESULTS/$phase-$query-success-ms.txt"
    # nearest rank; p95 is explicitly the max with these sample sizes
    printf '%s,%s,%s,%s,%s,%s\n' "$phase" "$query" "$count" "$timeout_count" "$(sed -n "$(( (count+1)/2 ))p" "$AB_RESULTS/$phase-$query-success-ms.txt")" "$(sed -n "$(( (95*count+99)/100 ))p" "$AB_RESULTS/$phase-$query-success-ms.txt")" >> "$AB_RESULTS/summary.csv"
  fi
}
phase() {
  local name=$1 repetitions=$2
  snapshot "$name"
  for query in sort filter; do
    local statement=$queries_sort; [[ "$query" == sort ]] || statement=$queries_filter
    sample "$name" "$query" 0 warmup "$statement"
    for i in $(seq 1 "$repetitions"); do sample "$name" "$query" "$i" timed "$statement"; done
    diagnostic "$name" "$query" "$statement"
  done
  for i in 1 2 3; do
    sqlcmd 25 -w 65535 -s '|' -W < tests/load/weather-index-ab-insert.sql > "$AB_RESULTS/$name-insert-$i.txt" 2> "$AB_RESULTS/$name-insert-$i.stats"
  done
  sqlcmd 25 -Q "SET NOCOUNT ON; $fixture_guard SELECT count_big(*) AS rows,min(Id) AS min_id,max(Id) AS max_id FROM dbo.WeatherForecasts;" > "$AB_RESULTS/$name-fixture-after.txt"
}
if [[ "$LAB_AB_CANDIDATE" == adopted ]]; then
  # Correctness-only independent PK access path; timings are NOT samples.
  # Use exact original projection, sort/tie-breaker, filter and count; no durable hints.
  projection="Id,[Date],TemperatureC,Summary,CreatedAt,UpdatedAt,CreatedBy,UpdatedBy,[Version] AS [__version]"
  for query in sort filter; do
    if [[ "$query" == sort ]]; then
      reference_sql="SELECT $projection FROM dbo.WeatherForecasts WITH (INDEX(1)) ORDER BY TemperatureC ASC,Id ASC OFFSET 19980 ROWS FETCH NEXT 20 ROWS ONLY; SELECT COUNT(*) AS TotalCount FROM dbo.WeatherForecasts WITH (INDEX(1));"
    else
      reference_sql="SELECT $projection FROM dbo.WeatherForecasts WITH (INDEX(1)) WHERE TemperatureC=0 ORDER BY Id ASC OFFSET 19980 ROWS FETCH NEXT 20 ROWS ONLY; SELECT COUNT(*) AS TotalCount FROM dbo.WeatherForecasts WITH (INDEX(1)) WHERE TemperatureC=0;"
    fi
    sqlcmd 25 -w 65535 -h -1 -s '|' -W -Q "SET NOCOUNT ON; $reference_sql" > "$AB_RESULTS/$query-adopted-pk-reference.rows" 2> "$AB_RESULTS/$query-adopted-pk-reference.stats"
    canonicalize "$AB_RESULTS/$query-adopted-pk-reference.rows" "$AB_RESULTS/$query-reference.txt" "$query"
  done
  phase Adopted 6
  sqlcmd 25 < tests/load/weather-index-shape.sql > "$AB_RESULTS/deployed-shape-after.txt"
  sqlcmd 25 -Q "SET NOCOUNT ON; $fixture_guard $deployed_guard SELECT count_big(*) AS rows,min(Id) AS min_id,max(Id) AS max_id FROM dbo.WeatherForecasts;" > "$AB_RESULTS/final.txt"
  cat "$AB_RESULTS/summary.csv" "$AB_RESULTS/result-hashes.csv"
  exit 0
fi
phase A1 3
started=$(date +%s%3N)
sqlcmd 300 -Q "SET NOCOUNT ON; $fixture_guard $base_guard CREATE NONCLUSTERED INDEX [$index] ON dbo.WeatherForecasts(TemperatureC ASC,Id ASC) $include_sql WITH (MAXDOP=2,SORT_IN_TEMPDB=OFF);" > "$AB_RESULTS/index-build.txt" 2>&1
printf 'index_build_wall_ms=%s\n' "$(( $(date +%s%3N) - started ))" >> "$AB_RESULTS/index-build.txt"
phase B 6
sqlcmd 60 -Q "SET NOCOUNT ON; $fixture_guard DROP INDEX [$index] ON dbo.WeatherForecasts; $base_guard" > "$AB_RESULTS/index-drop.txt" 2>&1
phase A2 3
sqlcmd 300 -Q "SET NOCOUNT ON; $fixture_guard $base_guard CREATE NONCLUSTERED INDEX [$deployed] ON dbo.WeatherForecasts(TemperatureC ASC,Id ASC) WITH (MAXDOP=2,SORT_IN_TEMPDB=OFF);" > "$AB_RESULTS/deployed-index-disposable-restore.txt" 2>&1
sqlcmd 25 < tests/load/weather-index-shape.sql > "$AB_RESULTS/deployed-shape-after.txt"
sqlcmd 25 -Q "SET NOCOUNT ON; $fixture_guard $deployed_guard SELECT count_big(*) AS rows,min(Id) AS min_id,max(Id) AS max_id FROM dbo.WeatherForecasts;" > "$AB_RESULTS/final.txt"
cat "$AB_RESULTS/summary.csv" "$AB_RESULTS/result-hashes.csv" "$AB_RESULTS/index-build.txt"
