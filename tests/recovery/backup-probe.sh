#!/usr/bin/env bash
[[ "${RECOVERY_PROFILE:-}" == backup ]] || exit 1
source "$(dirname "${BASH_SOURCE[0]}")/session-fixture.sh"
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
request POST "$path" '{"subject":"Recovery backup fixture","notes":null,"lines":["Recovery synthetic receipt"]}'; expect 201
rid=$(jq -er '.requestId' "$body"); rversion=$(jq -er '.version' "$body")
[[ "$rid" =~ ^[1-9][0-9]{0,18}$ && "$rversion" =~ ^[a-fA-F0-9]{16}$ ]]
submit=$(jq -nc --arg v "$rversion" '{version:$v}')
request POST "$path/$rid/submit" "$submit" recovery-backup-v1; expect 200
jq -e --arg id "$rid" --arg org "$org" --arg orig "$rversion" '.requestId==$id and .organizationId==$org and .state=="submitted" and .version!=$orig' "$body" >/dev/null
cp "$body" "$private/submit.json"

# Restore to a new database; never overwrite the live source even in this disposable lab.
# Back up the SQL transactionally consistent state containing the original version + receipt.
start=$(date +%s%3N)
sql <<'SQL'
SET NOCOUNT ON;
IF DB_ID(N'ArquitecturaRecovery') IS NOT NULL
 THROW 51000,'Restore target must not exist',1;
BACKUP DATABASE [Arquitectura] TO DISK=N'/var/opt/mssql/data/recovery-fixture.bak'
 WITH INIT,CHECKSUM,STATS=10;
RESTORE VERIFYONLY FROM DISK=N'/var/opt/mssql/data/recovery-fixture.bak' WITH CHECKSUM;
SQL
record backup_checksum_verified_ms "$(( $(date +%s%3N) - start ))"
# Commit a newer source revision after backup to distinguish RPO, not claim zero data loss.
new_temperature=24
update=$(weather_payload "$new_temperature" | jq --arg v "$version" '.+{expectedVersion:$v}')
request PUT "/api/weatherforecast/$wid" "$update"; expect 200
new_version=$(jq -er '.version' "$body")
[[ "$new_version" =~ ^[a-fA-F0-9]{16}$ && "$new_version" != "$start_version" ]]
start=$(date +%s%3N)
sql <<'SQL'
SET NOCOUNT ON;
IF DB_ID(N'ArquitecturaRecovery') IS NOT NULL OR DB_NAME()<>N'Arquitectura'
 THROW 51000,'Restore target must be separate',1;
IF (SELECT COUNT(*) FROM sys.database_files)<>2
 THROW 51000,'Unexpected disposable database file shape',1;
DECLARE @Data sysname=(SELECT name FROM sys.database_files WHERE type=0),
        @Log sysname=(SELECT name FROM sys.database_files WHERE type=1);
IF @Data IS NULL OR @Log IS NULL THROW 51000,'Missing logical data/log file',1;
DECLARE @Restore nvarchar(max)=N'RESTORE DATABASE [ArquitecturaRecovery] FROM DISK=N''/var/opt/mssql/data/recovery-fixture.bak'' WITH CHECKSUM,RECOVERY, MOVE '
 + QUOTENAME(@Data,'''') + N' TO N''/var/opt/mssql/data/ArquitecturaRecovery.mdf'', MOVE '
 + QUOTENAME(@Log,'''') + N' TO N''/var/opt/mssql/data/ArquitecturaRecovery.ldf'', STATS=10';
EXEC (@Restore);
DBCC CHECKDB(N'ArquitecturaRecovery') WITH NO_INFOMSGS, ALL_ERRORMSGS;
SQL
record restore_and_checkdb_ms "$(( $(date +%s%3N) - start ))"
sql <<SQL
SET NOCOUNT ON;
IF (SELECT COUNT(*) FROM dbo.WeatherForecasts WHERE Id=$wid AND TemperatureC=24 AND [Version]=0x$new_version AND Summary=N'Recovery weather fixture')<>1
 OR (SELECT COUNT(*) FROM ArquitecturaRecovery.dbo.WeatherForecasts WHERE Id=$wid AND TemperatureC=21 AND [Version]=0x$start_version AND Summary=N'Recovery weather fixture')<>1
 THROW 51000,'Restored rowversion/data or newer source revision mismatch',1;
IF (SELECT COUNT(*) FROM ArquitecturaRecovery.dbo.Organizations WHERE Id IN ($org,$denied) AND IsActive=1)<>2
 OR (SELECT COUNT(*) FROM ArquitecturaRecovery.dbo.OrganizationMemberships WHERE OrganizationId=$org AND UserId=$actor AND IsActive=1)<>1
 OR EXISTS(SELECT 1 FROM ArquitecturaRecovery.dbo.OrganizationMemberships WHERE OrganizationId=$denied AND UserId=$actor)
 THROW 51000,'Restored organization or membership isolation mismatch',1;
IF (SELECT COUNT(*) FROM ArquitecturaRecovery.dbo.LabRequests WHERE OrganizationId=$org AND RequestId=$rid AND CreatedByUserId=$actor AND State='submitted')<>1
 OR (SELECT COUNT(*) FROM ArquitecturaRecovery.dbo.LabRequestLines WHERE OrganizationId=$org AND RequestId=$rid)<>1
 OR (SELECT COUNT(*) FROM ArquitecturaRecovery.dbo.LabRequestAudit WHERE OrganizationId=$org AND RequestId=$rid AND ChangeType='submitted')<>1
 OR (SELECT COUNT(*) FROM ArquitecturaRecovery.dbo.LabRequestCommandReceipts WHERE OrganizationId=$org AND RequestId=$rid AND ActorUserId=$actor AND Operation='submit' AND IdempotencyKey='recovery-backup-v1')<>1
 THROW 51000,'Restored request/line/audit/receipt mismatch',1;
SQL
record restored_exact_data_scope_and_backup_boundary true
# Use actual existing API image against restored copy for application-level recovery.
cat > "$private/restore-compose.yml" <<'YAML'
services:
  api:
    environment:
      - ConnectionStrings__DefaultConnection=Server=sqlserver;Database=ArquitecturaRecovery;User=sa;Password=${SA_PASSWORD:?};TrustServerCertificate=True
YAML
start=$(date +%s%3N)
docker compose -f docker-compose.yml -f "$private/restore-compose.yml" up -d --no-deps --force-recreate api
wait_ready "$start" restored_api_health_ms
# Same bearer is interpreted against restored SQL state; fresh bypass excludes cache.
assert_fresh
scope
request POST "$path/$rid/submit" "$submit" recovery-backup-v1; expect 200
cmp -s "$body" "$private/submit.json"
request GET "$path/$rid/history?page=1&pageSize=20"; expect 200
jq -e '.totalCount==2 and ([.items[]|select(.action=="submitted")]|length)==1' "$body" >/dev/null
request GET "/api/organizations/$denied/lab-requests/$rid"; expect 404
jq -e '.code=="ORGANIZATION_NOT_FOUND" and .requestId==null' "$body" >/dev/null
record restored_api_same_bearer_same_receipt_scope true
record result success
