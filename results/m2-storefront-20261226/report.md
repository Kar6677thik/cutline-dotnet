# Schedule evaluation: m2-storefront-20261226

Generated from `events.jsonl` by `analysis/Cutline.Analysis`; do not edit. Conditions are in `manifest.json`.
Times are in seconds, written as median [minimum, maximum]. "Workers" is the MSBuild limit `-m`.

**Live** numbers were measured. **Replay** numbers place the suite durations measured in one run in another
order, with the same number of workers. No test was run in a replayed order, so a replay is not a
measurement of that order.

## Data

3 repetition(s), 108 commands, 36 captured runs evaluated. Excluded: 12 warm-up command(s) that only create history, 0 command(s) with an error.

## Live: existing execution through `cutline run`

From the start of `dotnet test --no-build`. "First signal" is the first failure, or the end of the run when nothing failed.

| Scenario | Workers | Runs | Failed tests | First failure | First signal | Makespan | Same exit status as plain |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| api-quantity | 1 | 3 | 1 | 7.13 [5.74, 9.30] | 7.13 [5.74, 9.30] | 28.07 [15.90, 36.50] | 3 of 3 |
| api-quantity | 2 | 3 | 1 | 8.63 [4.77, 11.85] | 8.63 [4.77, 11.85] | 17.50 [10.54, 18.52] | 3 of 3 |
| api-quantity | 3 | 3 | 1 | 8.99 [6.17, 9.00] | 8.99 [6.17, 9.00] | 9.76 [7.16, 15.76] | 3 of 3 |
| catalog-price | 1 | 3 | 2 | 7.08 [6.84, 8.56] | 7.08 [6.84, 8.56] | 32.50 [30.48, 32.62] | 3 of 3 |
| catalog-price | 2 | 3 | 2 | 3.54 [1.71, 3.93] | 3.54 [1.71, 3.93] | 16.45 [9.32, 18.57] | 3 of 3 |
| catalog-price | 3 | 3 | 2 | 4.16 [2.42, 8.60] | 4.16 [2.42, 8.60] | 10.30 [5.99, 12.09] | 3 of 3 |
| identity-rule | 1 | 3 | 1 | 21.62 [19.01, 26.48] | 21.62 [19.01, 26.48] | 23.38 [22.78, 29.56] | 3 of 3 |
| identity-rule | 2 | 3 | 1 | 5.10 [4.11, 9.12] | 5.10 [4.11, 9.12] | 9.07 [5.26, 15.81] | 3 of 3 |
| identity-rule | 3 | 3 | 1 | 8.95 [4.11, 22.65] | 8.95 [4.11, 22.65] | 18.19 [5.08, 32.60] | 3 of 3 |
| passing | 1 | 3 | 0 | n/a | 31.11 [13.72, 53.17] | 31.11 [13.72, 53.17] | 3 of 3 |
| passing | 2 | 3 | 0 | n/a | 7.11 [5.62, 34.70] | 7.11 [5.62, 34.70] | 3 of 3 |
| passing | 3 | 3 | 0 | n/a | 8.66 [5.55, 16.38] | 8.66 [5.55, 16.38] | 3 of 3 |

## Diagnostic overhead

Wall time of the whole process, seen from outside. Each difference pairs `cutline run` with the plain `dotnet test` of the same repetition, edit and budget.

| Workers | Pairs | Plain `dotnet test` | `cutline run` | Difference | Of which reported by Cutline itself |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 12 | 25.29 [13.99, 45.96] | 30.80 [14.42, 53.78] | 0.94 [-31.53, 37.43] | 0.47 [0.38, 0.99] |
| 2 | 12 | 12.77 [7.38, 30.00] | 13.84 [5.75, 35.43] | -1.44 [-20.07, 21.96] | 0.52 [0.44, 0.64] |
| 3 | 12 | 11.82 [2.81, 21.80] | 10.79 [5.92, 33.25] | 0.28 [-14.11, 20.31] | 0.56 [0.41, 1.36] |

`cutline plan`, needed only for reference distances: 4.98 [0.71, 16.07].

## Replay: time to first failure on failing runs

From the start of the first suite. "Live" and "existing order, replayed" describe the same runs; their difference is the error of the replay itself.

| Scenario | Workers | Runs | Live | Existing order, replayed | Declared | Recent failure first | Shortest first | Reference distance first |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| api-quantity | 1 | 3 | 1.87 [0.91, 2.95] | 1.87 [0.91, 2.95] | 1.87 [0.91, 2.95] | 2.95 [0.91, 6.98] | 9.19 [2.84, 13.38] | 1.87 [0.91, 2.95] |
| api-quantity | 2 | 3 | 4.01 [1.06, 4.02] | 4.01 [1.06, 4.02] | 4.01 [1.06, 4.02] | 4.01 [1.06, 4.02] | 4.01 [1.06, 4.02] | 4.01 [1.06, 4.02] |
| api-quantity | 3 | 3 | 2.94 [1.62, 3.14] | 2.94 [1.62, 3.14] | 2.94 [1.62, 3.14] | 2.94 [1.62, 3.14] | 2.94 [1.62, 3.14] | 2.94 [1.62, 3.14] |
| catalog-price | 1 | 3 | 5.95 [1.72, 7.88] | 5.95 [1.72, 7.88] | 5.95 [1.72, 7.88] | 8.26 [7.88, 13.12] | 4.57 [4.12, 12.93] | 4.57 [4.12, 6.39] |
| catalog-price | 2 | 3 | 1.42 [1.02, 3.24] | 1.18 [1.02, 3.24] | 1.18 [1.02, 3.24] | 1.18 [1.02, 3.24] | 1.18 [1.02, 3.24] | 1.18 [1.02, 3.24] |
| catalog-price | 3 | 3 | 1.56 [1.39, 3.58] | 1.52 [1.27, 2.68] | 1.52 [1.27, 2.68] | 1.52 [1.27, 2.68] | 1.52 [1.27, 2.68] | 1.52 [1.27, 2.68] |
| identity-rule | 1 | 3 | 14.09 [4.81, 14.22] | 13.61 [4.32, 13.94] | 13.61 [4.32, 13.94] | 13.61 [4.32, 13.94] | 2.42 [1.16, 13.07] | 1.16 [1.02, 9.11] |
| identity-rule | 2 | 3 | 3.35 [3.20, 4.50] | 3.14 [2.98, 4.14] | 3.14 [2.98, 4.14] | 3.14 [2.98, 4.14] | 3.14 [1.10, 4.14] | 1.10 [1.10, 1.18] |
| identity-rule | 3 | 3 | 2.00 [1.64, 3.34] | 1.64 [1.27, 2.97] | 1.64 [1.27, 2.97] | 1.64 [1.27, 2.97] | 1.64 [1.27, 2.97] | 1.64 [1.27, 2.97] |

