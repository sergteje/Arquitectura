#!/usr/bin/env bash
# Shared fixture for concrete independent local recovery proofs; no configurable endpoint.
set -euo pipefail
[[ "${RECOVERY_DISPOSABLE_LAB:-}" == 1 && "${GITHUB_ACTIONS:-}" == true && "${GITHUB_REPOSITORY:-}" == sergteje/Arquitectura ]]
[[ -n "${RUNNER_TEMP:-}" && -n "${GITHUB_SHA:-}" ]]
base=http://127.0.0.1:8080
umask 077
private=$(mktemp -d "$RUNNER_TEMP/recovery-private.XXXXXX")
trap 'rm -rf "$private"' EXIT
out="$RUNNER_TEMP/recovery-results"
mkdir -p "$out"
case "${RECOVERY_PROFILE:-}" in outbox|backup|pdf|export|import|cache) ;; *) exit 1 ;; esac
receipt="$out/$RECOVERY_PROFILE.tsv"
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
VALUES ($org,@Role,'requests.read'),($org,@Role,'requests.write'),($org,@Role,'requests.notes.read'),($org,@Role,'notifications.read.own');
INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId) VALUES ($org,$actor,@Role);
COMMIT TRANSACTION;
SQL
scope
