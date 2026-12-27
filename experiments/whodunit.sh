#!/bin/sh
# Solve the bundled exercise repeatedly and record every verdict. Usage: whodunit.sh <results/run-id> [configuration]
# REPETITIONS (default and minimum 3) may be set. WRAP is put before each repetition, for example a lock.
set -eu
out=$1; configuration=${2:-Release}
repetitions=${REPETITIONS:-3}
[ "$repetitions" -ge 3 ] || { echo "whodunit.sh: at least 3 repetitions are required." >&2; exit 2; }
[ ! -e "$out" ] || { echo "whodunit.sh: $out exists; results are never overwritten." >&2; exit 2; }

root=$(cd "$(dirname "$0")/.." && pwd)
built=bin/$configuration/net10.0
harness=$root/experiments/Cutline.Experiments/$built/Cutline.Experiments.dll
repetition=1
while [ "$repetition" -le "$repetitions" ]; do
  # shellcheck disable=SC2086 # WRAP is a command with arguments.
  ${WRAP:-} dotnet "$harness" solve "$root/src/Cutline.Cli/$built/cutline.dll" "$root/fixtures/checkout" "$out" "$repetition"
  repetition=$((repetition + 1))
done
dotnet "$harness" solve-manifest "$root" "$out" "make bench-whodunit REPETITIONS=$repetitions"
