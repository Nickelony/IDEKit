// The Text suite is pure library code with no window station and no whole-process test, so method-level parallelism
// with a small worker count shortens the run.
//
// The worker count is bounded rather than "all processors": the scaling probes compare wall-clock samples, and their
// value depends on the scheduler having room left.
[assembly: Parallelize(Workers = 4, Scope = ExecutionScope.MethodLevel)]
