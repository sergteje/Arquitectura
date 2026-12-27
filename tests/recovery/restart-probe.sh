#!/usr/bin/env bash
# Real disposable restart proof; only the fixed local Compose lab, not a configurable target.
set -euo pipefail
[[ "${RECOVERY_DISPOSABLE_LAB:-}" == 1 && "${GITHUB_ACTIONS:-}" == true && "${GITHUB_REPOSITORY:-}" == sergteje/Arquitectura ]]
[[ -n "${RUNNER_TEMP:-}" && -n "${GITHUB_SHA:-}" ]]
base=http://127.0.0.1:8080
umask 077
private=$(mktemp -d "$RUNNER_TEMP/recovery-private.XXXXXX")
trap 'rm -rf "$private"' EXIT
out="$RUNNER_TEMP/recovery-results"
mkdir -p "$out"
receipt="$out/restart.tsv"
printf 'sha\t%s\nrun\t%s\nattempt\t%s\n' "$GITHUB_SHA" "$GITHUB_RUN_ID" "$GITHUB_RUN_ATTEMPT" > "$receipt"
record() { printf '%s\t%s\n' "$1" "$2" | tee -a "$receipt"; }
body="$private/response.json"
token=''
request() {
  local method=$1 route=$2 payload=${3:-} key=${4:-}
  local headers=(-H 'Content-Type: application/json')
  [[ -z "$token" ]] || headers+=(-H "Authorization: Bearer $token")
  [[ -z "$key" ]] || headers+=(-H "Idempotency-Key: $key")
  local args=()
  [[ -z "$payload" ]] || args+=(--data-binary "$payload")
  status=$(curl --silent --show-error --max-time 100 --output "$body" --write-out '%{http_code}' \
    -X "$method" "${headers[@]}" "${args[@]}" "$base$route")
}
expect() {
  [[ "$status" == "$1" ]] || { echo "Unexpected HTTP status $status (expected $1); body not logged"; exit 1; }
}
sql() {
  docker compose exec -T sqlserver bash -ec 'export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"; exec /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -d Arquitectura -b -r1 -l 5' 
}
wait_ready() {
  local started=$1 label=$2
  for i in $(seq 1 36); do
    if curl --silent --fail --max-time 5 "$base/health" >/dev/null; then
      record "$label" "$(( $(date +%s%3N) - started ))"
      return 0
    fi
    sleep 3
  done
  echo "Timed out waiting for $label"; return 1
}
assert_stopped() {
  [[ "$(docker inspect --format '{{.State.Running}}' "$(docker compose ps -aq "$1")")" == false ]]
}
assert_fresh() {
  request GET "/api/weatherforecast/$wid?fresh=true"
  expect 200
  jq -e --argjson id "$wid" --arg v "$version" --argjson t "$temperature" \
    '.id==$id and .version==$v and .temperatureC==$t and .summary=="Recovery weather fixture"' "$body" >/dev/null
}
scope() {
  request GET "/api/organizations/$org/context"; expect 200
  jq -e --arg org "$org" '.organizationId==$org' "$body" >/dev/null
  request GET "/api/organizations/$denied/context"; expect 404
  jq -e '.code=="ORGANIZATION_NOT_FOUND" and .organizationId==null' "$body" >/dev/null
}
login() {
  request POST /api/auth/login "$(jq -nc --arg email "$email" --arg password "$password" '{email:$email,password:$password}')"
  expect 200
  token=$(jq -er '.accessToken|select(type=="string" and length>0)' "$body")
  echo "::add-mask::$token"
}
wait_ready "$(date +%s%3N)" initial_health_ms
email="recovery-$(openssl rand -hex 12)@example.invalid"
password="Fixture-$(openssl rand -hex 16)!7a"
echo "::add-mask::$password"
request POST /api/auth/register "$(jq -nc --arg email "$email" --arg password "$password" '{email:$email,password:$password,firstName:"Recovery",lastName:"Fixture"}')"
[[ "$status" == 200 || "$status" == 201 ]]
actor=$(jq -er '.user.id' "$body")
[[ "$actor" =~ ^[1-9][0-9]{0,9}$ ]]
login
org=9007199254740993
denied=9007199254740994
sql <<SQL
SET XACT_ABORT ON; BEGIN TRANSACTION;
SET IDENTITY_INSERT dbo.Organizations ON;
INSERT dbo.Organizations(Id,Name,IsActive) VALUES ($org,N'Recovery allowed',1),($denied,N'Recovery denied',1);
SET IDENTITY_INSERT dbo.Organizations OFF;
INSERT dbo.OrganizationMemberships(OrganizationId,UserId,IsActive) VALUES ($org,$actor,1);
INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES ($org,N'Recovery lab');
DECLARE @Role BIGINT=CONVERT(BIGINT,SCOPE_IDENTITY());
INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
VALUES ($org,@Role,'requests.read'),($org,@Role,'requests.write'),($org,@Role,'requests.notes.read');
INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId) VALUES ($org,$actor,@Role);
COMMIT TRANSACTION;
SQL
scope
weather_payload() { jq -nc --argjson t "$1" '{date:"2026-12-27",temperatureC:$t,summary:"Recovery weather fixture"}'; }
temperature=21
request POST /api/weatherforecast/ "$(weather_payload "$temperature")"; expect 201
wid=$(jq -er '.id' "$body"); version=$(jq -er '.version' "$body")
[[ "$wid" =~ ^[1-9][0-9]{0,9}$ && "$version" =~ ^[a-fA-F0-9]{16}$ ]]
start_version=$version
assert_fresh
request GET "/api/weatherforecast/$wid?fresh=false"; expect 200
jq -e --arg v "$version" '.version==$v' "$body" >/dev/null

