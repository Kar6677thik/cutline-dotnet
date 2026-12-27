# ADR-0001: A failure is identified by test and assertion, not by exit status

- Status: accepted; normalization rules final with M3 (2026-12-27)
- Date: 2026-12-26

## Context

`whodunit` searches combinations of edits for the smallest set that reproduces one target failure. Many combinations can fail for other reasons: an edit may not compile alone, a restore may fail, another test may break, or a run may time out. `dotnet test` exits nonzero for all of them. Treating every nonzero exit as "the bug" would name the wrong edits with confidence.

## Decision

A trial has one of three verdicts:

- **PASS**: the target test ran and passed. Another failing test does not change that; it is reported next to the verdict.
- **SAME_FAILURE**: the target test ran and failed, and both the fully qualified test ID and the normalized assertion signature match the manifest.
- **UNRESOLVED**: anything else, including restore or build errors, timeout, a missing test, a different failure and conflicting repeats.

The signature has three parts: the assertion, the expected value and the actual value. Stack traces, absolute paths, line numbers and durations are excluded because they vary between copies of the same tree.

### Normalization rules

1. The source is the failure message of the one TRX result whose name equals the target test ID.
2. Line endings become line feeds, and white space at the end of each line and of the message is removed.
3. The message must consist of exactly these three lines, as xUnit v3 writes them for scalar values: `Assert.Equal() Failure: Values differ`, `Expected: <value>`, `Actual:   <value>`.
4. The signature is `Assert.Equal` and the two values as text. Values are compared character by character: `5.0` and `5.00` differ.
5. Everything else is an unrecognized failure and UNRESOLVED: exceptions, collection and string differences, user messages, several failures in one message, and values that xUnit shortened with `···`.

xUnit does not write the exception type of its own assertions into TRX, so the assertion name takes the place of the exception type in the first version of this record. Other exceptions do start with their type, which rule 3 rejects.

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
