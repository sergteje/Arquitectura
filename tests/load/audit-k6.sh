#!/usr/bin/env bash
# Audit exactly the trusted upstream graph before compiling and the actual linked modules before running.
set -euo pipefail
mode="${1:?vendor or binary}"; source_file="${2:?source file}"; output="${3:?output directory}"
case "$mode" in
  vendor)
    if grep -q ' => ' "$source_file"; then echo 'Unexpected vendored Go module replacement' >&2; exit 1; fi
    awk '/^# [^ ]+ v[^ ]+$/ {print $2 "\t" substr($3,2)}' "$source_file" ;;
  binary)
    # A local replacement would invalidate the audited source/module provenance.
    if grep -q '^\s*=>' "$source_file"; then echo 'Unexpected Go module replacement' >&2; exit 1; fi
    awk '$1=="dep" && $3~/^v/ {print $2 "\t" substr($3,2)}' "$source_file" ;;
  *) exit 2 ;;
esac | jq -Rn '[inputs|split("\t")|{package:{name:.[0],ecosystem:"Go"},version:.[1]}]+[
  {package:{name:"stdlib",ecosystem:"Go"},version:"1.26.12"},
  {package:{name:"toolchain",ecosystem:"Go"},version:"1.26.12"}] | {queries:.}' > "$output/osv-$mode-queries.json"
count=$(jq '.queries|length' "$output/osv-$mode-queries.json")
if [[ "$mode" == vendor ]]; then
  test "$count" = 94
else
  test "$count" = 86
fi
# The exact pinned build has 92 vendored and 84 linked modules. Both sets also
# include Go stdlib/toolchain. Reject duplicate or non-vendored queries before OSV.
jq -e --argjson count "$count" '[.queries[] | [.package.name, .version]] | unique | length == $count' \
  "$output/osv-$mode-queries.json" >/dev/null
if [[ "$mode" == binary ]]; then
  jq -e --slurpfile vendor "$output/osv-vendor-queries.json" '
    ([.queries[] | [.package.name, .version]] - [$vendor[0].queries[] | [.package.name, .version]]) | length == 0' \
    "$output/osv-binary-queries.json" >/dev/null
fi
# Include a known vulnerable positive control; do not make a network or parsing error look like a clean audit.
curl --fail --silent --show-error --retry 3 --max-time 60 \
  -H 'Content-Type: application/json' --data-binary '{"queries":[{"package":{"name":"go.opentelemetry.io/otel","ecosystem":"Go"},"version":"1.46.0"}]}' \
  https://api.osv.dev/v1/querybatch | jq -e 'any(.results[0].vulns[]?; .id == "GO-2026-6975")' >/dev/null
curl --fail --silent --show-error --retry 3 --max-time 60 \
  -H 'Content-Type: application/json' --data-binary @"$output/osv-$mode-queries.json" \
  https://api.osv.dev/v1/querybatch > "$output/osv-$mode-results.json"
jq -e --argjson count "$count" '(.results|length) == $count and all(.results[]; ((.vulns // [])|length==0) and ((.next_page_token // "") == ""))' \
  "$output/osv-$mode-results.json" >/dev/null

# The signed source is 27 commits ahead of v2.4.0. Check the upstream project
# itself for advisories on that released baseline and for Git-range advisories
# at the pinned commit (not a claim that the source build is v2.4.0).
if [[ "$mode" == vendor ]]; then
  curl --fail --silent --show-error --retry 3 --max-time 60 \
    -H 'Content-Type: application/json' --data-binary '{"queries":[{"package":{"name":"go.k6.io/k6/v2","ecosystem":"Go"},"version":"2.4.0"},{"commit":"3c139175135bee559c5131f55a8bbfe30bb01129"}]}' \
    https://api.osv.dev/v1/querybatch > "$output/osv-k6-source-results.json"
  jq -e '(.results|length)==2 and all(.results[]; ((.vulns // [])|length==0) and ((.next_page_token // "") == ""))' \
    "$output/osv-k6-source-results.json" >/dev/null
fi
echo "OSV $mode: $count exact versions, zero advisories"
