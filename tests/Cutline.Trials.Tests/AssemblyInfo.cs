using Xunit.Sdk;
using Xunit.v3;

// Trials build real code; two at a time keeps the suite inside a small envelope.
[assembly: Parallelization(Mode = ParallelMode.Collections, MaxThreads = 2)]
