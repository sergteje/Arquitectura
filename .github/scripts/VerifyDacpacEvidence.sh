#!/usr/bin/env bash
set -euo pipefail
directory="${1:?DACPAC directory required}"
artifact="${2:?producer artifact name required}"
source_sha="${3:?source SHA required}"
kind="${4:?DACPAC kind required}"
case "$kind" in
  candidate) prefix=database; test "$source_sha" = "$GITHUB_SHA" ;;
  baseline) prefix=database-baseline ;;
  *) echo "Unexpected DACPAC kind" >&2; exit 1 ;;
esac
filename=Arquitectura.Database.dacpac
reference=master.dacpac
manifest="$directory/dacpac-evidence.json"
test -f "$directory/$filename"
test -f "$directory/$reference"
test -f "$manifest"
test "$(find "$directory" -mindepth 1 -maxdepth 1 -type f | wc -l)" -eq 3
digest="$(sha256sum "$directory/$filename" | cut -d ' ' -f 1)"
reference_digest="$(sha256sum "$directory/$reference" | cut -d ' ' -f 1)"
jq -e \
  --arg kind "$kind" \
  --arg repo "$GITHUB_REPOSITORY" \
  --arg event "$GITHUB_EVENT_NAME" \
  --arg run "$GITHUB_RUN_ID" \
  --argjson attempt "$GITHUB_RUN_ATTEMPT" \
  --arg sha "$GITHUB_SHA" \
  --arg source "$source_sha" \
  --arg prefix "$prefix" \
  --arg artifact "$artifact" \
  --arg filename "$filename" \
  --arg digest "$digest" \
  --arg reference "$reference" \
  --arg reference_digest "$reference_digest" \
  '(.schemaVersion == 1)
    and (.kind == $kind)
    and (.repository == $repo)
    and (.event == $event)
    and (.runId == $run)
    and (.runAttempt | type == "number")
    and (.runAttempt >= 1 and .runAttempt <= $attempt)
    and (.candidateSha == $sha)
    and (.sourceSha == $source)
    and (.artifactName == $artifact)
    and (.artifactName == ($prefix + "-" + $run + "-" + (.runAttempt | tostring)))
    and (.filename == $filename)
    and (.sha256 == $digest)
    and (.referenceFilename == $reference)
    and (.referenceSha256 == $reference_digest)' "$manifest" >/dev/null
printf 'Verified same-run %s DACPAC: %s (%s), SDK master (%s)\n' "$kind" "$source_sha" "$digest" "$reference_digest"
