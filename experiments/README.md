# Experiments

On a shared machine, set `WRAP` to a command that takes a lock. It is held for the build and then for one repetition at a time. Existing results are never overwritten.

## Project order

Do other project orders give an earlier signal than plain `dotnet test`?

```sh
make bench RUN_ID=<name>            # three repetitions
make bench RUN_ID=<name> REPETITIONS=5 SEED=7
make report RUN_ID=<name>           # rewrite the report from raw data
```

Each repetition works on a fresh, committed copy of `fixtures/storefront` in the temp folder:

1. Build, then one warm-up run per worker budget. These only create history and are excluded.
2. For each of four edits in a seeded order: apply it, build, run `cutline plan`, then for each worker budget (1, 2, 3) run plain `dotnet test --no-build` and `cutline run` in a seeded order. Revert the edit.

The edits and their expected exit status are declared in `Cutline.Experiments/Scenario.cs`. Commands never overlap.

The result folder holds `events.jsonl` (one line per command), `manifest.json` (conditions, errors, exclusions) and `report.md`, which `analysis/Cutline.Analysis` derives from the events alone. A test checks that committed reports match their raw data.

## Whodunit

Does the complete search find the edits that were built to interact, and what does it cost?

```sh
make bench-whodunit RUN_ID=<name>   # three repetitions of the bundled exercise
```

Each repetition runs `cutline whodunit` on a fresh, committed copy of `fixtures/checkout`, with a guess that is wrong on purpose. The harness takes its own digest of the copy, `.git` included, before and after the search, and counts trial folders left in the temp folder.

The result folder holds `searches.jsonl` (one line per search with the full report: every verdict, trial, recheck and time) and `manifest.json` (conditions, summary, errors, exclusions).
