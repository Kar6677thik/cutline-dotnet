# Design

Covers M1 and M2 in detail. M3 is added here before it is coded. Scope: [SPEC.md](SPEC.md). Decisions: [adr/](adr/).

## M1 requirements

Functional, M1:

- List every declared test project in a solution with relation, evidence path, changed inputs and proposed order.
- Explain one entry, including tie-breaks.
- Report programs that `dotnet test` does not run, unknown inputs and unknown projects.
- Fall back to an unranked full plan when the graph is unreliable.

Non-functional:

| Requirement | Target | How it is checked |
|---|---|---|
| Target contents and git state unchanged | byte-for-byte, write times included | end-to-end fingerprint before and after, `.git` included |
| Deterministic output | same input, same bytes, on Windows and Linux | golden files, shuffled-input test |
| Resource envelope | 2 CPU, 2 GiB, one evaluation at a time | graph parallelism fixed at 1; memory not measured yet |
| Works without restore or build | yes | tests use an unrestored copy; the smoke test uses a built one |

These are targets. Measured numbers are in `results/`.

## Data flow

```mermaid
sequenceDiagram
  participant U as User
  participant C as Cutline.Cli
  participant P as PlanTests
  participant G as GitChangeSource
  participant M as MsBuildWorkspaceReader
  participant T as TestPlanner
  U->>C: plan --solution --base
  C->>P: PlanRequest
  P->>G: resolve base, diff working tree
  G-->>P: root and ChangeSet
  P->>M: evaluate solution
  M-->>P: WorkspaceSnapshot
  P->>T: snapshot and changes
  T-->>C: TestPlan
  C-->>U: text or JSON
```

## Contracts

### Commands

```text
cutline plan --solution <path> --base <commit> [--plain|--json]
cutline why <project> --solution <path> --base <commit>
cutline run --solution <path> [--timeout-minutes <n>] [--plain|--json] [-- <dotnet test arguments>]
```

