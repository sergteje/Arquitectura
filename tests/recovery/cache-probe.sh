#!/usr/bin/env bash
# Two real development API hosts, same disposable SQL and Redis. No configurable target.
source "$(dirname "$0")/session-fixture.sh"

peer='recovery-cache-peer'
trap 'docker rm -f "$peer" >/dev/null 2>&1 || true; rm -rf "$private"' EXIT
docker compose run -d --no-deps --name "$peer" --publish 127.0.0.1:8082:8080 api >/dev/null
primary='http://127.0.0.1:8080'
secondary='http://127.0.0.1:8082'
base="$secondary"
wait_ready "$(date +%s%3N)" peer_initial_health_ms
[[ "$(docker inspect --format '{{.Id}}' "$peer")" != "$(docker inspect --format '{{.Id}}' arquitectura-api)" ]]
[[ "$(docker inspect --format '{{.State.Running}}' "$peer")" == true ]]
scope
record two_hosts_same_signed_scope true

base="$primary"
weather_date=$(date -u -d tomorrow +%F)
weather_payload() { jq -nc --arg d "$weather_date" --argjson t "$1" '{date:$d,temperatureC:$t,summary:"Recovery weather fixture"}'; }
temperature=21
request POST /api/weatherforecast/ "$(weather_payload "$temperature")"; expect 201
wid=$(jq -er '.id' "$body"); version=$(jq -er '.version' "$body")
[[ "$wid" =~ ^[1-9][0-9]{0,9}$ && "$version" =~ ^[a-fA-F0-9]{16}$ ]]
start_version=$version
item="/api/weatherforecast/$wid"
page='/api/weatherforecast/?page=1&pageSize=20'
assert_detail() {
  request GET "$1"; expect 200
  jq -e --argjson id "$wid" --arg v "$version" --argjson t "$temperature" \
    '.id==$id and .version==$v and .temperatureC==$t and .summary=="Recovery weather fixture"' "$body" >/dev/null
}
assert_page() {
  request GET "$page"; expect 200
  jq -e --argjson id "$wid" --arg v "$version" --argjson t "$temperature" \
    'any(.items[]; .id==$id and .version==$v and .temperatureC==$t)' "$body" >/dev/null
}
assert_detail "$item?fresh=false"
assert_page
# Prove cache population directly, not a successful fallback masquerading as cache hit.
redis() { docker compose exec -T redis redis-cli --raw "$@"; }
generation=$(redis GET query-generation:v2:weatherforecast)
[[ "$generation" =~ ^[0-9a-f]{32}$ ]]
detail_key="query:v2:weatherforecast:$generation:weatherforecast:rv1:$wid"
page_key="query:v2:weatherforecast:$generation:weatherforecast:rv1:all:1:20"
redis GET "$detail_key" | jq -e --arg v "$version" '(.Version // .version)==$v' >/dev/null
redis GET "$page_key" | jq -e --argjson id "$wid" --arg v "$version" \
  'any((.Items // .items)[]; (.Id // .id)==$id and (.Version // .version)==$v)' >/dev/null
[[ "$(redis TTL "$detail_key")" -gt 0 && "$(redis TTL "$page_key")" -gt 0 ]]
base="$secondary"
assert_detail "$item?fresh=false"
assert_page
record both_hosts_tolerant_payload_seeded true

docker compose stop -t 5 redis
assert_stopped redis
assert_detail "$item?fresh=false"
assert_page
scope
record tolerant_fallback_sql_when_redis_offline true
temperature=22
update=$(weather_payload "$temperature" | jq --arg v "$version" '.+{expectedVersion:$v}')
request PUT "$item" "$update"; expect 200
version=$(jq -er '.version' "$body")
[[ "$version" =~ ^[a-fA-F0-9]{16}$ && "$version" != "$start_version" ]]
record host_b_commit_redis_offline true

