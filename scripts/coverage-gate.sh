#!/bin/sh
# Enforce line coverage separately for the domain and application layers.
# Usage: coverage-gate.sh <minimum-percent> <cobertura.xml>...
# A line counts as covered when any report covers it.
set -eu
minimum=$1; shift
[ "$#" -gt 0 ] && [ -s "$1" ] || { echo "coverage-gate: no coverage report." >&2; exit 1; }

awk -v minimum="$minimum" '
  function attribute(name,   text) {
    if (!match($0, name "=\"[^\"]*\"")) return ""
    text = substr($0, RSTART, RLENGTH)
    sub("^" name "=\"", "", text); sub("\"$", "", text)
    return text
  }
  /<class / {
    file = attribute("filename"); gsub(/\\/, "/", file)
    layer = file ~ /Cutline\.Core\/Domain\// ? "domain" : file ~ /Cutline\.Core\/Application\// ? "application" : ""
  }
  /<line / && layer != "" {
    key = layer SUBSEP file SUBSEP attribute("number")
    if (!(key in hits)) { hits[key] = 0; total[layer]++ }
    if (attribute("hits") + 0 > 0 && !hits[key]) { hits[key] = 1; covered[layer]++ }
  }
  END {
    split("domain application", layers, " ")
    for (i = 1; i <= 2; i++) {
      name = layers[i]
      if (!total[name]) { printf "coverage-gate: no lines found for %s\n", name; failed = 1; continue }
      percent = 100 * covered[name] / total[name]
      printf "coverage-gate: %-11s %d/%d lines, %.1f%% (minimum %d%%)\n", name, covered[name], total[name], percent, minimum
      if (percent < minimum) failed = 1
    }
    exit failed
  }' "$@"
