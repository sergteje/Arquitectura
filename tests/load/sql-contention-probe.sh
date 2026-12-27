#!/usr/bin/env bash
# Explicitly controlled disposable SQL1205 and real API SqlCommand timeout proof.
set -euo pipefail
set +x
: "${CI_SQL_CONTAINER:?CI disposable SQL service id required}"
: "${SQLCMDPASSWORD:?CI disposable SQL password required}"
: "${RUNNER_TEMP:?CI runner temp required}"
: "${LAB_EMAIL:?Synthetic account required}"
: "${LAB_PASSWORD:?Synthetic account required}"
: "${K6_API_LOG:?Disposable API log required for SQL number evidence}"
[[ "${CI:-}" == true && "${K6_DISPOSABLE_LAB:-}" == 1 && "${K6_NO_USAGE_REPORT:-}" == true \
  && "${LAB_ALLOWED_ORG:-}" == 9007199254740993 && "$CI_SQL_CONTAINER" =~ ^[0-9a-f]{12,64}$ \
  && "$LAB_EMAIL" =~ ^k6-[0-9a-f]+@example[.]invalid$ && "$K6_API_LOG" == "$RUNNER_TEMP/k6-api.log" \
  && -f "$K6_API_LOG" ]] || { echo 'Controlled probe requires the exact disposable CI fixture' >&2; exit 1; }

base=http://127.0.0.1:8080
scratch="$(mktemp -d "$RUNNER_TEMP/k6-contention.XXXXXX")"
mkdir -p "$RUNNER_TEMP/k6-results"
table_created=false
fixture_id=''
cleanup_started=false
token=''
worker_a=''
worker_b=''
blocker_pid=''
http_pid=''
worker_a_fd=''
worker_b_fd=''

sql() {
  docker exec -i -e SQLCMDPASSWORD "$CI_SQL_CONTAINER" /opt/mssql-tools18/bin/sqlcmd \
    -S localhost -U sa -C -d Arquitectura -b -r1 -I -l 5 -t 45 -h -1 -W "$@"
}
# SQLCMDPASSWORD inherited only; no connection details or raw HTTP bodies in artifacts.
cleanup_on_exit() {
  local result=$?
  trap - EXIT
  set +e
  # EOF makes an incomplete sqlcmd session exit and roll back its open transaction.
  [[ -z "$worker_a_fd" ]] || exec {worker_a_fd}>&-
  [[ -z "$worker_b_fd" ]] || exec {worker_b_fd}>&-
  for pid in "$worker_a" "$worker_b" "$blocker_pid" "$http_pid"; do
    [[ -z "$pid" ]] || wait "$pid" >/dev/null 2>&1
  done
  if [[ "$table_created" == true ]]; then
    sql -Q "DROP TABLE IF EXISTS dbo.K6ContentionProbe;" >/dev/null 2>&1
  fi
  if [[ -n "$fixture_id" && "$cleanup_started" == false && -n "$token" ]]; then
    # Best-effort failure cleanup: only delete after a fresh read of our exact marker/id.
    local current version
    current="$(curl -fsS --max-time 20 -H "Authorization: Bearer $token" \
      "$base/api/weatherforecast/$fixture_id?fresh=true" 2>/dev/null)"
    version="$(jq -er --argjson id "$fixture_id" \
      'select(.id==$id and .summary=="k6-timeout-probe") | .version | select(test("^[a-fA-F0-9]{16}$"))' \
      <<<"$current" 2>/dev/null)"
    if [[ -n "$version" ]]; then
      curl -fsS --max-time 20 -H "Authorization: Bearer $token" -X DELETE \
        "$base/api/weatherforecast/$fixture_id?expectedVersion=$version" >/dev/null 2>&1
    fi
  fi
  rm -rf "$scratch"
  exit "$result"
}
trap cleanup_on_exit EXIT

sql -Q "
SET NOCOUNT ON; SET XACT_ABORT ON;
IF DB_NAME()<>N'Arquitectura' OR NOT EXISTS(SELECT 1 FROM dbo.Organizations WHERE Id=9007199254740993 AND Name=N'K6 allowed')
    THROW 51000,'Disposable organization missing.',1;
IF OBJECT_ID(N'dbo.K6ContentionProbe',N'U') IS NOT NULL THROW 51000,'Contention table must not exist.',1;
CREATE TABLE dbo.K6ContentionProbe (Id INT NOT NULL PRIMARY KEY CLUSTERED, CounterValue INT NOT NULL);
INSERT dbo.K6ContentionProbe(Id,CounterValue) VALUES (1,0),(2,0);" >"$scratch/create.log" 2>&1 \
  || { echo 'Could not create disposable contention fixture' >&2; exit 1; }
