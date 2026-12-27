#!/usr/bin/env bash
[[ "${RECOVERY_PROFILE:-}" == outbox ]] || exit 1
source "$(dirname "${BASH_SOURCE[0]}")/session-fixture.sh"
path="/api/organizations/$org/lab-requests"
request POST "$path" '{"subject":"Recovery outbox fixture","notes":null,"lines":["Recovery synthetic receipt"]}'; expect 201
rid=$(jq -er '.requestId' "$body"); rversion=$(jq -er '.version' "$body")
[[ "$rid" =~ ^[1-9][0-9]{0,18}$ && "$rversion" =~ ^[a-fA-F0-9]{16}$ ]]
cleanup_outbox() {
  sql <<'CLEANUP' >/dev/null 2>&1 || true
SET LOCK_TIMEOUT 5000;
DROP TRIGGER IF EXISTS dbo.TR_RecoveryOutboxAck;
CLEANUP
  rm -rf "$private"
}
trap cleanup_outbox EXIT
# Trigger exists only in this freshly provisioned fixture DB, affects just the
# one submitted event when the ACK is about to commit, never its receiver.
sql <<SQL
CREATE TRIGGER dbo.TR_RecoveryOutboxAck ON dbo.LabRequestOutbox AFTER UPDATE AS
BEGIN
 SET NOCOUNT ON;
 IF EXISTS(SELECT 1 FROM inserted i JOIN dbo.LabRequestAudit a ON a.EventId=i.EventId
   WHERE a.OrganizationId=$org AND a.RequestId=$rid AND a.ChangeType='submitted' AND i.State='completed')
   WAITFOR DELAY '00:00:25';
END;
GO
SQL
submit=$(jq -nc --arg v "$rversion" '{version:$v}')
request POST "$path/$rid/submit" "$submit" recovery-outbox-v1; expect 200
cp "$body" "$private/submit.json"
# Observe in-flight uncommitted ACK and actual SQL WAITFOR; NOLOCK is exclusively
# an observation of dirty state, never evidence of a committed effect.
observed=false
for attempt in $(seq 1 50); do
  if sql <<SQL | grep '^RECOVERY_ACK_WAITING' >/dev/null
SET NOCOUNT ON;
IF EXISTS(SELECT 1 FROM dbo.LabRequestOutbox o WITH(READUNCOMMITTED)
  JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
  WHERE a.OrganizationId=$org AND a.RequestId=$rid AND a.ChangeType='submitted' AND o.State='completed' AND o.AttemptCount=1)
  AND EXISTS(SELECT 1 FROM sys.dm_exec_requests r CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) t
    WHERE r.database_id=DB_ID() AND r.wait_type='WAITFOR' AND (t.text LIKE '%TR_RecoveryOutboxAck%' OR t.text LIKE '%sp_LabRequestOutbox_Complete%'))
  SELECT 'RECOVERY_ACK_WAITING' AS marker;
SQL
  then observed=true; break; fi
  sleep 1
done
[[ "$observed" == true ]] || { echo "Actual ACK wait not observed; no crash claim"; exit 1; }
record actual_outbox_ack_wait_observed true
docker compose stop -t 0 api
assert_stopped api
record outbox_host_stopped true
# Verify ACK transaction rolled back BUT receiver transaction was already committed.
sql <<SQL
SET NOCOUNT ON;
SET LOCK_TIMEOUT 30000;
IF (SELECT COUNT(*) FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
 WHERE a.OrganizationId=$org AND a.RequestId=$rid AND a.ChangeType='submitted' AND o.State='leased' AND o.AttemptCount=1)<>1
 OR (SELECT COUNT(*) FROM dbo.OrganizationNotificationReceipts n JOIN dbo.LabRequestAudit a ON a.EventId=n.EventId
 WHERE a.OrganizationId=$org AND a.RequestId=$rid AND a.ChangeType='submitted' AND n.Outcome='created')<>1
 OR (SELECT COUNT(*) FROM dbo.OrganizationNotifications n JOIN dbo.LabRequestAudit a ON a.EventId=n.EventId
 WHERE a.OrganizationId=$org AND a.RequestId=$rid AND a.ChangeType='submitted')<>1
 THROW 51000,'Outbox ACK did not roll back with exactly one durable receiver effect',1;
DROP TRIGGER dbo.TR_RecoveryOutboxAck;
SQL
record ack_rolled_back_receiver_committed true
start=$(date +%s%3N); docker compose start api
wait_ready "$start" outbox_host_recovery_ms
# Actual 120s lease expiry and periodic worker reclaim; no editing lease timestamps.
recovered=false
for attempt in $(seq 1 70); do
  if sql <<SQL | grep '^RECOVERY_ACK_COMPLETED' >/dev/null
SET NOCOUNT ON;
IF EXISTS(SELECT 1 FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
 WHERE a.OrganizationId=$org AND a.RequestId=$rid AND a.ChangeType='submitted' AND o.State='completed' AND o.AttemptCount=2)
 SELECT 'RECOVERY_ACK_COMPLETED' AS marker;
SQL
  then recovered=true; break; fi
  sleep 3
done
[[ "$recovered" == true ]] || { echo "Actual outbox lease not recovered within bound"; exit 1; }
record outbox_reclaim_ms "$(( $(date +%s%3N) - start ))"
scope
request POST "$path/$rid/submit" "$submit" recovery-outbox-v1; expect 200
cmp -s "$body" "$private/submit.json"
request GET "$path/$rid/history?page=1&pageSize=20"; expect 200
jq -e '.totalCount==2 and ([.items[]|select(.action=="submitted")]|length)==1' "$body" >/dev/null
sql <<SQL
SET NOCOUNT ON;
IF (SELECT COUNT(*) FROM dbo.LabRequestAudit WHERE OrganizationId=$org AND RequestId=$rid AND ChangeType='submitted')<>1
 OR (SELECT COUNT(*) FROM dbo.LabRequestCommandReceipts WHERE OrganizationId=$org AND RequestId=$rid AND ActorUserId=$actor AND Operation='submit' AND IdempotencyKey='recovery-outbox-v1')<>1
 OR (SELECT COUNT(*) FROM dbo.LabRequestOutboxReceipts o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
 WHERE a.OrganizationId=$org AND a.RequestId=$rid AND a.ChangeType='submitted')<>1
 OR (SELECT COUNT(*) FROM dbo.OrganizationNotificationReceipts n JOIN dbo.LabRequestAudit a ON a.EventId=n.EventId
 WHERE a.OrganizationId=$org AND a.RequestId=$rid AND a.ChangeType='submitted' AND n.Outcome='created')<>1
 OR (SELECT COUNT(*) FROM dbo.OrganizationNotifications n JOIN dbo.LabRequestAudit a ON a.EventId=n.EventId
 WHERE a.OrganizationId=$org AND a.RequestId=$rid AND a.ChangeType='submitted')<>1
 THROW 51000,'Outbox recovery or replay duplicated durable event/receipt/notification',1;
SQL
record exact_single_event_receipt_notification true
record result success
