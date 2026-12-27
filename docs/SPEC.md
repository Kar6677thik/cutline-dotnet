# Cutline 1.0 specification

Explain a test plan, and solve a small regression mystery.

This is a proposed build, not a set of measured results. It is the source of scope; `docs/design.md` records how we meet it and `docs/roadmap.md` tracks progress.

A local developer can ask why a project appears in the test plan. A separate, bounded experiment identifies failure-inducing edits in a trusted, reproducible exercise. No default test skipping, no history rewriting, no automatic execution of downloaded projects.

## Architecture and contracts

- C# / .NET 10 console tool on Windows and Linux. Layout: `src/{Cutline.Cli,Cutline.Core,Cutline.MSBuild,Cutline.Trials}`, `tests/`, `fixtures/checkout/`, `experiments/`.
- Uses Microsoft.Build.Locator, MSBuild `ProjectGraph`, local `git diff`, standard `dotnet test` and TRX. SDK and dependencies are pinned. Data stays in a per-user cache outside the target.
- Starts with one build process at a time, a planning envelope of 2 CPU / 2 GiB, and at most 64 distinct change combinations. No service.
- MSBuild evaluation and test execution run code: trusted local solutions only.

### `cutline plan --solution <path> --base <sha> [--plain|--json]`

- Lists every discovered test project, evidence path, changed inputs, proposed order and unknown inputs. Runs no tests.
- `cutline why <project>` explains the shortest project-reference path and tie-breaks.
- Distinguishes declared test projects from arbitrary programs under `tests/`.
- Missing graph information is unknown, never evidence that a suite can be skipped.

### `cutline run`

- Invokes the original solution-level command with its existing concurrency and forwards the exit status.
- Separates a runner error from a test failure.
- Does not infer chronology from a merged TRX ordering. Keeps timing evidence only when timestamps and run identity are available.
- Missing history gives a visible fallback, not a blocking error.
- Stable plain non-TTY output, `NO_COLOR` and machine-readable JSON. No animated CI output.

### `cutline whodunit --fixture <local-directory>`

- Uses an explicit allowlisted exercise manifest: a baseline, 1–6 independent edit groups, one fully qualified test ID, a normalized assertion signature, a fixed SDK and a seed.
- Each edit is a named deterministic transformation of a known fixture span. Overlaps, paths outside the fixture, mismatched baselines and unsupported inputs are rejected. No arbitrary commands from manifests.
- Materializes each combination in a fresh temporary copy. Never switches branches, stages files or edits the original.
- No production credentials or external services. The v1 runner is restricted to the bundled trusted fixture format.

## Milestones and acceptance

Milestones are cumulative.

1. **M1, Explain.** A synthetic storefront solution with three xUnit projects and one standalone integration executable. A catalog change leads to `Catalog.Tests` directly and `Api.Tests` transitively; `Identity.Tests` stays included. The integration command is reported as outside xUnit scope. Shared build settings, lockfile changes, conditional references or failed graph evaluation cause a conservative full-plan fallback. Plain and JSON output are golden-tested. Planning leaves target contents and git state unchanged.
2. **M2, Measure without skipping.** Capture complete results on the fixture. Check against plain `dotnet test` for discovered IDs, outcomes and exit status. Evaluate declared, recent-failure-first, shortest-first and reference-distance-first schedules offline with equal worker budgets. Compare with existing parallel execution. Do not substitute synthetic predictions for live timing. No per-class filtering or production reordering in 1.0.
3. **M3, Whodunit.** Six checkout edits: tax, eligibility basis, express fee, coupon cap, free-shipping threshold and currency label. A $100 cart minus a $10 discount ships free under gross ≥ $85. Changing the basis to net, or the threshold to $95, alone still passes; together they reproduce the $5 regression.
   - Allow a guess before the reveal.
   - Require a passing empty set, and the full set reproducing the target failure twice.
   - Evaluate all subsets by increasing size. Classify each as PASS, SAME_FAILURE or UNRESOLVED (restore or build error, timeout, missing test, different failure, conflicting results).
   - Compare test ID and normalized assertion identity, not just a nonzero exit.
   - Recheck every reported minimal set and each direct subset twice. Unresolved smaller candidates block a global minimum claim; unresolved deciding neighbours give INCONCLUSIVE. Report ties and unresolved alternatives.
   - Ctrl+C cancels children, records partial results and cleans only owned trial directories.
   - Test a flaky case, an unrelated failure and a broken subset.

## Experiment and boundaries

- Report time to first actionable failure on failing runs, time to first failure or all-clear on all runs, full makespan, diagnostic overhead and failure count separately.
- Require real repeated evidence before any runner optimization.
- For `whodunit` record subset verdicts, reruns, wall time and original-tree integrity. Never infer causality beyond the exercise.
- General patch decomposition, delta debugging, mutation generation, learned ranking and remote CI are later work.

## Delivery

- Each milestone is one short-lived branch and one review. Domain logic is pure, application code coordinates ports, adapters perform I/O, the entrypoint wires dependencies.
- The repository carries `README.md`, `docs/`, `tests/`, `experiments/`, `results/`, `analysis/` and a CI workflow, with `make help`, `up`, `check` and `bench` and documented native equivalents.
- Checks: formatting, analyzers, unit and property tests, adapter contracts, real dependency integration, a smoke journey, and at least 85% line coverage separately for domain and application. Package and smoke-test the actual artifact. Audit dependencies and licences.
- Results go to `results/<run-id>/manifest.json` and adjacent machine-readable data: command, commit, hardware, versions, seeds, workload, raw events, errors and exclusions. At least 3 independent repetitions; report median, spread and negative results. Figures come from raw data.
- 1.0 ships only after a clean setup, a documented demo, a recovery drill, a reproducible benchmark report and acceptance evidence. No release with failed gates or silently skipped cases.

## References

- [MSBuild static graph](https://github.com/dotnet/msbuild/blob/main/documentation/specs/static-graph.md)
- [dotnet-affected issue 202](https://github.com/leonardochaia/dotnet-affected/issues/202)
- [Delta debugging, Saarland University](https://www.st.cs.uni-saarland.de/dd/)
