#!/usr/bin/env bash
# Isolated Docker only. No SQL host/connection argument, no external database.
set -euo pipefail

max_rows="${1:-10000000}"
output="${2:?Output directory required}"
case "$max_rows" in
  100000|1000000|10000000) ;;
  *) echo "Invalid max_rows" >&2; exit 2 ;;
esac
mkdir -p "$output"
output="$(cd "$output" && pwd)"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
name="arquitectura-partition-lab-$(openssl rand -hex 6)"
image="mcr.microsoft.com/mssql/server:2025-latest"
export MSSQL_SA_PASSWORD="Lab!$(openssl rand -hex 24)a9"
export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"
if [[ "${GITHUB_ACTIONS:-}" == true ]]; then
  printf '::add-mask::%s\n' "$MSSQL_SA_PASSWORD"
fi
cleanup() {
  docker rm -f "$name" >/dev/null 2>&1 || true
}
trap cleanup EXIT

# This intentionally uses only its own networkless disposable server.
docker pull "$image"
docker image inspect "$image" --format '{{.Id}} {{join .RepoDigests " "}}' > "$output/image.txt"
docker_root="$(docker info --format '{{.DockerRootDir}}')"
available="$(df -Pk "$docker_root" | awk 'NR==2 {print $4}')"
if [[ ! "$available" =~ ^[0-9]+$ || "$available" -lt 10485760 ]]; then
  echo "At least 10 GiB of free Docker disk required after image pull." >&2
  exit 1
fi
printf 'Docker free KiB: %s\n' "$available" > "$output/runner.txt"
if [[ "$(awk '/^MemAvailable:/ {print $2}' /proc/meminfo)" -lt 5242880 ]]; then
  echo "At least 5 GiB available memory required." >&2
  exit 1
fi
uname -a >> "$output/runner.txt"
nproc >> "$output/runner.txt"
free -m >> "$output/runner.txt"

docker run --rm -d --name "$name" --network none --cpus 2 --memory 5g \
  -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD \
  -e MSSQL_MEMORY_LIMIT_MB=3000 "$image" >/dev/null

sql() {
  docker exec -i -e SQLCMDPASSWORD "$name" /opt/mssql-tools18/bin/sqlcmd \
    -S tcp:127.0.0.1,1433 -U sa -C -l 15 -b -r1 -y 0 -w 65535 -t 1800 "$@"
}
# The first evidence run proved the engine was listening but the 3s localhost
# readiness query never succeeded. Use explicit IPv4/TCP, longer login timeout,
# and collect the actual probe error rather than suppressing it.
for attempt in $(seq 1 20); do
  if docker exec -i -e SQLCMDPASSWORD "$name" /opt/mssql-tools18/bin/sqlcmd \
      -S tcp:127.0.0.1,1433 -U sa -C -l 15 -b -r1 -Q 'SELECT 1 AS Ready' 2>&1 \
      | sed "s/$MSSQL_SA_PASSWORD/[REDACTED]/g" > "$output/probe.log"; then
    printf 'SQL Server readiness query passed (attempt %s).\n' "$attempt"
    break
  fi
  if [[ "$attempt" == 20 ]]; then
    docker logs "$name" 2>&1 | sed "s/$MSSQL_SA_PASSWORD/[REDACTED]/g" > "$output/startup.log" || true
    echo "SQL readiness query failed; see probe.log and startup.log." >&2
    cat "$output/probe.log"
    exit 1
  fi
  sleep 3
done
sql -d master < "$here/Create.sql" > "$output/create.log" 2>&1
for row_count in 100000 1000000 10000000; do
  [[ "$row_count" -le "$max_rows" ]] || break
  printf 'Loading and verifying %s rows per variant...\n' "$row_count"
  sql -d ArquitecturaPartitionLab -v Rows="$row_count" < "$here/Load.sql" > "$output/load-$row_count.log" 2>&1
  sql -d ArquitecturaPartitionLab < "$here/Measure.sql" > "$output/measure-$row_count.log" 2>&1
  printf 'Completed %s verified rows per variant.\n' "$row_count"
done
