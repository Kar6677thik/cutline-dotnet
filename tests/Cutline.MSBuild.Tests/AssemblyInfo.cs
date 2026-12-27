using Xunit.Sdk;
using Xunit.v3;

// MSBuild registration is process-wide, so only one class may evaluate solutions. Classes may overlap; tests in one may not.
[assembly: Parallelization(Mode = ParallelMode.Collections, MaxThreads = 2)]