base="$primary"
assert_detail "$item"
assert_detail "$item?fresh=true"
record host_a_default_sql_while_redis_offline true
start=$(date +%s%3N); docker compose start redis
wait_ready "$start" redis_recovery_ms

observe_tolerant() {
  request GET "$item?fresh=false"; expect 200
  if jq -e --argjson id "$wid" --arg v "$version" '.id==$id and .version==$v and .temperatureC==22' "$body" >/dev/null; then
    record "${1}_detail" fresh
  elif jq -e --argjson id "$wid" --arg v "$start_version" '.id==$id and .version==$v and .temperatureC==21' "$body" >/dev/null; then
    record "${1}_detail" stale
  else
    echo "Unexpected tolerant detail"; exit 1
  fi
  request GET "$page"; expect 200
  if jq -e --argjson id "$wid" --arg v "$version" 'any(.items[]; .id==$id and .version==$v and .temperatureC==22)' "$body" >/dev/null; then
    record "${1}_page" fresh
  elif jq -e --argjson id "$wid" --arg v "$start_version" 'any(.items[]; .id==$id and .version==$v and .temperatureC==21)' "$body" >/dev/null; then
    record "${1}_page" stale
  else
    echo "Unexpected tolerant page"; exit 1
  fi
}
for host in "$primary" "$secondary"; do
  base="$host"
  assert_detail "$item"
  assert_detail "$item?fresh=true"
  scope
  if [[ "$host" == "$primary" ]]; then observe_tolerant host_a; else observe_tolerant host_b; fi
done
record default_and_explicit_fresh_both_hosts_after_recovery true

base="$primary"
stale=$(weather_payload 23 | jq --arg v "$start_version" '.+{expectedVersion:$v}')
request PUT "$item" "$stale"; expect 409
jq -e '.code=="WEATHERFORECAST_CONFLICT"' "$body" >/dev/null
request DELETE "$item?expectedVersion=$start_version"; expect 409
jq -e '.code=="WEATHERFORECAST_CONFLICT"' "$body" >/dev/null
assert_detail "$item"
record stale_cas_update_delete_rejected true
sql <<SQL
SET NOCOUNT ON;
IF (SELECT COUNT(*) FROM dbo.WeatherForecasts WHERE Id=$wid AND TemperatureC=22 AND [Version]=0x$version AND Summary=N'Recovery weather fixture')<>1
 THROW 51000,'Weather version or persisted value mismatch',1;
SQL
record sql_exact_committed_value true

# No process-local marker: restart A with B still live, then restart B with A live.
docker compose stop -t 0 api
[[ "$(docker inspect --format '{{.State.Running}}' arquitectura-api)" == false ]]
base="$secondary"
assert_detail "$item"; scope
base="$primary"
start=$(date +%s%3N); docker compose start api
wait_ready "$start" host_a_recovery_ms
assert_detail "$item"; scope

docker stop -t 0 "$peer" >/dev/null
[[ "$(docker inspect --format '{{.State.Running}}' "$peer")" == false ]]
assert_detail "$item"; scope
base="$secondary"
start=$(date +%s%3N); docker start "$peer" >/dev/null
wait_ready "$start" host_b_recovery_ms
assert_detail "$item"; scope
record default_sql_after_independent_host_restart true

request DELETE "$item?expectedVersion=$version"; expect 204
for host in "$primary" "$secondary"; do
  base="$host"
  for suffix in '' '?fresh=true' '?fresh=false'; do
    request GET "$item$suffix"; expect 404
    jq -e '.code=="WEATHERFORECAST_NOT_FOUND"' "$body" >/dev/null
  done
  scope
done
sql <<SQL
SET NOCOUNT ON;
IF EXISTS (SELECT 1 FROM dbo.WeatherForecasts WHERE Id=$wid)
 THROW 51000,'Weather deletion missing',1;
SQL
record deleted_not_found_all_read_modes_and_scopes true
record result success
