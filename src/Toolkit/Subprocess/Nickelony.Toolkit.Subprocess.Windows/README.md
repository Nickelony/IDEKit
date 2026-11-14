# Nickelony.Toolkit.Subprocess.Windows

**A Windows job object that ends the processes assigned to it** when its last handle is released, for a host that
must not strand a child process after a crash.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Subprocess.Windows.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Subprocess.Windows)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It references no other package. A host that runs processes takes
[`Nickelony.Toolkit.Subprocess`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Subprocess/Nickelony.Toolkit.Subprocess/README.md),
which brings this package and binds a child through `PlatformChildProcessGuard`; take this package alone to
manage a job of its own.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Subprocess.Windows --prerelease
```

```csharp
using System.Diagnostics;
using Nickelony.Toolkit.Subprocess.Windows;

using var job = new KillOnCloseJobObject();
using Process helper = Process.Start("my-helper.exe")!;

if (!job.TryAssign(helper, out JobObjectFailure? failure) && failure is not null)
    Console.WriteLine($"The helper is not guarded: {failure.FailureReason}");
```

Disposing the job, or ending the host, ends every process still in it and every descendant those processes
started after the assignment.

## Remarks

- **`TryAssign` never throws for a refused assignment.** The operating system refuses a process that has
  already exited and a process whose job forbids nesting; the failure carries the Win32 error code.
- **A decline with no failure is not a new problem.** A call after `Dispose` or after the host began to exit, or after
  an earlier call could not create the job, returns `false` with no failure, because that earlier call reported it.
- **`Dispose` is safe beside a running `TryAssign`.** The call finishes with the handle it holds, and the job closes
  after it.
- **The job is created on the first assignment** and holds `JobObjectLimitKillOnJobClose`.

The [subprocess guide](https://github.com/Nickelony/Toolkit/blob/main/docs/SubprocessGuide.md) owns how the
runner and the guard use the job.

## License

MIT © 2018-2026 Kewin Kupilas.
