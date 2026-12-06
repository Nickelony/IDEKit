# Nickelony.Toolkit.FileEnumeration

**A path glob filter and a file-tree walk** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: exclude files and folders by gitignore-like globs, and list the files below a root folder without following links.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.FileEnumeration.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.FileEnumeration)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The quick-open file list of `Nickelony.Toolkit.QuickPick.Files` and the find in files of `Nickelony.Toolkit.FileSearch` walk a root folder with this package. A host can use it alone; it references only `Nickelony.Toolkit.LocalPaths`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.FileEnumeration --prerelease
```

```csharp
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.LocalPaths;

string rootFolderPath = LocalPath.Normalize(@"C:\Projects\Tomb");   // any absolute local path
var filter = new PathGlobFilter(["bin", "obj", "*.tmp", "docs/build"], LocalPathComparisonPolicy.ForCurrentPlatform);

foreach (string file in FileTreeWalker.EnumerateFiles(rootFolderPath, rootFolderPath, filter, cancellationToken))
    Console.WriteLine(file);
```

A walk can also leave out what the `.gitignore` files of the root and of its subfolders name, and it can read a file system of the host in place of the local disk:

```csharp
IFileTreeFileSystem fileSystem = LocalFileTreeFileSystem.Instance;   // or a file system of your own
var gitIgnore = new GitIgnoreFilter(rootFolderPath, fileSystem, LocalPathComparisonPolicy.ForCurrentPlatform);

foreach (string file in FileTreeWalker.EnumerateFiles(rootFolderPath, rootFolderPath, filter, fileSystem, gitIgnore, entryFilter: null, cancellationToken))
    Console.WriteLine(file);
```

A filter of the host judges each entry by its path, name, kind and attributes, so a walk can list only the files of one language:

```csharp
var include = new PathGlobFilter(["*.lua"], LocalPathComparisonPolicy.ForCurrentPlatform);

var entryFilter = new FileTreeEntryFilter((entry, relativePath) =>
    entry.IsDirectory || include.Matches(relativePath) ? FileTreeEntryVisibility.Shown : FileTreeEntryVisibility.Hidden);

foreach (string file in FileTreeWalker.EnumerateFiles(rootFolderPath, rootFolderPath, filter, fileSystem, gitIgnore: null, entryFilter, cancellationToken))
    Console.WriteLine(file);
```

## Remarks

- **Names and paths.** A glob without a slash matches the name of an entry at any depth. A glob with a slash before its last name,
  or at its start, is anchored at the root and matches segment by segment, and its `**` segment spans folders.
- **Folders.** A matching folder is skipped with everything below it, and `MatchesPathOrAncestor` tests each folder of a path.
- **Selecting.** `Matches` tells whether a glob matches one path itself, without looking at the folders above it, so a caller
  that selects entries reads it as the inclusion test and one that leaves entries out reads it as the exclusion test.
- **Case.** The `LocalPathComparisonPolicy` decides whether casing matters.
- **Links.** The walk includes hidden files and skips every link, such as a symbolic link or a junction. A cloud-sync placeholder
  carries the reparse-point attribute without a link target, so the walk lists it and opens none, whatever the placeholder
  compatibility mode of the process.
- **The `.gitignore` files.** `GitIgnoreFilter` follows the pattern format of Git and reads neither the global ignore file nor
  `.git/info/exclude`. It caches what it reads, so create one for each walk.
- **The entry filter.** `FileTreeEntryFilter` shows, dims or hides each entry after the globs and the `.gitignore` files ran. A walk
  lists only what shows at full strength, so a dimmed entry and everything below a dimmed folder stay out. The
  [file tree filtering design](https://github.com/Nickelony/Toolkit/blob/main/docs/FileTreeFilteringDesign.md) gives the reasons.
- **A file system of your own.** `IFileTreeFileSystem` reads the folders, the attributes and the text of a file, so a host with a
  virtual or remote file system lists its own files with the same walk.

## License

MIT © 2018-2026 Kewin Kupilas.
