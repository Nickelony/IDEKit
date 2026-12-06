# Nickelony.Toolkit.SingleInstance

**A single-instance gate for a desktop application** on Windows, Linux and macOS, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: the first instance owns the name, and a later instance hands its command line to the owner and exits.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.SingleInstance.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.SingleInstance)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A window message reaches the first instance on Windows only. The gate uses a per-user lock and a per-user pipe of [`Nickelony.Toolkit.UserPipes`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.UserPipes/README.md), which admits the current user alone, so the same code runs everywhere.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.SingleInstance --prerelease
```

```csharp
using Nickelony.Toolkit.SingleInstance;

SingleInstanceAcquireResult acquired = SingleInstanceGate.Acquire(
    "tomb-editor",
    new SingleInstanceGateOptions
    {
        HandleArguments = arguments => OpenFiles(arguments),
        Dispatcher = uiDispatcher,
    });

if (acquired.Outcome is SingleInstanceAcquireOutcome.AlreadyOwned)
{
    await SingleInstanceGate.SendAsync("tomb-editor", args);   // the first instance opens the files
    return;
}

using (acquired.Gate)
    RunApplication();
```

## Remarks

- **The operating system releases the lock when the owner exits or crashes.** A stale lock never keeps the next start out.
- **A hand-over is acknowledged.** `SendAsync` ends as `Delivered` once the owner received the arguments and queued its handler.
- **A request to close asks every executable of an install to leave.** An updater passes the names to `SingleInstanceCloser.CloseAsync`; each executable answers through the `HandleCloseRequestAsync` option of `Acquire` after it saved, and the result says which ones refused.
- **A message is bounded.** `MaxArguments` arguments of `MaxArgumentBytes` bytes each, so a peer that sends garbage costs one refused message.

The [single-instance guide](https://github.com/Nickelony/Toolkit/blob/main/docs/SingleInstanceGuide.md) owns the protocol and the outcomes.

## License

MIT © 2018-2026 Kewin Kupilas.