table_created=true
graph_since="$(sql -Q "SET NOCOUNT ON; SELECT CONVERT(VARCHAR(33),SYSUTCDATETIME(),126);" | tr -d '[:space:]')"
[[ "$graph_since" =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}([.][0-9]{1,7})?$ ]]

# Two persistent sqlcmd sessions, explicit shell rendezvous after both first writes.
# Each GO ends a batch, not the transaction/session. FIFO writers close on all paths.
mkfifo "$scratch/deadlock-a.in" "$scratch/deadlock-b.in"
exec {worker_a_fd}<>"$scratch/deadlock-a.in"
exec {worker_b_fd}<>"$scratch/deadlock-b.in"
(
  exec {worker_a_fd}>&- {worker_b_fd}>&-
  # stderr/stdout kept private; RAISERROR NOWAIT gives the shell a flushed marker.
  sql -i /dev/stdin <"$scratch/deadlock-a.in" >/dev/null
) >"$scratch/deadlock-a.log" 2>&1 &
worker_a=$!
(
  exec {worker_a_fd}>&- {worker_b_fd}>&-
  sql -i /dev/stdin <"$scratch/deadlock-b.in" >/dev/null
) >"$scratch/deadlock-b.log" 2>&1 &
worker_b=$!

first_write() {
  local fd=$1 name=$2 first=$3 delta=$4 priority=$5
  cat >&"$fd" <<SQL
SET NOCOUNT ON; SET XACT_ABORT ON; SET LOCK_TIMEOUT 20000; SET DEADLOCK_PRIORITY $priority;
SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
DECLARE @Session INT=@@SPID;
RAISERROR('$name|session|%d',0,1,@Session) WITH NOWAIT;
BEGIN TRANSACTION;
DECLARE @Held INT;
SELECT @Held=CounterValue FROM dbo.K6ContentionProbe WITH(XLOCK,ROWLOCK,FORCESEEK) WHERE Id=$first;
IF @Held IS NULL THROW 51000,'Probe row missing.',1;
UPDATE dbo.K6ContentionProbe WITH(ROWLOCK) SET CounterValue=CounterValue+$delta WHERE Id=$first;
IF @@ROWCOUNT<>1 THROW 51000,'Probe update did not own exactly one row.',1;
RAISERROR('$name|first-write',0,1) WITH NOWAIT;
GO
SQL
}
second_write() {
  local fd=$1 name=$2 second=$3 delta=$4
  cat >&"$fd" <<SQL
BEGIN TRY
    IF @@TRANCOUNT<>1 THROW 51000,'Persistent transaction missing.',1;
    DECLARE @Held INT;
    SELECT @Held=CounterValue FROM dbo.K6ContentionProbe WITH(XLOCK,ROWLOCK,FORCESEEK) WHERE Id=$second;
    IF @Held IS NULL THROW 51000,'Probe row missing.',1;
    UPDATE dbo.K6ContentionProbe WITH(ROWLOCK) SET CounterValue=CounterValue+$delta WHERE Id=$second;
    IF @@ROWCOUNT<>1 THROW 51000,'Probe update did not own exactly one row.',1;
    COMMIT TRANSACTION;
    RAISERROR('$name|commit',0,1) WITH NOWAIT;
END TRY
BEGIN CATCH
    DECLARE @Error INT=ERROR_NUMBER();
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    IF @Error<>1205
    BEGIN
        RAISERROR('$name|unexpected-sql-number|%d',0,1,@Error) WITH NOWAIT;
        THROW;
    END;
    RAISERROR('$name|victim|1205',0,1) WITH NOWAIT;
END CATCH;
GO
:QUIT
SQL
}
first_write "$worker_a_fd" A 1 10 LOW
first_write "$worker_b_fd" B 2 20 HIGH
observed_both=false
for i in $(seq 1 100); do
  if grep -Fxq 'A|first-write' "$scratch/deadlock-a.log" &&
     grep -Fxq 'B|first-write' "$scratch/deadlock-b.log"; then
    observed_both=true
    break
  fi
  sleep 0.1
done
# No second write unless the actual first writes in both open transactions succeeded.
if [[ "$observed_both" != true ]]; then
  for name in A B; do
    log="$scratch/deadlock-${name,,}.log"
    grep -E "^${name}[|]first-write$" "$log" >&2 || true
    sed -nE 's/^Msg ([0-9]+),.*$/sql-number|\1/p' "$log" >&2
  done
  echo 'Both first writes were not observed; no controlled deadlock attempted' >&2
  exit 1