path="/api/organizations/$org/lab-requests"
request POST "$path" '{"subject":"Recovery replay fixture","notes":null,"lines":["Recovery synthetic receipt"]}'; expect 201
rid=$(jq -er '.requestId' "$body"); rversion=$(jq -er '.version' "$body")
[[ "$rid" =~ ^[1-9][0-9]{0,18}$ && "$rversion" =~ ^[a-fA-F0-9]{16}$ ]]
submit=$(jq -nc --arg v "$rversion" '{version:$v}')
request POST "$path/$rid/submit" "$submit" recovery-replay-v1; expect 200
jq -e --arg id "$rid" --arg org "$org" --arg orig "$rversion" '.requestId==$id and .organizationId==$org and .state=="submitted" and .version!=$orig' "$body" >/dev/null
cp "$body" "$private/submit.json"

# SQL actually stopped; fresh bypass prevents success from cached data.
docker compose stop -t 5 sqlserver
assert_stopped sqlserver
record sql_stopped true
started=$(date +%s%3N)
request GET "/api/weatherforecast/$wid?fresh=true"
[[ "$status" =~ ^5[0-9]{2}$ ]]
code=$(jq -er '.code|select(type=="string")' "$body")
case "$code" in DATABASE_UNAVAILABLE|DATABASE_TIMEOUT|DATABASE_ERROR|RETRY_EXHAUSTED|TIMEOUT) ;; *) echo "Unexpected Result error code"; exit 1;; esac
record sql_offline_http "$status"
record sql_offline_result "$code"
record sql_offline_request_ms "$(( $(date +%s%3N) - started ))"
start=$(date +%s%3N); docker compose start sqlserver
wait_ready "$start" sql_recovery_ms
assert_fresh
scope
record sql_data_scope_restored true

# Cache unavailable: tolerant read must reach SQL; auth scope remains durable.
docker compose stop -t 5 redis
assert_stopped redis
record redis_stopped true
request GET "/api/weatherforecast/$wid?fresh=false"; expect 200
jq -e --arg v "$version" '.version==$v and .temperatureC==21' "$body" >/dev/null
scope
temperature=22
update=$(weather_payload "$temperature" | jq --arg v "$version" '.+{expectedVersion:$v}')
request PUT "/api/weatherforecast/$wid" "$update"; expect 200
version=$(jq -er '.version' "$body")
[[ "$version" =~ ^[a-fA-F0-9]{16}$ && "$version" != "$start_version" ]]
assert_fresh
record redis_offline_sql_read_write true
start=$(date +%s%3N); docker compose start redis
wait_ready "$start" redis_recovery_ms
assert_fresh
request GET "/api/weatherforecast/$wid?fresh=false"; expect 200
# Explicit tolerant read: best-effort invalidation permits old version if Redis is down.
# Measure observed state; neither claim strong consistency nor allow any third/unrelated value.
if jq -e --arg v "$version" '.version==$v and .temperatureC==22' "$body" >/dev/null; then
  record redis_normal_cache_after_recovery fresh
elif jq -e --arg v "$start_version" '.version==$v and .temperatureC==21' "$body" >/dev/null; then
  record redis_normal_cache_after_recovery stale_until_ttl_possible
else
  echo "Unexpected cache state"; exit 1
fi
# Optimistic concurrency must never trust the stale cache.
stale=$(weather_payload 23 | jq --arg v "$start_version" '.+{expectedVersion:$v}')
request PUT "/api/weatherforecast/$wid" "$stale"; expect 409
assert_fresh
record stale_cas_rejected true

# API also hosts the Hangfire server; stop with no grace period, preserve durable volumes.
docker compose stop -t 0 api
assert_stopped api
record api_hangfire_host_stopped true
if curl --silent --max-time 3 --fail "$base/health" >/dev/null; then
  echo "Stopped API unexpectedly served health"; exit 1
fi
start=$(date +%s%3N); docker compose start api
wait_ready "$start" api_hangfire_recovery_ms
# Same signed bearer (not a new session) survives the host restart.
assert_fresh
scope
request POST "$path/$rid/submit" "$submit" recovery-replay-v1; expect 200
cmp -s "$body" "$private/submit.json"
request GET "$path/$rid/history?page=1&pageSize=20"; expect 200
jq -e '.totalCount==2 and ([.items[]|select(.action=="submitted")]|length)==1' "$body" >/dev/null
request GET "/api/organizations/$denied/lab-requests/$rid"; expect 404
jq -e '.code=="ORGANIZATION_NOT_FOUND" and .requestId==null' "$body" >/dev/null
record replay_identical_scope_denied true
# Cross-check durable business counts and rowversion directly in SQL, not just HTTP.
sql <<SQL
SET NOCOUNT ON;
IF (SELECT COUNT(*) FROM dbo.WeatherForecasts WHERE Id=$wid AND TemperatureC=22 AND [Version]=0x$version AND Summary=N'Recovery weather fixture')<>1
 THROW 51000,'Weather version or persisted value mismatch',1;
IF (SELECT COUNT(*) FROM dbo.LabRequests WHERE OrganizationId=$org AND RequestId=$rid AND CreatedByUserId=$actor AND State='submitted')<>1
 OR (SELECT COUNT(*) FROM dbo.LabRequestAudit WHERE OrganizationId=$org AND RequestId=$rid AND ChangeType='submitted')<>1
 OR (SELECT COUNT(*) FROM dbo.LabRequestCommandReceipts WHERE OrganizationId=$org AND RequestId=$rid AND ActorUserId=$actor AND Operation='submit' AND IdempotencyKey='recovery-replay-v1')<>1
 THROW 51000,'Replay multiplied durable writes or lost receipt',1;
SQL
record sql_exact_weather_request_audit_receipt true
record result success
