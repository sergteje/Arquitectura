#!/usr/bin/env bash
[[ "${RECOVERY_PROFILE:-}" == pdf ]] || exit 1
source "$(dirname "${BASH_SOURCE[0]}")/session-fixture.sh"
cleanup_pdf() {
  sql <<'CLEANUP' >/dev/null 2>&1 || true
SET LOCK_TIMEOUT 5000;
DROP TRIGGER IF EXISTS dbo.TR_RecoveryPdfDocumentReady;
CLEANUP
  rm -rf "$private"
}
trap cleanup_pdf EXIT
sql <<SQL
INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
SELECT $org,RoleId,p.Code FROM dbo.OrganizationRoles CROSS JOIN (VALUES('documents.read'),('documents.write')) p(Code)
WHERE OrganizationId=$org AND Name=N'Recovery lab';
SQL
path="/api/organizations/$org/lab-requests"
request POST "$path" '{"subject":"Recovery PDF fixture","notes":null,"lines":["Recovery synthetic PDF line"]}'; expect 201
rid=$(jq -er '.requestId' "$body"); source_version=$(jq -er '.version' "$body")
[[ "$rid" =~ ^[1-9][0-9]{0,18}$ && "$source_version" =~ ^[a-fA-F0-9]{16}$ ]]
sql <<SQL
CREATE TRIGGER dbo.TR_RecoveryPdfDocumentReady ON dbo.PrivateDocuments AFTER UPDATE AS
BEGIN
 SET NOCOUNT ON;
 IF EXISTS(SELECT 1 FROM inserted i JOIN deleted d ON d.Id=i.Id WHERE i.OrganizationId=$org AND i.SourceRequestId=$rid AND i.ContentType='application/pdf' AND d.State=0 AND i.State=1)
   WAITFOR DELAY '00:00:25';
END;
GO
SQL
report="/api/documents/$org/reports"
request POST "$report/$rid" '{"locale":"en-US"}'; expect 202
job=$(jq -er '.id' "$body")
guid='^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$'
[[ "$job" =~ $guid ]]
# Actual renderer produced a staged private file and SQL completion is waiting,
# but uncommitted dirty observation cannot be treated as published.
old_document=''
for attempt in $(seq 1 100); do
  marker=$(sql <<SQL | sed -n 's/.*RECOVERY_PDF_WAITING:\([0-9a-fA-F-]\{36\}\).*/\1/p'
SET NOCOUNT ON;
IF EXISTS(SELECT 1 FROM sys.dm_exec_requests r CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) t
 CROSS APPLY sys.dm_exec_input_buffer(r.session_id,r.request_id) ib
 WHERE r.database_id=DB_ID() AND r.wait_type='WAITFOR'
 AND (t.text LIKE '%TR_RecoveryPdfDocumentReady%' OR t.text LIKE '%sp_PdfReport_Complete%' OR ib.event_info LIKE '%sp_PdfReport_Complete%'))
 SELECT CONCAT('RECOVERY_PDF_WAITING:',CONVERT(varchar(36),j.DocumentId)) AS marker
 FROM dbo.PdfReportJobs j WITH(READUNCOMMITTED) JOIN dbo.PrivateDocuments d WITH(READUNCOMMITTED) ON d.Id=j.DocumentId
 WHERE j.Id='$job' AND j.State='Running' AND j.AttemptCount=1 AND d.State=1;
SQL
  )
  if [[ "$marker" =~ $guid ]]; then old_document=$marker; break; fi
  sleep 1
done
if ! [[ "$old_document" =~ $guid ]]; then
  echo "Actual PDF terminal SQL wait not observed; categorical diagnostics only"
  sql <<SQL
SET NOCOUNT ON;
SELECT CONCAT('PDF_STATE:',State,':attempt=',AttemptCount,':code=',COALESCE(ErrorCode,'none')) AS marker
FROM dbo.PdfReportJobs WITH(READUNCOMMITTED) WHERE Id='$job';
SELECT StateName,COUNT(*) AS Jobs FROM [HangFire].[Job] WITH(READUNCOMMITTED)
WHERE InvocationData LIKE '%PdfReportJob%' GROUP BY StateName;
SQL
  docker compose logs --no-color api | grep -Eo 'PDF_[A-Z_]{1,48}|DOCUMENT_[A-Z_]{1,48}|DllNotFoundException|FileNotFoundException|TypeInitializationException|InvalidOperationException|DocumentComposeException|FontNotFoundException|QuestPDF[^[:space:]]{0,80}Exception' | sort | uniq -c || true
  exit 1
fi
record actual_pdf_completion_wait_observed true
docker compose stop -t 0 api
assert_stopped api
record pdf_host_stopped true
sql <<SQL
SET NOCOUNT ON;
SET LOCK_TIMEOUT 30000;
IF (SELECT COUNT(*) FROM dbo.PdfReportJobs WHERE Id='$job' AND State='Running' AND AttemptCount=1 AND DocumentId='$old_document')<>1
 OR (SELECT COUNT(*) FROM dbo.PrivateDocuments WHERE Id='$old_document' AND State=0 AND OrganizationId=$org AND OwnerUserId=$actor)<>1
 THROW 51000,'PDF completion did not roll back to the original leased job/pending document',1;
DROP TRIGGER dbo.TR_RecoveryPdfDocumentReady;
SQL
record pdf_terminal_transaction_rolled_back true
start=$(date +%s%3N); docker compose start api
wait_ready "$start" pdf_host_recovery_ms
# Actual 5-minute lease, unchanged. No timestamp edits or forced expiry.
completed=false
for attempt in $(seq 1 100); do
  request GET "$report/$job"; expect 200
  state=$(jq -er '.state' "$body")
  case "$state" in
    Completed) completed=true; break ;;
    Failed|Cancelled) echo "Unexpected terminal PDF state"; exit 1 ;;
  esac
  sleep 4
done
[[ "$completed" == true ]]
new_document=$(jq -er '.documentId' "$body")
[[ "$new_document" =~ $guid && "$new_document" != "$old_document" ]]
record pdf_actual_reclaim_ms "$(( $(date +%s%3N) - start ))"
request GET "/api/documents/$org/$new_document/content"; expect 200
[[ "$(head -c 5 "$body")" == '%PDF-' ]]
hash=$(sha256sum "$body" | cut -d' ' -f1)
bytes=$(wc -c < "$body")
[[ "$hash" =~ ^[a-f0-9]{64}$ && "$bytes" -gt 100 ]]
request GET "/api/documents/$org/$old_document/content"; expect 404
request GET "/api/documents/$denied/$new_document/content"; expect 404
sql <<SQL
SET NOCOUNT ON;
IF (SELECT COUNT(*) FROM dbo.PdfReportJobs WHERE Id='$job' AND State='Completed' AND AttemptCount=2 AND DocumentId='$new_document')<>1
 OR (SELECT COUNT(*) FROM dbo.PrivateDocuments WHERE OrganizationId=$org AND OwnerUserId=$actor AND SourceRequestId=$rid AND State=1 AND Id='$new_document' AND SourceVersion=0x$source_version AND Sha256=0x$hash AND SizeBytes=$bytes)<>1
 OR (SELECT COUNT(*) FROM dbo.PrivateDocuments WHERE OrganizationId=$org AND SourceRequestId=$rid AND State=1)<>1
 OR EXISTS(SELECT 1 FROM dbo.PrivateDocuments WHERE Id='$old_document' AND State=1)
 THROW 51000,'Expected one correct ready private PDF and recovered second attempt',1;
SQL
record pdf_one_download_hash_scope_verified true
record pdf_bytes "$bytes"
record result success
