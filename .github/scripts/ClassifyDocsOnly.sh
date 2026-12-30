#!/usr/bin/env bash
set -euo pipefail

# The allowlist is intentionally positive, small and independent of file contents.
# Everything else (including workflows, quality evidence and agent rules) requires Grid.
classify_raw() {
  local header path seen=0 old_mode new_mode status
  local record_re='^:([0-9]{6}) ([0-9]{6}) [0-9a-f]{40} [0-9a-f]{40} ([AM])$'
  while true; do
    header=''
    if ! IFS= read -r -d '' header; then
      [[ -z "$header" ]] || return 1
      break
    fi
    IFS= read -r -d '' path || return 1
    [[ "$header" =~ $record_re ]] || return 1
    old_mode=${BASH_REMATCH[1]}
    new_mode=${BASH_REMATCH[2]}
    status=${BASH_REMATCH[3]}
    [[ "$new_mode" == 100644 ]] || return 1
    case "$status" in
      A) [[ "$old_mode" == 000000 ]] || return 1 ;;
      M) [[ "$old_mode" == 100644 ]] || return 1 ;;
    esac
    [[ "$path" == README.md || "$path" =~ ^docs/[A-Za-z0-9][A-Za-z0-9._-]*\.md$ ]] || return 1
    seen=1
  done
  [[ "$seen" == 1 ]]
}

classify_git() (
  local event="$1" base="$2" head="$3" raw
  [[ "$event" == pull_request || "$event" == push ]] || return 1
  [[ "$base" =~ ^[0-9a-f]{40}$ && "$head" =~ ^[0-9a-f]{40}$ ]] || return 1
  [[ "$(git rev-parse --verify HEAD)" == "$head" ]] || return 1
  [[ "$(git rev-parse --verify "$base^{commit}")" == "$base" ]] || return 1
  if [[ "$event" == pull_request ]]; then
    # PR checks use the exact merge candidate, not an arbitrary branch-tip diff.
    [[ "$(git rev-parse --verify 'HEAD^1')" == "$base" ]] || return 1
  else
    git merge-base --is-ancestor "$base" "$head" || return 1
  fi
  raw="$(mktemp)" || return 1
  trap 'rm -f "$raw"' EXIT
  # Treat renames as delete+add. Deletions, unusual modes and any non-allowlisted
  # path are deliberately classified as full; NUL framing preserves exact names.
  git diff --raw --no-abbrev --no-renames --no-ext-diff --no-textconv -z "$base" "$head" -- > "$raw" || return 1
  classify_raw < "$raw"
)

self_test() {
  local h='1111111111111111111111111111111111111111'
  local z='0000000000000000000000000000000000000000'
  local modify=":100644 100644 $h $h M"
  local add=":000000 100644 $z $h A"
  local delete=":100644 000000 $h $z D"
  local symlink=":000000 120000 $z $h A"
  local executable=":100644 100755 $h $h M"
  printf '%s\0%s\0' "$modify" README.md | classify_raw
  printf '%s\0%s\0' "$add" docs/example.md | classify_raw
  printf '%s\0%s\0%s\0%s\0' "$modify" README.md "$add" docs/new.md | classify_raw
  if printf '%s\0%s\0' "$modify" src/Code.cs | classify_raw; then return 1; fi
  if printf '%s\0%s\0%s\0%s\0' "$modify" README.md "$modify" src/Code.cs | classify_raw; then return 1; fi
  if printf '%s\0%s\0%s\0%s\0' "$delete" docs/old.md "$add" docs/new.md | classify_raw; then return 1; fi
  if printf '%s\0%s\0' "$delete" docs/old.md | classify_raw; then return 1; fi
  if printf '%s\0%s\0' "$modify" tests/mutation/README.md | classify_raw; then return 1; fi
  if printf '%s\0%s\0' "$modify" AGENTS.md | classify_raw; then return 1; fi
  if printf '%s\0%s\0' "$modify" docs/nested/note.md | classify_raw; then return 1; fi
  if printf '%s\0%s\0' "$symlink" docs/link.md | classify_raw; then return 1; fi
  if printf '%s\0%s\0' "$executable" docs/note.md | classify_raw; then return 1; fi
  if printf '%s\0%s' "$modify" README.md | classify_raw; then return 1; fi
  if printf '%s' '' | classify_raw; then return 1; fi
  if classify_git push invalid "$h"; then return 1; fi
  if classify_git workflow_dispatch "$h" "$h"; then return 1; fi
  echo 'Grid scope classifier: 16 deterministic cases passed' >&2
}

if [[ "${1:-}" == --self-test ]]; then
  self_test
elif [[ "$#" -ne 3 ]]; then
  echo false
elif classify_git "$1" "$2" "$3"; then
  echo true
else
  echo false
fi
