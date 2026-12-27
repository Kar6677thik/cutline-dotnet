# Cutline

Ask why a test project is in the plan, before you run it.

After a change, a .NET developer usually has two options: run everything, or guess. Tools that skip "unaffected" suites guess for you, and a static graph cannot prove that a suite is unaffected ([ADR-0002](docs/adr/0002-conservative-planning-evidence.md)). Cutline takes the middle road. It lists **every** test project, puts the ones with evidence first, shows that evidence, and says plainly what it does not know.

Status: early development. `plan`, `why`, `run` and `whodunit` work; packaging is open, see the [roadmap](docs/roadmap.md).

> Cutline evaluates your solution with MSBuild and, with `run` and `whodunit`, builds it and executes its tests. All of that runs code. Use it on solutions you trust.

## Example

In the bundled storefront fixture, after an edit to the catalog:

```text
$ cutline plan --solution Storefront.slnx --base HEAD
solution: Storefront.slnx
base: <base>
changed inputs: 1
mode: evidence

Proposed order: 3 declared test project(s), none skipped, no tests were run
  1. tests/Catalog.Tests/Catalog.Tests.csproj [direct]
    path: Catalog.Tests -> Catalog
    changed: src/Catalog/PriceList.cs (modified)
  2. tests/Api.Tests/Api.Tests.csproj [transitive]
    path: Api.Tests -> Api -> Catalog
    changed: src/Catalog/PriceList.cs (modified)
  3. tests/Identity.Tests/Identity.Tests.csproj [no-known-path]
    no reference path to a changed input; this does not prove the project is unaffected
```

`--json` gives the same facts to scripts. `cutline why Api.Tests --solution … --base …` explains one entry and how ties were broken.

`cutline run --solution Storefront.slnx` runs the whole solution with `dotnet test` and says what the results prove. Here a price edit breaks two tests and another project does not compile, which plain `dotnet test` reports with one exit status:

```text
exit status: 1, forwarded unchanged
outcome: test-failure-and-runner-error
tests: 0 passed, 2 failed, 0 skipped
declared test projects: 2 of 3 reported, completeness incomplete
...
Issues: what weakens this evidence
  - missing-results: tests/Identity.Tests/Identity.Tests.csproj: no test result; it may not have built, its test host may have stopped, or it holds no test
```