fi
echo 'Both first writes observed; releasing controlled opposite-key updates.'
second_write "$worker_a_fd" A 2 10
second_write "$worker_b_fd" B 1 20
exec {worker_a_fd}>&-
exec {worker_b_fd}>&-
worker_a_fd='';worker_b_fd=''
a_status=0; b_status=0
wait "$worker_a" || a_status=$?
wait "$worker_b" || b_status=$?
worker_a='';worker_b=''
if [[ "$a_status" != 0 || "$b_status" != 0 ]]; then
  # Only bounded categorical stage/number evidence; never print raw SQL log lines.
  for name in A B; do
    log="$scratch/deadlock-${name,,}.log"
    grep -E "^${name}[|](first-write|commit|victim[|]1205|unexpected-sql-number[|]-?[0-9]+)$" "$log" >&2 || true
    sed -nE 's/^Msg ([0-9]+),.*$/sql-number|\1/p' "$log" >&2
  done
  echo 'Controlled workers failed (not a measured deadlock)' >&2
  exit 1
fi
grep -Fxq 'A|victim|1205' "$scratch/deadlock-a.log"
grep -Fxq 'B|commit' "$scratch/deadlock-b.log"
[[ "$(grep -c 'victim|1205' "$scratch/deadlock-a.log")" == 1 ]]
[[ "$(grep -c 'commit' "$scratch/deadlock-b.log")" == 1 ]]
a_spid="$(sed -n 's/^A|session|\([0-9][0-9]*\)$/\1/p' "$scratch/deadlock-a.log")"
[[ "$a_spid" =~ ^[1-9][0-9]*$ ]]
sql -Q "
SET NOCOUNT ON;
IF (SELECT COUNT(*) FROM dbo.K6ContentionProbe WHERE CounterValue=20)<>2
   OR (SELECT COUNT(*) FROM dbo.K6ContentionProbe)<>2
   THROW 51000,'Deadlock victim rollback/survivor commit not confirmed.',1;
SELECT 'fixture_rollback_verified';" | grep -Fxq 'fixture_rollback_verified'

# Only the new graph on the dedicated object, not unrelated system_health events or raw SQL.
graph=''
for i in $(seq 1 20); do
  graph="$(sql -Q "
SET NOCOUNT ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON;
SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET QUOTED_IDENTIFIER ON; SET NUMERIC_ROUNDABORT OFF;
DECLARE @Ring XML,@Graph XML;
SELECT @Ring=TRY_CONVERT(XML,t.target_data)
FROM sys.dm_xe_sessions s JOIN sys.dm_xe_session_targets t ON t.event_session_address=s.address
WHERE s.name=N'system_health' AND t.target_name=N'ring_buffer';
IF @Ring IS NOT NULL
SELECT TOP(1) @Graph=e.query('(data/value/deadlock)[1]')
FROM @Ring.nodes('/RingBufferTarget/event[@name=\"xml_deadlock_report\"]') q(e)
WHERE (e.exist('data/value/deadlock/resource-list/keylock[contains(string((@objectname)[1]),\"K6ContentionProbe\")]')=1
    OR e.exist('data/value/deadlock/resource-list/xactlock//keylock[contains(string((@objectname)[1]),\"K6ContentionProbe\")]')=1)
  AND TRY_CONVERT(DATETIME2(7),REPLACE(e.value('(@timestamp)[1]','VARCHAR(40)'),'Z',''),126)>=CONVERT(DATETIME2(7),'$graph_since',126)
ORDER BY e.value('(@timestamp)[1]','VARCHAR(40)') DESC;
IF @Graph IS NOT NULL AND @Graph.exist('/deadlock/victim-list/victimProcess[@id]')=1
BEGIN
 DECLARE @VictimId VARCHAR(100)=@Graph.value('(/deadlock/victim-list/victimProcess/@id)[1]','VARCHAR(100)');
 DECLARE @VictimSpid INT=@Graph.value('(/deadlock/process-list/process[@id=sql:variable(\"@VictimId\")]/@spid)[1]','INT');
 IF @VictimSpid=$a_spid AND @Graph.value('count(/deadlock/resource-list/*)','INT')=2
 SELECT CONCAT('graph|',@Graph.value('count(/deadlock/process-list/process)','INT'),'|',
  @Graph.value('count(/deadlock/resource-list/keylock[contains(string((@objectname)[1]),\"K6ContentionProbe\")])','INT')+
  @Graph.value('count(/deadlock/resource-list/xactlock//keylock[contains(string((@objectname)[1]),\"K6ContentionProbe\")])','INT'),'|victim-matched');
