using Xunit.Sdk;
using Xunit.v3;

// Each test starts processes that evaluate a solution; two at a time keeps the suite inside a small envelope.
[assembly: Parallelization(Mode = ParallelMode.Collections, MaxThreads = 2)]
