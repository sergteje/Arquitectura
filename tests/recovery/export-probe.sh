#!/usr/bin/env bash
[[ "${RECOVERY_PROFILE:-}" == export ]] || exit 1
source "$(dirname "${BASH_SOURCE[0]}")/session-fixture.sh"
cleanup_export() {
  sql <<'CLEANUP' >/dev/null 2>&1 || true
SET LOCK_TIMEOUT 5000;
DROP TRIGGER IF EXISTS dbo.TR_RecoveryExportCompletion;
CLEANUP
  rm -rf "$private"
}
trap cleanup_export EXIT
path="/api/organizations/$org/lab-requests"
request POST "$path" '{"subject":"Recovery export fixture","notes":null,"lines":["Recovery synthetic export line"]}'; expect 201
rid=$(jq -er '.requestId' "$body")
[[ "$rid" =~ ^[1-9][0-9]{0,18}$ ]]
sql <<SQL
CREATE TRIGGER dbo.TR_RecoveryExportCompletion ON dbo.ExportRequests AFTER UPDATE AS
BEGIN
 SET NOCOUNT ON;
 IF EXISTS(SELECT 1 FROM inserted WHERE OrganizationId=$org AND UserId=$actor AND TableKey='LabRequests' AND Status='Completed')
   WAITFOR DELAY '00:00:25';
END;
GO
SQL
grid="/api/organizations/$org/datatable"
payload=$(jq -nc --arg id "$rid" '{format:"csv",allFiltered:true,page:1,pageSize:20,sorting:[],filters:[{id:"Id",operator:"equals",value:$id}]}')
request POST "$grid/LabRequests/export" "$payload"; expect 202
job=$(jq -er '.requestId' "$body")
guid='^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$'
[[ "$job" =~ $guid ]]
observed=false
for attempt in $(seq 1 60); do
  if sql <<SQL | grep '^RECOVERY_EXPORT_WAITING' >/dev/null
SET NOCOUNT ON;
IF EXISTS(SELECT 1 FROM dbo.ExportRequests WITH(READUNCOMMITTED) WHERE RequestId='$job' AND OrganizationId=$org AND UserId=$actor AND Status='Completed' AND Attempts=1)
 AND EXISTS(SELECT 1 FROM sys.dm_exec_requests r CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) t
 WHERE r.database_id=DB_ID() AND r.wait_type='WAITFOR'
 AND (t.text LIKE '%TR_RecoveryExportCompletion%' OR t.text LIKE '%sp_CompleteExportRequest%'))
 SELECT 'RECOVERY_EXPORT_WAITING' AS marker;
SQL
  then observed=true; break; fi
  sleep 1
done
[[ "$observed" == true ]] || { echo "Actual export completion wait not observed"; exit 1; }
file="LabRequests-$(printf '%s' "${job//-/}" | tr '[:upper:]' '[:lower:]').csv"
# Immutable file was published by the actual writer before the SQL ACK.
before_hash=$(docker compose exec -T api sh -ec 'sha256sum "$DataTable__Export__OutputDirectory/scoped/$1"' -- "$file" | cut -d' ' -f1)
[[ "$before_hash" =~ ^[a-f0-9]{64}$ ]]
record actual_export_completion_wait_and_file_observed true
docker compose stop -t 0 api
assert_stopped api
record export_host_stopped true
sql <<SQL
SET NOCOUNT ON;
SET LOCK_TIMEOUT 30000;
IF (SELECT COUNT(*) FROM dbo.ExportRequests WHERE RequestId='$job' AND OrganizationId=$org AND UserId=$actor AND Status='Processing' AND Attempts=1 AND FileName IS NULL AND FilePath IS NULL)<>1
 THROW 51000,'Export completion did not roll back to original processing lease',1;
DROP TRIGGER dbo.TR_RecoveryExportCompletion;
SQL
record export_terminal_transaction_rolled_back true
start=$(date +%s%3N); docker compose start api
wait_ready "$start" export_host_recovery_ms
# Actual 10-minute worker lease. No edit to expiry/dispatch or artificial claim.
complete=false
for attempt in $(seq 1 150); do
  request GET "$grid/exports/$job"; expect 200
  state=$(jq -er '.status' "$body")
  case "$state" in
    Completed) complete=true; break ;;
    Failed) echo "Unexpected terminal export state"; exit 1 ;;
  esac
  sleep 5
done
[[ "$complete" == true ]]
jq -e --arg file "$file" '.fileName==$file' "$body" >/dev/null
record export_actual_reclaim_ms "$(( $(date +%s%3N) - start ))"
request GET "$grid/exports/$job/download"; expect 200
hash=$(sha256sum "$body" | cut -d' ' -f1)
[[ "$hash" == "$before_hash" ]]
grep -Fq 'Recovery export fixture' "$body"
grep -Fq "$rid" "$body"
record export_bytes "$(wc -c < "$body")"
request GET "/api/organizations/$denied/datatable/exports/$job/download"; expect 404
request GET "/api/datatable/exports/$job/download"; expect 404
sql <<SQL
SET NOCOUNT ON;
IF (SELECT COUNT(*) FROM dbo.ExportRequests WHERE RequestId='$job' AND OrganizationId=$org AND UserId=$actor AND Status='Completed' AND Attempts=2 AND FileName='$file' AND FilePath IS NOT NULL)<>1
 OR (SELECT COUNT(*) FROM dbo.ExportRequests WHERE OrganizationId=$org AND UserId=$actor AND TableKey='LabRequests')<>1
 THROW 51000,'Expected one recovered completed export intent and immutable filename',1;
SQL
record export_same_immutable_hash_scope_verified true
record result success