END;" | tr -d '[:space:]')"
  [[ "$graph" == 'graph|2|2|victim-matched' ]] && break
  sleep 2
done
[[ "$graph" == 'graph|2|2|victim-matched' ]] || { echo 'Exact fixture deadlock graph not observed' >&2; exit 1; }
sql -Q "SET NOCOUNT ON; DROP TABLE dbo.K6ContentionProbe; IF OBJECT_ID(N'dbo.K6ContentionProbe',N'U') IS NOT NULL THROW 51000,'Contention cleanup failed.',1;" >/dev/null
table_created=false
echo 'Controlled SQL1205: one victim, one commit, rollback verified, exact fixture graph observed.'

# The separate API proof uses the real repository and SqlClient command timeout configured in CI.
# Auth/response bodies stay in memory or scratch (never the results directory).
token="$(jq -nc --arg email "$LAB_EMAIL" --arg password "$LAB_PASSWORD" '{email:$email,password:$password}' \
  | curl -fsS --max-time 20 -H 'Content-Type: application/json' --data-binary @- "$base/api/auth/login" \
  | jq -er '.accessToken | select(type=="string" and length>0)')"
[[ "$token" =~ ^[A-Za-z0-9._-]+$ ]]
echo "::add-mask::$token"
date_value="$(date -u -d tomorrow +%F)"
create_status="$(jq -nc --arg date "$date_value" '{date:$date,temperatureC:-30,summary:"k6-timeout-probe"}' \
  | curl -sS --max-time 20 -H 'Content-Type: application/json' -H "Authorization: Bearer $token" \
      --data-binary @- -o "$scratch/create.json" -w '%{http_code}' "$base/api/weatherforecast")"
# Keep only an owned exact identity for cleanup, even if a later check fails.
fixture_id="$(jq -er 'select(.summary=="k6-timeout-probe")|.id|select(type=="number" and .>0 and .<=2147483647 and floor==.)' "$scratch/create.json")"
version="$(jq -er 'select(.temperatureC==-30)|.version|select(type=="string" and test("^[a-fA-F0-9]{16}$"))' "$scratch/create.json")"
[[ "$create_status" == 201 && "$fixture_id" =~ ^[1-9][0-9]{0,9}$ ]]
url="$base/api/weatherforecast/$fixture_id"
sql -Q "
SET NOCOUNT ON; SET XACT_ABORT ON; SET LOCK_TIMEOUT 10000; SET CONTEXT_INFO 0x4B36544F;
BEGIN TRANSACTION;
DECLARE @Held INT;
SELECT @Held=Id FROM dbo.WeatherForecasts WITH(XLOCK,ROWLOCK,FORCESEEK) WHERE Id=$fixture_id AND Summary=N'k6-timeout-probe';
IF @Held IS NULL THROW 51000,'Timeout fixture missing.',1;
-- Force a real uncommitted write; rollback restores the original value/version.
UPDATE dbo.WeatherForecasts WITH(ROWLOCK) SET TemperatureC=TemperatureC WHERE Id=@Held;
IF @@ROWCOUNT<>1 THROW 51000,'Timeout lock fixture missing.',1;
DECLARE @BlockerSession INT=@@SPID;
RAISERROR('blocker-held|%d',0,1,@BlockerSession) WITH NOWAIT;
WAITFOR DELAY '00:00:25';
ROLLBACK TRANSACTION;
SELECT 'blocker_rolled_back';" >"$scratch/blocker.log" 2>&1 &
blocker_pid=$!

# Observe the blocker before sending the only contested API write.
blocker_session=''
for i in $(seq 1 40); do
  blocker_session="$(sed -nE 's/^blocker-held[|]([0-9]+)$/\1/p' "$scratch/blocker.log")"
  [[ "$blocker_session" =~ ^[1-9][0-9]*$ ]] && break
  sleep 0.3
done
[[ "$blocker_session" =~ ^[1-9][0-9]*$ ]] || { echo 'SQL blocker was not observed' >&2; exit 1; }
before_number="$(grep -cE 'Error Number:[[:space:]]*-2([,[:space:]]|$)' "$K6_API_LOG" || true)"
payload="$(jq -nc --arg date "$date_value" --arg version "$version" \
  '{date:$date,temperatureC:-29,summary:"k6-timeout-probe",expectedVersion:$version}')"
