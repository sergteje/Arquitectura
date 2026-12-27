#!/usr/bin/env bash
[[ "${RECOVERY_PROFILE:-}" == import ]] || exit 1
source "$(dirname "${BASH_SOURCE[0]}")/session-fixture.sh"
commit_pid=''
cleanup_import() {
  if [[ -n "$commit_pid" ]]; then kill "$commit_pid" 2>/dev/null || true; wait "$commit_pid" 2>/dev/null || true; fi
  sql <<'CLEANUP' >/dev/null 2>&1 || true
SET LOCK_TIMEOUT 5000;
DROP TRIGGER IF EXISTS dbo.TR_RecoveryImportCommit;
CLEANUP
  rm -rf "$private"
}
trap cleanup_import EXIT
sql <<SQL
INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
SELECT $org,RoleId,p.Code FROM dbo.OrganizationRoles CROSS JOIN (VALUES('documents.read'),('documents.write'),('documents.delete')) p(Code)
WHERE OrganizationId=$org AND Name=N'Recovery lab';
SQL
printf 'Subject,Notes,Line\r\nRecovery import first,,First synthetic line\r\nRecovery import second,,Second synthetic line' > "$private/import.csv"
status=$(curl --silent --show-error --max-time 60 --output "$body" --write-out '%{http_code}' \
 -X POST -H "Authorization: Bearer $token" -H 'Content-Type: text/csv' --data-binary @"$private/import.csv" "$base/api/documents/$org?fileName=fixture.csv")
expect 201
doc=$(jq -er '.id' "$body")
guid='^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$'
[[ "$doc" =~ $guid ]]
preview="/api/organizations/$org/lab-requests/imports/$doc/preview"
commit="/api/organizations/$org/lab-requests/imports/$doc/commit"
request POST "$preview"; expect 200
jq -e --arg id "$doc" '.previewId==$id and .canCommit==true and .committedCount==null and (.rows|length)==2' "$body" >/dev/null
# Immutable source hash and preview already durable before the interrupted HTTP commit.
sql <<SQL
SET NOCOUNT ON;
IF (SELECT COUNT(*) FROM dbo.LabRequestImportPreviews p JOIN dbo.PrivateDocuments d ON d.Id=p.PreviewId
 WHERE p.PreviewId='$doc' AND p.OrganizationId=$org AND p.OwnerUserId=$actor AND p.SourceSha256=d.Sha256 AND p.DataRowCount=2 AND p.HasErrors=0 AND p.CommittedAt IS NULL)<>1
 OR EXISTS(SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=$org)
 THROW 51000,'Fixture preview was not immutable and write-free',1;
GO
CREATE TRIGGER dbo.TR_RecoveryImportCommit ON dbo.LabRequestImportPreviews AFTER UPDATE AS
BEGIN
 SET NOCOUNT ON;
 IF EXISTS(SELECT 1 FROM inserted WHERE PreviewId='$doc' AND OrganizationId=$org AND OwnerUserId=$actor AND CommittedCount=2 AND CommittedAt IS NOT NULL)
   WAITFOR DELAY '00:00:25';
END;
GO
SQL
# One actual HTTP call remains in-flight while the server transaction has staged both rows.
curl --silent --show-error --max-time 60 --output "$private/interrupted-response" --write-out '%{http_code}' \
 -X POST -H "Authorization: Bearer $token" -H 'Content-Type: application/json' "$base$commit" > "$private/interrupted-status" 2>/dev/null &
commit_pid=$!
observed=false
for attempt in $(seq 1 50); do
  if sql <<SQL | grep '^RECOVERY_IMPORT_WAITING' >/dev/null
SET NOCOUNT ON;
IF EXISTS(SELECT 1 FROM dbo.LabRequestImportPreviews WITH(READUNCOMMITTED) WHERE PreviewId='$doc' AND CommittedCount=2 AND CommittedAt IS NOT NULL)
 AND (SELECT COUNT(*) FROM dbo.LabRequests WITH(READUNCOMMITTED) WHERE OrganizationId=$org AND CreatedByUserId=$actor)=2
 AND EXISTS(SELECT 1 FROM sys.dm_exec_requests r CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) t
 WHERE r.database_id=DB_ID() AND r.wait_type='WAITFOR'
 AND (t.text LIKE '%TR_RecoveryImportCommit%' OR t.text LIKE '%sp_LabRequestImport_Commit%'))
 SELECT 'RECOVERY_IMPORT_WAITING' AS marker;
SQL
  then observed=true; break; fi
  if ! kill -0 "$commit_pid" 2>/dev/null; then break; fi
  sleep 1
done
[[ "$observed" == true ]] || { echo "Actual import transaction wait not observed"; exit 1; }
record actual_import_commit_wait_observed true
docker compose stop -t 0 api
assert_stopped api
record import_host_stopped true
if wait "$commit_pid"; then
  echo "Interrupted HTTP unexpectedly returned success"; exit 1
else
  interrupted_rc=$?
fi
commit_pid=''
[[ "$(cat "$private/interrupted-status")" == 000 ]]
record interrupted_import_transport_exit "$interrupted_rc"
# Transaction must roll back both business rows, lines, audit/outbox and preview receipt.
sql <<SQL
SET NOCOUNT ON;
SET LOCK_TIMEOUT 30000;
IF (SELECT COUNT(*) FROM dbo.LabRequestImportPreviews WHERE PreviewId='$doc' AND OrganizationId=$org AND OwnerUserId=$actor AND CommittedAt IS NULL AND CommittedCount IS NULL)<>1
 OR EXISTS(SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=$org)
 OR EXISTS(SELECT 1 FROM dbo.LabRequestLines WHERE OrganizationId=$org)
 OR EXISTS(SELECT 1 FROM dbo.LabRequestAudit WHERE OrganizationId=$org)
 THROW 51000,'Interrupted import left partial effects or lost preview',1;
DROP TRIGGER dbo.TR_RecoveryImportCommit;
SQL
record import_transaction_rolled_back_all_effects true
start=$(date +%s%3N); docker compose start api
wait_ready "$start" import_host_recovery_ms
# Explicit same immutable preview commit/replay, no generic blind retry of writes.
request POST "$commit"; expect 200
jq -e --arg id "$doc" '.previewId==$id and .requestCount==2 and .committedAt!=null' "$body" >/dev/null
cp "$body" "$private/import-receipt.json"
request POST "$commit"; expect 200
cmp -s "$body" "$private/import-receipt.json"
request POST "/api/organizations/$denied/lab-requests/imports/$doc/commit"; expect 404
sql <<SQL
SET NOCOUNT ON;
IF (SELECT COUNT(*) FROM dbo.LabRequestImportPreviews WHERE PreviewId='$doc' AND OrganizationId=$org AND OwnerUserId=$actor AND CommittedAt IS NOT NULL AND CommittedCount=2)<>1
 OR (SELECT COUNT(*) FROM dbo.LabRequests WHERE OrganizationId=$org AND CreatedByUserId=$actor AND State='draft')<>2
 OR (SELECT COUNT(*) FROM dbo.LabRequestLines WHERE OrganizationId=$org)<>2
 OR (SELECT COUNT(*) FROM dbo.LabRequestAudit WHERE OrganizationId=$org AND ChangeType='created')<>2
 OR (SELECT COUNT(*) FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId=$org)<>2
 THROW 51000,'Recovered import/replay multiplied durable writes or lost rows',1;
SQL
record import_same_receipt_two_rows_lines_audit_outbox true
record result success
