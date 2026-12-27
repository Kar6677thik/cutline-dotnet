# Design

Covers M1, M2 and M3. Scope: [SPEC.md](SPEC.md). Decisions: [adr/](adr/).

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
- The table below is for `plan` and `why`. [`run`](#exit-status) and [`whodunit`](#the-command-1) have their own.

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

## M3: whodunit

### Requirements

- Find the smallest set of edits that reproduces one known test failure, by trying every combination. No heuristics, so no combination is assumed to pass or fail.
- Never count a build error, a timeout or another failure as the target failure ([ADR-0001](adr/0001-failure-identity.md)).
- Claim no more than the verdicts support ([ADR-0004](adr/0004-exhaustive-search-claims.md)).

| Requirement | Target | How it is checked |
|---|---|---|
| Distinct combinations | at most 64 (1 to 6 edit groups) | manifest validation |
| Runs per combination | 1, plus 1 more for the full set, plus 2 for every rechecked set | unit tests |
| Concurrency | one `dotnet` command at a time with `-m:1`, build servers off | by construction |
| Memory envelope | 2 CPU, 2 GiB | not measured |
| Disk | one trial copy at a time, deleted after its trial | adapter tests |
| Original fixture unchanged | byte-for-byte, write times included, `.git` in it included | fingerprint before and after every run, independent fingerprint in tests |
| Time limit | 5 minutes per trial unless told otherwise | adapter test |

### The command

```text
cutline whodunit --fixture <directory> [--guess <group>[,<group>...]] [--timeout-minutes <n>] [--plain|--json]
```

- `--timeout-minutes` limits each trial, not the search (1 to 60, default 5).
- `--guess` names edit groups. Without it, a guess is asked for on stderr before the first trial, but only when stdin and stderr are terminals and `--json` is absent. An empty line skips it. An unknown group on the command line is an invalid request.
- Progress goes to stderr, one line per trial. stdout carries only the report.

| Exit code | Meaning | Report on stdout |
|---|---|---|
| 0 | `global-minimum`, and the original fixture is unchanged | yes |
| 1 | any other conclusion, or the original fixture changed during the search | yes |
| 2 | invalid request, or the exercise was rejected | no |
| 3 | `dotnet`, the named SDK or the temp folder cannot be used | no |
| 130 | cancelled | partial, once the first trial has started |

### Exercise format

`whodunit.json` in the fixture folder. `fixtures/checkout` is the only bundled exercise, and its format is the only one accepted.

| Field | Rule |
|---|---|
| `schemaVersion` | 1 |
| `exercise` | short lower-case name |
| `solution` | the `.slnx` file, listed in `baseline` |
| `sdk` | exact version; `global.json` must name it with `rollForward` `disable`, and `dotnet --version` must agree |
| `seed` | orders equally large combinations, so that repeats run in the same order |
| `baseline` | path and SHA-256 of every file in the fixture except `whodunit.json` |
| `target.test` | fully qualified name: namespace, class and method |
| `target.signature` | `assertion`, `expected`, `actual` as defined in ADR-0001 |
| `groups` | 1 to 6; each has `id`, `title` and at least one entry in `edits` |
| `edits` | `name`, `file` (a `.cs` file in `baseline`), `oldText`, `newText` |

- A span is the only place in the baseline file where `oldText` occurs. No two spans of an exercise may overlap, so edits can be applied in any order with the same result.
- Unknown, missing and repeated fields are errors. There is no field for a command, an argument or an environment variable.
- `bin`, `obj` and a top-level `.git` are ignored and never copied. Any other file that is not in `baseline`, any link, any path that leaves the fixture, and any hash mismatch rejects the exercise before anything runs.
- The hashes detect accidental changes. They are not a signature: an exercise is still code, and only trusted ones may be run.

### Data flow

```mermaid
sequenceDiagram
  participant C as Cutline.Cli
  participant S as SolveExercise
  participant R as ExerciseReader
  participant D as DotnetTrialRunner
  participant J as TrialJudge
  participant V as VerdictTable
  C->>S: fixture folder, trial limit
  S->>R: validate, read baseline into memory, fingerprint
  S->>C: ask for a guess
  loop each combination, then rechecks
    S->>D: edited files
    D-->>S: exit status, result files
    S->>J: evidence and target
    J-->>V: PASS, SAME_FAILURE or UNRESOLVED
  end
  S->>V: conclude
  S->>R: fingerprint again
  S-->>C: report
```

1. The empty set must pass and the full set must show the target failure twice. Otherwise the conclusion is `not-reproduced` and the search does not start.
2. Every other combination runs once, by increasing size.
3. Every set that fails while no smaller subset of it fails is a candidate. It and each of its direct subsets run twice more. A contradiction makes a set UNRESOLVED, which can create new candidates, so this repeats until every candidate is rechecked.

A trial writes the edited baseline into a new folder and runs `dotnet test <solution> -m:1 --nologo --logger trx --results-directory <folder>` there. It uses no git. The child gets only an allowlist of environment variables, so tokens in the user's environment do not reach it. Packages come from the user's NuGet cache; one that is missing is downloaded from nuget.org.

### Verdicts

| Verdict | Condition |
|---|---|
| `pass` | the target test passed, and the exit status is 0 or explained by other failed tests |
| `same-failure` | the target test failed with the signature of the manifest, and the exit status is not 0 |
| `unresolved` | everything else, with one of the reasons below |

| Reason | Meaning |
|---|---|
| `build-error` | nonzero status and no result file: restore or build failed |
| `timeout` | the trial reached its time limit |
| `missing-test` | the target test was not reported or did not run |
| `different-failure` | the target test failed with another or an unrecognized signature |
| `runner-error` | a result file is unreadable, or the test platform reported an error that no failed test explains |
| `conflicting-results` | results contradict the exit status, the test was reported twice, or repeats disagree |

A failure of another test does not change the verdict of the target test. It is counted in `otherFailures`.

### Conclusions

| Conclusion | Meaning |
|---|---|
| `global-minimum` | a confirmed set exists and every smaller combination passed |
| `local-minimum` | a confirmed set exists, but a smaller combination has no passing verdict |
| `inconclusive` | no candidate could be confirmed |
| `not-reproduced` | the empty set did not pass, or the full set did not show the target failure twice |
| `cancelled` | partial verdicts, no claim |

A set is confirmed when it showed the target failure in every run and every direct subset passed in every run. Confirmed sets of equal size are ties and all are listed. Unresolved combinations that could still hide another minimal set are listed as unresolved alternatives.

The JSON has its own `schemaVersion`, 1. The golden files `whodunit-solved.json` and `whodunit-blocked.json` in `tests/Cutline.Cli.Tests/Goldens/` are the reference.

### Failure modes

| Situation | Behaviour |
|---|---|
| Ctrl+C | process tree killed, trial folder deleted, partial report, exit 130 |
| Trial reaches its limit | process tree killed, trial is `unresolved`, the search continues |
| Trial folder cannot be deleted | retried for a second, then named on stderr |
| The .NET tools leave their own temp files | not removed: on Linux about two empty folders per trial, with random names that cannot be told apart from those of other programs |
| Temp folder full or not writable while a copy is written | exit 3; finished verdicts are on stderr |
| Killed without a chance to clean up | child processes may finish on their own, and a `cutline-whodunit-*` folder stays in the temp folder; later runs do not touch it |
| Fixture edited during the search | trials use the copy in memory; the report says `changed`, exit 1 |

### Capacity

The bundled exercise needs 71 trials when nothing is flaky: 64 combinations, one repeat of the full set and six rechecks. The worst case is 193 (each combination rechecked twice). Trials run in sequence, so time grows with their number; measured times are in `results/`.

### Out of scope for M3

Finding edits in a git diff, delta debugging, more than six groups, parallel trials, other test frameworks and assertion formats, and exercises that are not in the bundled format. A result says which of these edits reproduce this failure in this exercise. It says nothing about causes beyond it.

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
| `make bench-whodunit` | a Release build, then `sh experiments/whodunit.sh results/<run-id> Release` |
| `make report` | `dotnet analysis/Cutline.Analysis/bin/Debug/net10.0/Cutline.Analysis.dll results/<run-id>` |

## Out of scope for M1

Running tests, timing, history, caching, any form of skipping, and other solution configurations.
