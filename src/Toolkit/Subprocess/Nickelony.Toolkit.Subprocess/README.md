# Nickelony.Toolkit.Subprocess

**Run-to-completion external-process execution** for compiler, formatter, linter, and generator integration,
and guards that end a child process with its parent.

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
- **`IChildProcessLifetimeGuard` ends a child with its parent.** `PlatformChildProcessGuard.Instance.Bind(process)` assigns a started `Process` to a shared kill-on-close job object on Windows and does nothing elsewhere. `PlatformChildProcessGuard.WithWatchdog` adds a watchdog shell on Linux and macOS, which ends the child about a second after the host is gone.
- **`KillDescendantsWithRun` ends a detached descendant with its run.** On Windows the runner puts the process in a job object of its own and releases it when the process has exited, so a descendant that holds the redirected pipes cannot make the output unavailable; on other platforms the option has no effect.
- **A canceled or timed-out run asks the process to stop before it terminates it.** The process gets `StopGracePeriod` to exit on its own, by Ctrl+C on a Windows console, `WM_CLOSE` on a Windows window or `SIGTERM` elsewhere, and `ProcessRunResult.StoppedGracefully` reports whether it did. The run ends the descendants either way, and a zero period terminates at once.
- **`LoginShellEnvironmentReader` finds the tools of a terminal from a Finder launch.** A host started from the Finder or a desktop launcher has the bare environment of the session. `ReadAsync` reads the login shell, `ApplyToCurrentProcess` merges its `PATH` into the process, and both do nothing on Windows or in a host started from a terminal.

The [subprocess guide](https://github.com/Nickelony/Toolkit/blob/main/docs/SubprocessGuide.md) owns the capture behavior, the request validation, the outcome model, the handle lifetime, the options, and the cancellation contract.

## License

MIT © 2018-2026 Kewin Kupilas.
