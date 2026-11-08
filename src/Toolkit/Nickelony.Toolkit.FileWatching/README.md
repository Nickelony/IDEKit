# Nickelony.Toolkit.FileWatching

**Debounced file-system watching with snapshot-based recovery** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family. It watches the files of a root folder, coalesces bursts of changes into batches, and reconciles the changes missed while a watcher was unavailable.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.FileWatching.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.FileWatching)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references `Nickelony.Toolkit.LocalPaths`, for the local-path comparison, `Nickelony.Toolkit.AsyncCoordination`, for the cancellation of its lifetime token and the observation of its background tasks, and the logging abstractions, so a host takes it without the editor packages. The language-server
provider framework builds its workspace watching on it, and a host that owns its own watcher glue can use it directly.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.FileWatching --prerelease
```

```csharp
using Nickelony.Toolkit.FileWatching;

string rootFolderPath = Directory.GetCurrentDirectory();   // any absolute local path
FileWatchSpecification[] specifications = [new("*.cs", IncludeSubdirectories: true)];

using var watcher = new FileWatcher(
    rootFolderPath,
    dispatchAsync: (batch, cancellationToken) =>
    {
        foreach (FileChange change in batch.Entries)
            Console.WriteLine($"{change.Kind}: {change.FilePath}");

        return Task.CompletedTask;
    },
    specifications);

FileWatcherStartResult result = watcher.Start();

if (!result.Succeeded)
    Console.WriteLine($"The watcher did not start: {result.Outcome}.");
```

A bare `FileWatcher` stops for good after an engine error unless the host passes `onWatcherFailed` and replaces it. A `FileWatchSupervisor` owns the
watcher and the `FileSnapshotTracker` of one root: when the watcher fails, it starts a replacement and dispatches the changes that the tracked
snapshot shows were missed, so a host that watches for the life of a window takes the supervisor.

## Remarks

- **Bursts coalesce.** Changes close together form one batch, and a sustained stream still dispatches periodically.
- **A failed dispatch retries with backoff.** After the attempt limit the batch is dropped and the owner is told once, so it can replace the watcher.
- **Patterns are file-name filters.** A filter holds no directory separator, and the casing rule follows the `LocalPathComparisonPolicy` that the host passes.

The [file watching guide](https://github.com/Nickelony/Toolkit/blob/main/docs/FileWatchingGuide.md) owns the lifecycle, the recovery model and the limitations.

## License

MIT © 2026 Kewin Kupilas.