`run` never skips, filters or reorders a test. The output of `dotnet test` goes to stderr, the report to stdout, and result files to a per-user cache outside the target. Options, outcomes and exit codes are in [docs/design.md](docs/design.md#the-command).

### Which edits broke it together?

`cutline whodunit` solves a small, closed mystery. The bundled exercise has six edits to a checkout. A $100 cart with a $10 coupon used to ship free; with all six edits it pays $5. No single edit does that.

```sh
cutline whodunit --fixture fixtures/checkout --guess free-shipping-threshold --json
```

It builds and tests all 64 combinations on temporary copies, runs the deciding ones twice more, and then answers. This is part of the report of a recorded run, in which the guess was wrong on purpose:

```json
"conclusion": "global-minimum",
"guess": { "groups": ["free-shipping-threshold"], "correct": false },
"minimalSets": [
  {
    "groups": ["eligibility-basis", "free-shipping-threshold"],
    "confirmed": true,
    "unresolvedNeighbours": []
  }
],
"combinations": { "possible": 64, "evaluated": 64, "pass": 48, "sameFailure": 16, "unresolved": 0 },
"trials": 71,
"originalUnchanged": true
```

A build error, a timeout or a different failure of the target test is `unresolved` and never blamed on an edit. An unresolved smaller combination blocks the claim `global-minimum`. Without `--guess`, a terminal user is asked for one before the search starts. The answer covers these edits, this test and this SDK. It proves no cause outside the exercise. Verdicts, conclusions and the exercise format are in [docs/design.md](docs/design.md#m3-whodunit).

## How it works

```mermaid
flowchart LR
  A[base commit] --> G[git diff on a private index copy]
  S[solution] --> M[MSBuild evaluation, no build]
  G --> C[map files to projects]
  M --> C
  C --> P[shortest reference paths]
  P --> O[full plan with evidence]
```

`plan` and `why` run no tests, restore nothing and write nothing to the target. When a shared build setting, lockfile, conditional reference or broken project makes the graph unreliable, the plan says so and claims no ranking.

## Quick start

Needs git and the .NET SDK named in `global.json`.

```sh
make setup    # install the git hooks
make up       # build and show help
make check    # everything CI checks
```

Without `make`, use the native commands in [docs/design.md](docs/design.md#commands).

## Results

Would another project order give an earlier signal than plain `dotnet test`? On the storefront fixture the answer is no reliable gain. Each number is a median [minimum, maximum] over 3 repetitions of 4 edits, in seconds; nothing was run in another order, only replayed from measured durations.

| Workers | Overhead of `cutline run` against plain `dotnet test` (12 pairs) | Shortest first, change in time to first failure (9 runs) | Reference distance first (9 runs) |
|---:|---:|---:|---:|
| 1 | 0.94 [-31.53, 37.43] | -0.87 [-12.45, 12.47] | -1.83 [-12.45, 4.67] |
| 2 | -1.44 [-20.07, 21.96] | 0.00 [-1.88, 0.00] | 0.00 [-3.04, 0.00] |
| 3 | 0.28 [-14.11, 20.31] | 0.00 [0.00, 0.00] | 0.00 [0.00, 0.00] |

- With a worker per project, which is the default for this fixture on three or more cores, order cannot matter.
- With one worker, shortest first was faster in 5 runs and slower in 4. It passes the rule of the report as a "possible gain", but the spread is far larger than the median.
- Reference distance was faster in 5 of 9 runs with one worker, but `cutline plan` cost more (median 4.98) than the median gain.
- Recent failure first never helped and was slower in 3 runs.
- The machine was shared and busy, so the overhead is not resolved by this data. Cutline's own share, measured inside the process, was about 0.5.
- Exit status matched plain `dotnet test` in all 36 pairs.

Full tables: [report](results/m2-storefront-20261226/report.md), [conditions](results/m2-storefront-20261226/manifest.json), [raw events](results/m2-storefront-20261226/events.jsonl). To repeat it, see [experiments](experiments/README.md).

How long does `whodunit` take, and is its answer stable? On the checkout exercise three searches gave the same answer: the free-shipping threshold and its eligibility basis, together. Each search ran 71 trials for 64 combinations, and none was unresolved.

| Measure | Median [minimum, maximum], seconds |
|---|---:|
| One search (3 repetitions) | 766.7 [731.7, 1331.7] |
| One trial, build and test (213 trials) | 11.3 [4.7, 51.1] |

The machine was shared, and the third search took almost twice as long as the first. The two interacting edits were written for this exercise, so this shows that the search works, not how often such pairs occur. Data: [conditions](results/m3-checkout-20261227/manifest.json), [raw reports](results/m3-checkout-20261227/searches.jsonl).

## Design decisions

- [ADR-0001](docs/adr/0001-failure-identity.md): a failure is identified by test and assertion, not by exit status
- [ADR-0002](docs/adr/0002-conservative-planning-evidence.md): the plan orders and explains; it never excludes
- [ADR-0003](docs/adr/0003-run-evidence.md): a run is judged from result files, and doubt stays visible
- [ADR-0004](docs/adr/0004-exhaustive-search-claims.md): whodunit tries every combination and grades its claim

## Limitations

- Only the default evaluation is read. Conditional project references always cause a fallback.
- Reflection, files opened by path at run time and external services are invisible to a project graph.
- Files that git is told to ignore, or marks `assume-unchanged` or `skip-worktree`, are not seen as changes.
- In a solution that is not restored, a project that gets `IsTestProject` only from a package other than `Microsoft.NET.Test.Sdk` is reported as unknown.
- `run` needs the classic `dotnet test` with TRX. Microsoft.Testing.Platform runners are reported as runner errors.
- In `run`, a project with several target frameworks counts as reported when one of them reports.
- The benchmark fixture has three projects and four tests. Its numbers do not carry over to larger solutions.
- `whodunit` solves exercises in the format of the bundled one, with at most six edits. It does not read edits from git, and it says nothing about causes outside the exercise.
- `whodunit` compares only scalar `Assert.Equal` failures of xUnit v3. Every other failure is unresolved.
- Combinations away from the answer run once, so a flaky pass there can go unnoticed.
- Ctrl+C in `whodunit` is tested on Linux only.
- `whodunit` deletes its trial copies, but the .NET tools it starts leave small empty folders in the temp folder: about 140 per search of the bundled exercise on Linux.

## Licence

[MIT](LICENSE).

## Background

- [MSBuild static graph](https://github.com/dotnet/msbuild/blob/main/documentation/specs/static-graph.md)
- [dotnet-affected](https://github.com/leonardochaia/dotnet-affected), and its [issue 202](https://github.com/leonardochaia/dotnet-affected/issues/202)
- [Delta debugging](https://www.st.cs.uni-saarland.de/dd/)
