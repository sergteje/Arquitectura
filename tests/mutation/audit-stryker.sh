#!/usr/bin/env bash
# Exact lock + source commit + bundled reporter graph preflight and published managed graph post-build.
set -euo pipefail
mode="${1:?mode}"; graph="${2:?graph file}"; output="${3:?output directory}"
mkdir -p "$output"
case "$mode" in
  lock)
    jq '[.dependencies["net10.0"]|to_entries[]|select(.value.resolved)|{package:{name:.key,ecosystem:"NuGet"},version:.value.resolved}] | {queries:.}' "$graph" > "$output/osv-lock-queries.json"
    test "$(jq '.queries|length' "$output/osv-lock-queries.json")" = 83
    jq -e '.dependencies["net10.0"].YamlDotNet.resolved == "18.1.2" and .dependencies["net10.0"]["LibGit2Sharp.NativeBinaries"].resolved == "2.0.324"' "$graph" >/dev/null
    ;;
  published)
    jq '[.libraries|to_entries[]|select(.value.type=="package")|.key|split("/")|{package:{name:.[0],ecosystem:"NuGet"},version:.[1]}]|{queries:.}' "$graph" > "$output/osv-published-queries.json"
    jq -e --slurpfile lock "$output/osv-lock-queries.json" '.queries as $actual|($actual|length) > 10 and all($actual[]; . as $p | any($lock[0].queries[]; . == $p))' "$output/osv-published-queries.json" >/dev/null
    ;;
  assets)
    jq -n --slurpfile npm "$graph" '{queries:($npm[0]+[{commit:"12cc3b52ce711628af6ec133230e1d42db601c39"},{package:{name:"llhttp",ecosystem:"OSS-Fuzz"},version:"9.2.1"}])}' > "$output/osv-assets-queries.json"
    ;;
  *) exit 2 ;;
esac
count=$(jq '.queries|length' "$output/osv-$mode-queries.json")
test "$count" -gt 0
curl --fail --silent --show-error --retry 3 --max-time 60 \
  -H 'Content-Type: application/json' --data-binary '{"queries":[{"package":{"name":"YamlDotNet","ecosystem":"NuGet"},"version":"18.1.0"},{"commit":"5853918c4c6a7b12f8becf4bd11ff4362ebb9020"}]}' \
  https://api.osv.dev/v1/querybatch | jq -e 'any(.results[0].vulns[]?; .id == "GHSA-r5w3-c3gf-w53h") and any(.results[1].vulns[]?; .id == "CVE-2026-5917")' >/dev/null
curl --fail --silent --show-error --retry 3 --max-time 60 \
  -H 'Content-Type: application/json' --data-binary @"$output/osv-$mode-queries.json" \
  https://api.osv.dev/v1/querybatch > "$output/osv-$mode-results.json"
jq -e --argjson count "$count" '(.results|length)==$count and all(.results[]; (.vulns // [])|length==0)' "$output/osv-$mode-results.json" >/dev/null
echo "OSV $mode: $count exact versions/commits, zero findings in the queried data"
