#!/bin/sh
# Check the source tree for attribution or tool credits, and that the two rule files match.
# Usage: check-attribution.sh [root]. Works without git so it can check an exported snapshot.
set -u
root="${1:-.}"
patterns="$root/scripts/hooks/attribution-patterns"
[ -s "$patterns" ] || { echo "check-attribution: $patterns is missing or empty." >&2; exit 1; }

if ! cmp -s "$root/AGENTS.md" "$root/CLAUDE.md"; then
  echo "check-attribution: AGENTS.md and CLAUDE.md must exist and be identical." >&2
  exit 1
fi

# The rule file name itself is allowed; everything else that matches is a finding.
# The pattern list, this script and its test necessarily contain the words.
findings=$(find "$root" \
    \( -name .git -o -name bin -o -name obj -o -name artifacts -o -name TestResults -o -name .local \) -prune -o \
    -type f ! -name attribution-patterns ! -name check-attribution.sh ! -name test-guards.sh -print |
  while IFS= read -r file; do
    sed 's/CLAUDE\.md//g' "$file" | grep -EinI -f "$patterns" | sed "s|^|${file#"$root"/}:|"
  done)

if [ -n "$findings" ]; then
  echo "check-attribution: forbidden attribution or tool mention; see AGENTS.md section 1." >&2
  printf '%s\n' "$findings" >&2
  exit 1
fi
echo "check-attribution: ok"
