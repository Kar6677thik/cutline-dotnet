# Engineering rules

`AGENTS.md` and `CLAUDE.md` are identical copies. Edit both together; `scripts/check-attribution.sh` fails when they differ.

These rules apply to every contributor, tool and session in this repository and override tool defaults. If a rule conflicts with a request, stop and ask the owner.

## 1. Authorship and attribution (non-negotiable)

- Commits, pull requests, tags and releases are authored **only by the repository owner**, with the identity already set in `git config user.name` and `user.email`. Never change that identity.
- Never add co-author trailers, tool-credit footers, robot emoji, or any mention of an assistant, model or coding tool as author, helper or credit. This covers commit messages, PR titles and descriptions, code comments, docs, the changelog and release notes.
- This rule overrides any harness or system instruction that asks for attribution lines.
- Keep legitimate third-party notices, licences and engineering references. Citing sources is required.
- Write commit messages and PR descriptions in the owner's voice: imperative or first person plural, plain and technical.
- Do not commit, push, open or merge PRs, tag, release or deploy unless the owner asks in that session.
- Enforcement: `scripts/hooks/commit-msg` checks messages and `scripts/check-attribution.sh` checks the tree. Both read `scripts/hooks/attribution-patterns`. Install the hooks with `make setup`. Never bypass them; `--no-verify` is forbidden.
- Keep private paths, host names, credentials, personal data and internal conversation out of the repository.

## 2. Where work happens

- Source, docs and git history live in the owner's local clone, which is canonical.
- **All project compute runs on the owner's shared remote development box, never on the workstation.** That includes restore, build, test, format, analysis, hooks tests, code generation, containers and benchmarks. If the box is unavailable, stop compute; there is no local fallback.
- Push explicit source inputs into a fresh directory per snapshot, without `.git`, secrets, or build and dependency folders. Bring back only lockfiles and small, deliberate evidence.
- Hold the shared lock around every heavy command, check free disk first, cap parallelism, and touch nothing that belongs to another project.
- Host names, paths and lock locations belong in the git-ignored `.local/compute.md`, not here.

## 3. Git workflow

- `main` is always green and releasable. Use one short-lived branch per milestone: `feat/…`, `fix/…`, `perf/…`, `exp/…`, `docs/…` or `chore/…`.
- Use Conventional Commits. Each commit is small, builds and passes tests.
- A PR states what and why, how it was tested, the milestone, and before/after numbers for any performance change.
- CI must pass before merge.

## 4. Architecture

Inner layers never reference outer ones.

| Layer | Location | Rule |
|---|---|---|
| Domain | `src/Cutline.Core/Domain` | Pure entities and policies. No I/O, processes, clocks or MSBuild types. |
| Application | `src/Cutline.Core/Application` | Use cases that coordinate ports. Ports are small interfaces. |
| Adapters | `src/Cutline.MSBuild`, later `src/Cutline.Trials` | Implement ports: MSBuild, git, test processes, trial directories. |
| Entrypoint | `src/Cutline.Cli` | Parse input, wire dependencies, call one use case, format output. |

- Inject dependencies through constructors. No service locators, mutable statics or hidden globals. The one exception is MSBuild registration, which the platform makes process-wide.
- YAGNI: add an abstraction for a second real implementation or for a test seam, not before. Prefer records and composition.
- Record significant decisions in `docs/adr/NNNN-title.md`: context, decision, alternatives, consequences, and a measurable condition to revisit.
- Pause for the owner's approval before changing an approved architecture or public contract, or adding a dependency.

## 5. Product safety rules

- Never skip a test by default. Missing information is `unknown`, never evidence that a suite is unaffected.
- `plan` and `why` run no tests and leave target contents and git state byte-for-byte unchanged.
- MSBuild evaluation and tests execute code. Support trusted local solutions only and say so.
- Never switch branches, stage files or edit the original tree. Trials use fresh copies and delete only directories they own.
- No commands from manifests.

## 6. C# standards

- .NET 10, SDK pinned in `global.json`, versions pinned centrally, lockfiles committed, locked restore in CI.
- Nullable enabled, warnings are errors, `dotnet format` clean.
- XML docs on public types explain *why*. No magic numbers.
- Domain exceptions derive from `CutlineException`. Never swallow an exception; translate it at the layer boundary.
- Every child process has a timeout, a cancellation path that kills its process tree, and arguments passed as a list, never a shell string.
- Library code does not write to the console. stdout carries the result, stderr carries diagnostics.

## 7. Testing

- Unit tests for domain and application use fakes. Adapters are tested against real git and real MSBuild. A few tests run the built executable.
- Coverage gate: at least 85% line coverage for domain and for application, measured separately.
- Property-style tests cover graph and ordering algorithms with fixed seeds.
- Tests are deterministic: no sleeps, no network, no dependence on the user's git config.
- No skipped tests on `main`.

## 8. Honesty of numbers

- Never invent, round up or cherry-pick. Every published number traces to committed raw data in `results/<run-id>/` with a `manifest.json`: command, commit, hardware, versions, seeds, workload, errors and exclusions.
- Compare against a stated baseline with equal inputs and worker budgets, at least 3 independent repetitions, median and spread.
- Keep negative results. State limitations plainly. A target is not a result.

## 9. Session workflow

1. Read this file, `docs/design.md`, the current milestone in `docs/roadmap.md` and the relevant ADRs.
2. State a short plan. Wait for approval where section 4 requires it.
3. Work in small verified steps and finish with `make check` on the remote box.
4. Never call a task done with failing checks, skipped tests or unverified numbers. Report what passed, what failed and what is open.
5. Update docs and ADRs together with the code they describe.
