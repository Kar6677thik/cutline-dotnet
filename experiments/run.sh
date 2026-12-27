#!/bin/sh
# Capture an experiment and write its report. Usage: run.sh <results/run-id> [configuration]
# REPETITIONS (default and minimum 3) and SEED may be set. WRAP is put before each repetition, for example a lock.
set -eu
out=$1; configuration=${2:-Release}
repetitions=${REPETITIONS:-3}; seed=${SEED:-20261226}
[ "$repetitions" -ge 3 ] || { echo "run.sh: at least 3 repetitions are required." >&2; exit 2; }
[ ! -e "$out" ] || { echo "run.sh: $out exists; results are never overwritten." >&2; exit 2; }

root=$(cd "$(dirname "$0")/.." && pwd)
built=bin/$configuration/net10.0
harness=$root/experiments/Cutline.Experiments/$built/Cutline.Experiments.dll
repetition=1
while [ "$repetition" -le "$repetitions" ]; do
  # shellcheck disable=SC2086 # WRAP is a command with arguments.
  ${WRAP:-} dotnet "$harness" capture "$root/src/Cutline.Cli/$built/cutline.dll" \
    "$root/fixtures/storefront" "$out" "$repetition" "$seed"
  repetition=$((repetition + 1))
done
dotnet "$harness" manifest "$root" "$out" "$seed" "make bench REPETITIONS=$repetitions SEED=$seed"
dotnet "$root/analysis/Cutline.Analysis/$built/Cutline.Analysis.dll" "$out"
