# Benchmarks

BenchmarkDotNet benchmarks for the hot paths of `Nickelony.CodeKit.Text`, `Nickelony.CodeKit.Editor`,
`Nickelony.Toolkit.TextDiff` and `Nickelony.Toolkit.KeyBindings`. The project is neither packed nor run by
`dotnet test`.

## Run

Run one benchmark class by filtering on its name. A benchmark runs only in the Release configuration:

```powershell
dotnet run -c Release --project benchmarks/Nickelony.Benchmarks -- --filter "*KeyBindingDispatchBenchmarks*"
```

- `--list flat` prints every benchmark by its full name.
- `--job short` takes a few seconds per benchmark and is enough to check that a class still runs. Its numbers are
  rough, so a before/after comparison uses the default job.
- Every class reports allocated bytes per operation, because the typing and key-press paths are judged on
  allocation and on time.

## Results

BenchmarkDotNet writes its reports to `artifacts/benchmarks/results` below the repository root: Markdown, HTML,
CSV and JSON for each class. The folder is git-ignored. To compare a change, run the same class on both commits and
compare the JSON, or the `Mean` and `Allocated` columns of the Markdown report.

## Shape

- The folders follow the packages: `Text/`, `Editor/`, `TextDiff/` and `KeyBindings/`. One class measures
  one component, and a `[Params]` property sets the document size or the catalog size.
- `Support/Workloads.cs` builds every document, so all classes measure the same text shapes.
- A benchmark class is public and unsealed, because BenchmarkDotNet derives its runnable type from it.
- `QuoteRunBenchmarks` grows the input by a factor of four per step, so a quadratic cost shows as a mean sixteen
  times larger instead of four.
