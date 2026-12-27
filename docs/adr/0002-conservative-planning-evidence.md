# ADR-0002: The plan orders and explains; it never excludes

- Status: accepted for M1
- Date: 2026-12-26

## Context

A static project graph shows that a change *can* reach a test project. It cannot show that a change *cannot*. Tests read files by path, load assemblies by reflection, start other programs and depend on build conditions that differ from the evaluated ones. Tools that skip suites on graph evidence turn those gaps into missed regressions.

## Decision

1. Every declared test project in the solution appears in every plan exactly once.
2. A project without a path is labelled `no-known-path`, or `unknown` when some input or graph fact is unexplained. It is never labelled unaffected.
3. These cause a full-plan fallback, which keeps every project and makes no ranking claim: a changed shared build setting, lockfile or solution; a conditional or target-generated project reference; a conditional import that was not taken; a reference outside the repository; a failed evaluation.
4. A test project is one that evaluates `IsTestProject=true` or references `Microsoft.NET.Test.Sdk`. The second rule covers solutions that have not been restored, because the property comes from the package. Location under `tests/` proves nothing. An unrestored project with other packages and no such signal is reported as undetermined.
5. Edges are the evaluated `ProjectReference` items, not `ProjectGraph` edges. The graph discovers nodes and validates the closure, but it may add transitive edges, which would shorten and misreport evidence paths.
6. Among equally short paths we take the ordinally smallest project path at each step and report how many paths tied.

## Alternatives

- **Skip unaffected projects.** Faster, but relies on a proof we do not have. Out of scope for 1.0.
- **Diff the evaluated graph at both commits.** Would reduce fallbacks, but needs a second checkout and evaluation. Not justified without evidence that fallbacks are common.
- **Restore before planning.** More precise classification, but it writes to the target.

## Consequences

- Solutions that use conditional references always fall back. That is noisy and safe.
- `plan` works on a fresh clone without restore or build.

## Revisit when

M2 data on a real solution shows more than half of ordinary source changes falling back, or a declared test project is found to be missing from a plan.
