# ADR-0004: Whodunit tries every combination and grades its claim

- Status: proposed, awaiting the owner's review
- Date: 2026-12-27

## Context

The answer to "which edits together cause this failure" is easy to overstate. Delta debugging needs few runs but returns one set that is only locally minimal, and it assumes much about combinations it never tried. Builds of partial edits often fail, and tests can be flaky, so some combinations have no usable verdict.

## Decision

1. Evaluate all combinations of at most six edit groups. 64 trials are affordable, and the whole table is evidence.
2. Do not assume monotonicity: a superset of a failing set may pass.
3. A candidate is a failing set without a failing proper subset. It and its direct subsets run twice more. Repeats that disagree make a set UNRESOLVED for good; there is no majority vote.
4. The claim depends on what is unresolved. A smaller combination that did not pass reduces `global-minimum` to `local-minimum`. An unresolved direct subset makes a candidate inconclusive.
5. Exit status 0 is reserved for `global-minimum`.
6. An exercise is data: hashed baseline files and text replacements. It cannot name a command.

## Alternatives

- **Delta debugging.** Scales to many edits. Later work, and not needed for six.
- **Stop at the first minimal set.** Saves most trials here, but hides ties and alternatives.
- **Majority vote on flaky sets.** Gives an answer more often, and sometimes a wrong one.
- **Read edits from git commits.** More realistic, but needs patch decomposition and runs arbitrary history.

## Consequences

- The search costs the same whether the answer is small or large.
- Combinations outside the neighbourhood of an answer run once. A flaky pass there would go unnoticed.
- One broken or flaky small combination is enough to lose the strongest claim.

## Revisit when

An exercise needs more than six groups, or a complete search of the bundled exercise takes more than 30 minutes in the median of a published measurement.