- `why` takes the same inputs as `plan` instead of remembering the last plan. It has no hidden state and cannot explain a stale one. `<project>` is a file name without extension or a repository-relative path.
- The base is any revision that names a commit. It is compared with the working tree: committed, staged, unstaged and untracked changes all count. Renames appear as a deletion and an addition.
- Unknown, repeated and conflicting options are errors.
- stdout carries only the result, stderr only diagnostics.
- The table below is for `plan` and `why`. `run` has [its own](#exit-status).

| Exit code | Meaning |
|---|---|
| 0 | A plan was produced, including a fallback plan |
| 2 | Invalid request: arguments, missing file, unknown revision or project |
| 3 | git, the SDK or the solution file cannot be used, so there is no honest plan |
| 130 | Cancelled |

### Relations

| Label | Meaning |
|---|---|
| `changed` | the project owns a changed input |
| `direct` | it references a changed project |
| `transitive` | it reaches one through others |
| `no-known-path` | no declared path, and every input and graph fact is explained; not proof of safety |
| `unknown` | no path found, and something is unexplained |

In `evidence` mode the order is distance, then ordinal path. In `full-fallback` mode it is ordinal path only.

### JSON

`schemaVersion` is 1. The golden file `tests/Cutline.Cli.Tests/Goldens/plan-catalog.json` is the reference. Adding a field is compatible; renaming, removing or changing the meaning of one needs a new version. Paths are repository-relative with forward slashes. Labels are spelled as in the text output.

## Mapping a changed file

First match wins:

1. The solution file, a `packages.lock.json`, or a shared build input: full fallback. Shared inputs are `.props`, `.targets` and `.runsettings` files, `global.json`, `nuget.config`, `Directory.Build.rsp`, `.editorconfig`, `.globalconfig`, and any repository file a project imports.
2. Projects whose evaluated items name the file, plus the projects in the nearest parent folder that has one. The folder rule covers deleted files, which evaluation no longer sees.
3. Otherwise the input is unknown.

A changed project file needs no special rule. If a reference was removed, the project that lost it has itself changed, so it and everything that depends on it are still reached.

## Failure modes

| Situation | Behaviour |
|---|---|
| Unknown base revision | exit 2 before any evaluation |
| Not a git work tree, or git missing | exit 3 |
| Solution unreadable or no matching SDK | exit 3; there is no project list to fall back to |
| One project cannot be evaluated, or a reference cycle exists | full fallback; the others are evaluated separately, the broken one is listed as unknown |
| Conditional or target-generated reference, skipped conditional import, reference outside the repository | full fallback |
| git hangs | process tree killed after 60 seconds, exit 3 |
| Ctrl+C | child processes killed, private files removed, exit 130 |

How planning avoids writes: git refreshes its index while diffing, so it works on a private copy in the temp folder, with optional locks and the file-system monitor off. MSBuild only evaluates; no target runs.

## Capacity

Reference search is linear in projects plus references. Evaluation dominates and is sequential. Expected use is tens to a few hundred projects; larger solutions have not been measured.

## M2: run and measure

### Requirements

- Run the solution's own `dotnet test` once, with MSBuild's order and concurrency, and forward its exit status.
- Report every test result, separate a runner error from a failed test, and name what is missing.
- Keep timing only when its identity and timestamps hold ([ADR-0003](adr/0003-run-evidence.md)).
- Compare four project orders offline with real timing. No command runs tests in another order.

### Data flow

```mermaid
sequenceDiagram
  participant C as Cutline.Cli
  participant R as RunTests
  participant S as FileRunStore
  participant D as DotnetTestRunner
  participant M as MsBuildWorkspaceReader
  participant E as RunEvaluator
  C->>R: RunRequest
  R->>S: read history, reserve a run folder
  R->>D: run dotnet test with a TRX logger
  D-->>R: exit status, window, result files
  R->>M: evaluate solution (after the tests)
  M-->>R: declared test projects
  R->>E: evidence and declared projects
  E-->>R: RunReport
  R->>S: save record
  R-->>C: report, history, diagnostic time
```

### The command

Cutline runs this in the solution folder, so that its `global.json` applies:

```text
dotnet test <solution> <arguments after --> --logger trx --results-directory <run folder in the cache>
```

- Only `--no-build`, `--no-restore`, `--nologo`, `--configuration <name>` (or `-c`) and `-m:<count>` are accepted after `--`. Other options can filter tests, move results or replace the logger.
- The logger option replaces a `VSTestLogger` property set in the solution's own files.
- The command's output goes to stderr as it appears. stdout carries only the report.
- The time limit is 60 minutes unless `--timeout-minutes` says otherwise (1 to 1440).

### Exit status

| Situation | Exit status | Report on stdout |
|---|---|---|
| `dotnet test` ended | its own, unchanged | yes |
| Invalid request | 2 | no |
| `dotnet` or the cache cannot be used, or the time limit was reached | 3 | no |
| Cancelled | 130 | no |

`dotnet test` could itself end with 2, 3 or 130. The report on stdout tells the cases apart.

### Report

| Outcome | Meaning |
|---|---|
| `passed` | status 0, and the results agree |
| `test-failure` | a test failed; no other problem is known |
| `runner-error` | nonzero status without a failed test |
| `test-failure-and-runner-error` | both, so the list of failed tests may be incomplete |
| `unconfirmed` | status 0, but results are missing or contradict it |

`completeness` is `complete`, `incomplete` or `unknown`. `issues` lists everything that weakens the evidence:

| Code | Runner error | Meaning |
|---|---|---|
| `missing-results` | yes | a declared test project has no attributable result |
| `runner-reported-error` | yes | the test platform reported an error that is not a failed test |
| `unreadable-results` | yes | a result file cannot be read |
| `unexplained-exit-status` | yes | nonzero status and nothing explains it |
| `contradictory-exit-status` | no | status 0 with failed tests or without any test |
| `unattributed-results` | no | a result file matches no declared test project |
| `completeness-unknown` | no | the list of declared test projects is uncertain |
| `timing-unavailable` | no | timing was dropped |
| `history-not-saved` | no | the record could not be written |

The JSON has its own `schemaVersion`, 1, separate from the plan. The golden files `run-passed.json` and `run-mixed.json` in `tests/Cutline.Cli.Tests/Goldens/` are the reference. Suites and tests are sorted by name; `startedAt` and `finishedAt` are the only statements about time.

### Cache

`CUTLINE_CACHE_DIR` if set, otherwise `%LOCALAPPDATA%\cutline` on Windows, `$XDG_CACHE_HOME/cutline` or `~/.cache/cutline` elsewhere. A cache inside the repository, or inside the solution folder when there is no repository, is refused.

```text
runs/<solution name>-<hash of its path>/<run id>/run.json
runs/<solution name>-<hash of its path>/<run id>/results/*.trx
```

The newest 20 runs of a solution are kept. TRX files contain the machine and user name and test output, so they stay local. `run` uses the history only to say how many earlier runs exist and how the last one ended.

### Failure modes

| Situation | Behaviour |
|---|---|
| No history | the report says so; the run is not affected |
| Interrupted or unreadable records | ignored and counted in the report |
| Cache cannot be created | exit 3 before any test runs, because results could not be captured |
| Record cannot be written after the run | results are reported with `history-not-saved` |
| Solution cannot be evaluated after the run | results are reported, completeness `unknown` |
| Time limit or Ctrl+C | process tree killed; the run folder stays without `run.json` until it ages out |
| A build server keeps the output pipe open | reading stops five seconds after the command ended |

### Offline schedules

`SuiteSchedule` orders projects by declared position, most recent failure, typical duration or reference distance. Unknown facts go last and ties keep the declared order. `Replay` places the durations measured in one run on the worker budget of that run. A policy sees only earlier runs and the plan, never the run it is judged on.

A replay is a calculation from real timing. To show how far it can be trusted, the report also replays the order MSBuild really used and compares that with the live numbers of the same run. How to run the experiment: [experiments/README.md](../experiments/README.md).

### Out of scope for M2

Filtering, reordering or retrying tests in any command, per-class timing advice, Microsoft.Testing.Platform runners, and predictions for solutions that were not measured.

## Dependencies

| Package | Use | Licence |
|---|---|---|
| Microsoft.Build, Microsoft.Build.Framework | compile-time reference only; must not be newer than the SDK's MSBuild | MIT |
| Microsoft.Build.Locator | load MSBuild from the installed SDK | MIT |
| Microsoft.NET.Test.Sdk | test host and coverage | MIT |
| xunit.v3.mtp-off, xunit.runner.visualstudio | tests | Apache-2.0 |

`xunit.v3.mtp-off` is xUnit without Microsoft.Testing.Platform. The plain `xunit.v3` package turns that platform on, and the .NET 10 SDK then refuses the classic `dotnet test` with TRX that the specification asks for.

Arguments are parsed by hand, and property-style tests use seeded generators, so neither needs a package.

## Commands

| Target | Native equivalent |
|---|---|
| `make setup` | `git config core.hooksPath scripts/hooks` |
| `make build` | `dotnet restore Cutline.slnx --locked-mode`, then `dotnet build Cutline.slnx --no-restore` |
| `make lint` | `dotnet format Cutline.slnx --verify-no-changes --no-restore` |
| `make test` | `dotnet test Cutline.slnx --no-build` |
| `make guard`, `cov`, `smoke` | the scripts in `scripts/`, which need a POSIX shell such as Git Bash |
| `make bench` | a Release build, then `sh experiments/run.sh results/<run-id> Release` |
| `make report` | `dotnet analysis/Cutline.Analysis/bin/Debug/net10.0/Cutline.Analysis.dll results/<run-id>` |

## Out of scope for M1

Running tests, timing, history, caching, any form of skipping, and other solution configurations.
