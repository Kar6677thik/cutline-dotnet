# ADR-0001: A failure is identified by test and assertion, not by exit status

- Status: accepted for M3; the normalization rules are finalized with that milestone
- Date: 2026-12-26

## Context

`whodunit` searches combinations of edits for the smallest set that reproduces one target failure. Many combinations can fail for other reasons: an edit may not compile alone, a restore may fail, another test may break, or a run may time out. `dotnet test` exits nonzero for all of them. Treating every nonzero exit as "the bug" would name the wrong edits with confidence.

## Decision

A trial has one of three verdicts:

- **PASS**: the target test ran and passed.
- **SAME_FAILURE**: the target test ran and failed, and both the fully qualified test ID and the normalized assertion signature match the manifest.
- **UNRESOLVED**: anything else, including restore or build errors, timeout, a missing test, a different failure and conflicting repeats.

The signature is built from the exception type and the expected and actual values. Stack traces, absolute paths, line numbers and durations are excluded because they vary between copies of the same tree.

UNRESOLVED never counts as PASS or as SAME_FAILURE. An unresolved smaller candidate blocks a global minimum claim, and an unresolved deciding neighbour makes the result INCONCLUSIVE.

## Alternatives

- **Exit status only.** Simplest, and wrong whenever a combination does not compile.
- **Test ID only.** Cannot tell a $5 shipping regression from a null reference in the same test.
- **Full message and stack trace.** Too strict: temporary paths differ between trials, so equal failures would look different.

## Consequences

- The runner must read structured TRX results, not console text.
- Some exercises end INCONCLUSIVE. We prefer that to a false answer.
- Assertion formats we do not recognize are UNRESOLVED until a rule and a test exist for them.

## Revisit when

Two runs of an unchanged fixture tree produce different signatures, or two distinct seeded defects produce the same one.