curl -sS --max-time 20 -H 'Content-Type: application/json' -H "Authorization: Bearer $token" \
  -X PUT --data-binary "$payload" -o "$scratch/timeout.json" -w '%{http_code} %{time_total}\n' "$url" \
  >"$scratch/timeout-meta" 2>"$scratch/timeout-stderr" &
http_pid=$!
observed_wait=''
for i in $(seq 1 10); do
  observed_wait="$(sql -Q "
SET NOCOUNT ON;
SELECT TOP(1) r.wait_type FROM sys.dm_exec_requests r JOIN sys.dm_exec_sessions s ON s.session_id=r.session_id
WHERE r.blocking_session_id=$blocker_session AND s.program_name=N'ArquitecturaK6Lab' AND r.wait_type LIKE N'LCK[_]M[_]%';" | tr -d '[:space:]')"
  [[ "$observed_wait" =~ ^LCK_M_[A-Z_]+$ ]] && break
  sleep 0.3
done
[[ "$observed_wait" =~ ^LCK_M_[A-Z_]+$ ]] || { echo 'Actual API lock wait was not observed' >&2; exit 1; }
http_exit=0
wait "$http_pid" || http_exit=$?
http_pid=''
[[ "$http_exit" == 0 ]] || { echo 'HTTP client timed out/failed, not a received SQL timeout response' >&2; exit 1; }
read -r http_status elapsed <"$scratch/timeout-meta"
[[ "$http_status" == 504 && "$elapsed" =~ ^[0-9]+([.][0-9]+)?$ ]]
jq -e '.code=="DATABASE_TIMEOUT" and .status==504' "$scratch/timeout.json" >/dev/null
awk -v elapsed="$elapsed" 'BEGIN { exit !(elapsed >= 14 && elapsed < 20) }'
after_number=0
for i in $(seq 1 10); do
  after_number="$(grep -cE 'Error Number:[[:space:]]*-2([,[:space:]]|$)' "$K6_API_LOG" || true)"
  (( after_number > before_number )) && break
  sleep 0.2
done
(( after_number > before_number )) || { echo 'No new SqlException -2 number in disposable API log; response alone is not SQL-number proof' >&2; exit 1; }
wait "$blocker_pid"
blocker_pid=''
grep -Fxq 'blocker_rolled_back' "$scratch/blocker.log"
fresh="$(curl -fsS --max-time 20 -H "Authorization: Bearer $token" "$url?fresh=true")"
jq -e --argjson id "$fixture_id" --arg version "$version" \
  '.id==$id and .summary=="k6-timeout-probe" and .temperatureC==-30 and .version==$version' <<<"$fresh" >/dev/null
cleanup_started=true
delete_status="$(curl -sS --max-time 20 -H "Authorization: Bearer $token" -X DELETE -o "$scratch/delete-body" \
  -w '%{http_code}' "$url?expectedVersion=$version")"
[[ "$delete_status" == 204 ]]
absent_status="$(curl -sS --max-time 20 -H "Authorization: Bearer $token" -o "$scratch/absent-body" \
  -w '%{http_code}' "$url?fresh=true")"
[[ "$absent_status" == 404 ]]
jq -e '.code=="WEATHERFORECAST_NOT_FOUND"' "$scratch/absent-body" >/dev/null
fixture_id=''
# One classified HTTP request, log occurrences separately (do not claim a retry from log lines).
jq -n --arg elapsed "$elapsed" --arg waitType "$observed_wait" --argjson logOccurrences "$((after_number-before_number))" \
  '{controlledDeadlock:{sqlNumber:1205,victims:1,commits:1,rollbackVerified:true,graph:{fixture:"dbo.K6ContentionProbe",processes:2,fixtureKeyResources:2,victimMatchesWorker:true},httpPath:false},
    controlledCommandTimeout:{sqlNumber:-2,httpStatus:504,errorCode:"DATABASE_TIMEOUT",sqlCommandTimeoutSeconds:15,httpDeadlineSeconds:20,elapsedSeconds:($elapsed|tonumber),observedWaitType:$waitType,sqlNumberLogOccurrences:$logOccurrences,apiRequests:1,unchangedVersionAndValue:true,cleanupVerified:true},
    note:"Controlled scenarios run separately; CAS409 and ordinary workload counters are distinct. Lock wait proof does not establish disk-latency causality."}' \
  >"$RUNNER_TEMP/k6-results/sql-contention.json"
echo 'Controlled API timeout: SQL -2, received DATABASE_TIMEOUT/504, observed lock wait, unchanged row and cleanup verified.'
