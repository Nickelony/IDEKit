# Nickelony.Toolkit.QuickPick.Files

**The file list of a quick open** in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family. It lists the files below the root folders as the files mode of a `Nickelony.Toolkit.QuickPick` controller, keeps the list current with file watchers, and opens the file the user picks.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.QuickPick.Files.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.QuickPick.Files)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references `Nickelony.Toolkit.FileWatching`, `Nickelony.Toolkit.QuickPick`, `Nickelony.Toolkit.AsyncCoordination` and
`Nickelony.Toolkit.LocalPaths`, and not the document store `Nickelony.CodeKit.Documents`, so a host takes the quick open
without the document store.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.QuickPick.Files --prerelease
```

```csharp
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick.Files;
using Nickelony.Toolkit.QuickPick;

string rootFolder = Directory.GetCurrentDirectory();   // any absolute local path

using var files = new FileQuickPickProvider(
    [rootFolder],
    LocalPathComparisonPolicy.ForCurrentPlatform,
    openFileAsync: (request, cancellationToken) =>
    {
        Console.WriteLine($"{request.FilePath}:{request.Position?.LineNumber}:{request.Position?.ColumnNumber}");
        return Task.CompletedTask;
    },
    options: new FileQuickPickOptions { ExcludeGlobs = ["bin", "obj", ".git"] });

using var controller = new QuickPickController([new QuickPickMode(files)]);   // create it on the UI thread; it is disposed before `files`

controller.Open();
```

## Remarks

- **The first query walks the roots on a pool thread.** After that, the list follows one file watcher per root, and a query never walks.
- **A host with a document store passes the store's comparison.** Pass `store.Options.IdentityPolicy.DefaultPathComparison`, so the list and the documents agree on which paths are one file.
- **The list refreshes by itself while its mode is open.** The provider raises `ItemsChanged` on a pool thread, and the `QuickPickController` that offers it refreshes on the dispatcher thread; `FilesChanged` is raised with it for a host that reacts in another way.
- **The list is bounded.** It holds at most `FileQuickPickOptions.MaxFiles` files.
- **The options bring a host in.** `HonorGitIgnore` keeps what the `.gitignore` files name out of the list, `EntryFilter` shows only the entries that a filter of the host shows at full strength, `GetRecentlyOpenedPaths` adds the files the host opened by other means to the recently opened group, and `FileSystem` with `CreateWatcher` lists a virtual or remote file system.

The [quick pick palette guide](https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickPaletteGuide.md#files) owns the rows, the query grammar, the globs and the watcher recovery.

## License

MIT © 2018-2026 Kewin Kupilas.
