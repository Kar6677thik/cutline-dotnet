# Roadmap

Scope comes from [SPEC.md](SPEC.md). A box is ticked only when its check has run and passed.

## M0: Foundations

- [x] Rules, attribution guard, specification, design, first decision records
- [ ] Owner installs the hooks (`make setup`) before the first commit
- [x] Licence: MIT, chosen by the owner

## M1: Explain

- [x] Storefront fixture: three xUnit projects and one standalone integration executable
- [x] `plan` with evidence paths, changed inputs, order, unknown inputs
- [x] `why` with the shortest path and tie-break
- [x] Full-plan fallback for shared settings, lockfiles, conditional references, failed evaluation
- [x] Golden tests for plain and JSON output
- [x] Target contents and git state proven unchanged
- [ ] Same checks pass on Windows

## M2: Measure without skipping

- [x] `run` forwards the solution-level command and its exit status
- [x] Parity with plain `dotnet test`: discovered IDs, outcomes, exit status
- [x] Offline comparison of four schedules with equal worker budgets
- [x] Raw results, manifest and analysis under `experiments/`, `results/` and `analysis/`; `make bench`
- [ ] Same checks pass on Windows
- [ ] Owner reviews ADR-0003 and the `run` contract

## M3: Whodunit

- [x] Checkout fixture with six edits and the $5 regression
- [x] Bounded exhaustive search with the verdicts of ADR-0001 (adds `src/Cutline.Trials`)
- [x] Flaky case, unrelated failure, broken subset, cancellation and cleanup
- [x] The bundled exercise solved three times, raw reports and manifest under `results/`; `make bench-whodunit`
- [ ] Same checks pass on Windows
- [ ] Owner reviews ADR-0004 and the `whodunit` contract

## 1.0

- [ ] Packaged artifact smoke-tested, dependency and licence audit, demo, recovery drill, benchmark report

## Later

General patch decomposition, delta debugging, mutation generation, learned ranking, remote CI.
