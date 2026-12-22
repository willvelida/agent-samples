---
name: dotnet-performance
description: Diagnoses and fixes slow or memory-heavy .NET code using measurements - counters, traces and BenchmarkDotNet. Use for slow endpoints, high CPU, high allocations, or when asked to optimize C#. Requires a before-and-after measurement.
---

# .NET performance

## 1. Define the problem

Write down the scenario, the measure (latency percentile, throughput, CPU or allocation), the current value and the target. Without a target, ask for one or propose one.

## 2. Measure the whole scenario

Use a Release build and a realistic load.

```bash
dotnet-counters monitor --process-id <pid>
dotnet-trace collect --process-id <pid> --duration 00:00:30
```

| What you see | Look at |
|---|---|
| High CPU | The hottest methods in the trace |
| Low CPU, slow responses | Database, HTTP calls, locks, thread pool queue |
| Frequent garbage collection | Allocations on the hot path |
| Slow only at first | Start-up, JIT, cold caches, connection set-up |

Check I/O and queries before code. An N+1 query costs more than any loop.

## 3. Isolate the hot path

```csharp
[MemoryDiagnoser]
public class ParserBenchmarks
{
    [Benchmark(Baseline = true)]
    public int Current() => Parser.Parse(Input);

    [Benchmark]
    public int Proposed() => ParserV2.Parse(Input);
}
```

Run with `dotnet run -c Release`. Use several input sizes, and return a result so that the work is not optimized away.

## 4. Change one thing, then measure again

Order of preference: do less work, improve the algorithm, reduce I/O, reduce allocations, then micro-optimize.

Keep the change only if it helps the **whole scenario**, not only the benchmark, and the gain is larger than the measured error. Otherwise revert it.

## Finish with

| Scenario | Before | After | Change | Error margin |
|---|---|---|---|---|

Add the machine and runtime version, test results, and any loss of readability. Never state a gain you did not measure.