## Replay: time to first failure or all-clear on all runs

| Workers | Runs | Live | Existing order, replayed | Declared | Recent failure first | Shortest first | Reference distance first |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 12 | 6.91 [0.91, 46.33] | 6.91 [0.91, 45.87] | 6.91 [0.91, 45.87] | 9.86 [0.91, 45.87] | 10.32 [1.16, 45.87] | 4.35 [0.91, 45.87] |
| 2 | 12 | 3.68 [1.02, 23.06] | 3.62 [1.02, 22.42] | 3.62 [1.02, 22.42] | 3.62 [1.02, 22.42] | 3.62 [1.02, 22.42] | 2.21 [1.02, 22.42] |
| 3 | 12 | 3.04 [1.39, 15.57] | 2.81 [1.27, 15.29] | 2.81 [1.27, 15.29] | 2.81 [1.27, 15.29] | 2.81 [1.27, 15.29] | 2.81 [1.27, 15.29] |

## Replay: makespan on all runs

| Workers | Runs | Live | Existing order, replayed | Declared | Recent failure first | Shortest first | Reference distance first |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 12 | 21.69 [5.76, 46.33] | 21.32 [5.26, 45.87] | 21.32 [5.26, 45.87] | 21.32 [5.26, 45.87] | 21.32 [5.26, 45.87] | 21.32 [5.26, 45.87] |
| 2 | 12 | 8.87 [4.61, 23.06] | 8.63 [4.25, 22.42] | 8.63 [4.25, 22.42] | 8.73 [4.25, 22.42] | 8.63 [4.25, 22.42] | 9.57 [4.25, 22.42] |
| 3 | 12 | 7.35 [3.29, 15.57] | 6.14 [3.29, 15.29] | 6.14 [3.29, 15.29] | 6.14 [3.29, 15.29] | 6.14 [3.29, 15.29] | 6.14 [3.29, 15.29] |

## Does an order help on this workload?

Change in time to first failure against the existing order, both replayed, paired by run; negative is faster.
An order counts as a possible gain only when the median change is negative, larger than the median error of the
replay, and faster in more than half of the runs. Reference distance also has to earn back the time of `cutline plan`.

The edits were chosen by us, so pooled numbers describe this mix and not how often such edits happen. The table
per edit above shows where an order was faster or slower.

| Workers | Order | Failing runs | Change | Faster / equal / slower | Replay error | Runs without usable facts | Possible gain |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | --- |
| 1 | Declared | 9 | 0.00 [0.00, 0.00] | 0 / 9 / 0 | 0.00 | 0 | no |
| 1 | Recent failure first | 9 | 0.00 [0.00, 7.17] | 0 / 6 / 3 | 0.00 | 3 | no |
| 1 | Shortest first | 9 | -0.87 [-12.45, 12.47] | 5 / 0 / 4 | 0.00 | 0 | yes |
| 1 | Reference distance first | 9 | -1.83 [-12.45, 4.67] | 5 / 3 / 1 | 0.00 | 0 | no |
| 2 | Declared | 9 | 0.00 [0.00, 0.00] | 0 / 9 / 0 | 0.00 | 0 | no |
| 2 | Recent failure first | 9 | 0.00 [0.00, 0.00] | 0 / 9 / 0 | 0.00 | 3 | no |
| 2 | Shortest first | 9 | 0.00 [-1.88, 0.00] | 1 / 8 / 0 | 0.00 | 0 | no |
| 2 | Reference distance first | 9 | 0.00 [-3.04, 0.00] | 3 / 6 / 0 | 0.00 | 0 | no |
| 3 | Declared | 9 | 0.00 [0.00, 0.00] | 0 / 9 / 0 | 0.13 | 0 | no |
| 3 | Recent failure first | 9 | 0.00 [0.00, 0.00] | 0 / 9 / 0 | 0.13 | 3 | no |
| 3 | Shortest first | 9 | 0.00 [0.00, 0.00] | 0 / 9 / 0 | 0.13 | 0 | no |
| 3 | Reference distance first | 9 | 0.00 [0.00, 0.00] | 0 / 9 / 0 | 0.13 | 0 | no |

1 of the combinations above show a possible gain in replay. A replay is not a live measurement, so this does not justify changing how tests are run.
