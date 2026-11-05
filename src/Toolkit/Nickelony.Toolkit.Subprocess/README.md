# Nickelony.Toolkit.Subprocess

**Run-to-completion external-process execution** for compiler, formatter, linter, and generator integration,
and a guard that ends a child process with its parent, targeting `net8.0` with nullable reference types.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Subprocess.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Subprocess)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It references no other package of this repository, so a host adopts process execution without an editor or
UI-framework dependency.

## Getting started

```powershell
dotnet add package Nickelony.Toolkit.Subprocess --prerelease
```

Type against `IProcessRunner` so the process orchestration stays testable without launching real processes:

```csharp
using Nickelony.Toolkit.Subprocess;

IProcessRunner runner = new ProcessRunner();
ProcessRunResult result = await runner.RunAsync(
    new ProcessRunRequest
    {
        FileName = "dotnet",
        ArgumentList = ["format", "--verify-no-changes"],
        RedirectStandardOutput = true,
        RedirectStandardError = true
    },
    CancellationToken.None);

if (result.Succeeded)
    Console.WriteLine(result.StandardOutput);
```

## Remarks

- **Batch-scoped by design.** One request runs one process to a terminal outcome, and redirected standard output and error are drained while it runs, so output larger than the operating-system pipe buffer cannot block the run.
- **There is no standard-input piping or streaming**; an interactive or streaming process is out of scope.
- **`IChildProcessLifetimeGuard` ends a child with its parent.** `PlatformChildProcessGuard.Instance.Bind(process)` assigns a started `Process` to a shared kill-on-close job object on Windows, so the operating system terminates it when the host exits, and does nothing on other platforms.
- **`Bind` never throws and takes no logger.** The returned `ChildProcessBindResult` says whether the process is `Bound`, `NotGuarded` or `Failed`, and the caller logs a failure.
- **Capture is bounded and can fail.** After the exit is observed, the capture waits a bounded grace period for the pipes to close. The text is reported as unavailable when a descendant keeps a pipe open past that period or the capture fails.
- **Capture bound.** `ProcessRunnerOptions.MaxCapturedCharactersPerStream` bounds each stream by default and discards the characters past the bound while the pipe keeps being drained and the process keeps running. `StandardOutputTruncated` or `StandardErrorTruncated` reports that output past the bound was discarded, so the text is incomplete, and `null` removes the bound.
- **Cancellation is an outcome, not an exception.** An already-canceled token yields `CanceledBeforeStart` without launching anything; a token canceled while the runner waits yields `Canceled` after it attempted to terminate the process and its descendants.
- **`IProcessLauncher.Start` lets the caller drive the process.** It returns an `IProcessHandle` that the caller
  owns and disposes, and it rejects a request with `UseShellExecute` set, because a shell launch produces no handle.
  `IProcessRunner.RunAsync` and the blocking `Run` drive a request to completion, and `ProcessRunner` implements
  both interfaces.

The [subprocess guide](https://github.com/Nickelony/Toolkit/blob/main/docs/SubprocessGuide.md) owns the capture behavior, the request validation, the outcome model, the handle lifetime, the options, and the cancellation contract.

## License

MIT © 2026 Kewin Kupilas.
