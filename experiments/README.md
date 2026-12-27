# Experiments

One experiment so far: do other project orders give an earlier signal than plain `dotnet test`?

```sh
make bench RUN_ID=<name>            # three repetitions
make bench RUN_ID=<name> REPETITIONS=5 SEED=7
make report RUN_ID=<name>           # rewrite the report from raw data
```

Each repetition works on a fresh, committed copy of `fixtures/storefront` in the temp folder:

1. Build, then one warm-up run per worker budget. These only create history and are excluded.
2. For each of four edits in a seeded order: apply it, build, run `cutline plan`, then for each worker budget (1, 2, 3) run plain `dotnet test --no-build` and `cutline run` in a seeded order. Revert the edit.

The edits and their expected exit status are declared in `Cutline.Experiments/Scenario.cs`. Commands never overlap. On a shared machine, set `WRAP` to a command that takes a lock; it is held for the build and then for one repetition at a time.

The result folder holds `events.jsonl` (one line per command), `manifest.json` (conditions, errors, exclusions) and `report.md`, which `analysis/Cutline.Analysis` derives from the events alone. A test checks that committed reports match their raw data. Existing results are never overwritten.
