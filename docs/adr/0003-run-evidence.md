# ADR-0003: A run is judged from result files, and doubt stays visible

- Status: proposed, awaiting the owner's review
- Date: 2026-12-26

## Context

`dotnet test` ends with status 1 for a failed test, a compile error and a crashed test host alike. We observed on the storefront fixture with SDK 10.0.401:

- A project that does not compile writes no result file, while the other projects still run and pass.
- A test host that dies writes a result file without tests, without the assembly it came from, and with a run-level error.
- A failed xUnit test is also logged as a run-level error, so such an entry alone proves nothing.
- A solution run writes one TRX file per project. Files that start in the same second get a counter in their name, so names do not identify projects.

## Decision

1. The exit status is forwarded unchanged. The outcome is a separate field and never replaces it.
2. A test failure needs a failed result in a TRX file. A nonzero status without one is a runner error.
3. After the run we evaluate the solution and list declared test projects. One without an attributable result is an issue, and next to a failed test it makes the outcome `test-failure-and-runner-error`.
4. A run-level error is a runner error unless it names a failed test of the same file.
5. Status 0 with missing or contradicting results is `unconfirmed`, not `passed`.
6. If the solution cannot be evaluated, completeness is `unknown` and the results are still reported.
7. Suite timing is kept only when the TRX run identity is a GUID, unique within the run, and start and finish are present, ordered and inside the window we measured. Test times must also lie inside their suite. The tolerance is one second, because the platform stamps times with a coarser clock.
8. File order and name order are never presented as chronology.

## Alternatives

- **Parse console output.** It names compile errors directly, but it is localized, interleaved between projects and not a contract.
- **Read a binary log.** Exact, but it needs a new dependency and slows the build that we are measuring.
- **Evaluate the solution first.** Delays the tests, and packages that declare a test project may not be restored yet.
- **Trust the exit status.** Cannot separate the cases the specification asks for.

## Consequences

- One evaluation is added after each run. It is reported as diagnostic time.
- A project with several target frameworks counts as reported when one of them reports. A framework that does not build beside one that does is not noticed unless no test failed.
- A test project without tests makes a green run `unconfirmed`.
- A lost result file looks like a missing project. That is a false alarm, not a false pass.

## Revisit when

A real solution shows a wrong outcome label, or the diagnostic time exceeds 10% of the command it follows in the median of a published measurement.
