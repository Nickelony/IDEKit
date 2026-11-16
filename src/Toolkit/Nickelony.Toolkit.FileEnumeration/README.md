# Nickelony.Toolkit.FileEnumeration

**A path glob filter and a file-tree walk** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: exclude files and folders by gitignore-like globs, and list the files below a root folder without following links.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.FileEnumeration.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.FileEnumeration)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The quick-open file list of `Nickelony.Toolkit.QuickPick.Files` walks a root folder with this package, and `Nickelony.Toolkit.FileSearch` walks with it for find in files. A host that needs the same walk for a project scan can use it alone. It references only `Nickelony.Toolkit.LocalPaths`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.FileEnumeration --prerelease
```

```csharp
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.LocalPaths;

string root = LocalPath.Normalize(@"C:\Projects\Tomb");   // any absolute local path
var filter = new PathGlobFilter(["bin", "obj", "*.tmp", "docs/build"], LocalPathComparisonPolicy.ForCurrentPlatform);

foreach (string file in FileTreeWalker.List(root, root, filter, cancellationToken))
    Console.WriteLine(file);
```

A walk can also leave out what the `.gitignore` files of the root and of its subfolders name, and it can read a file system of the host in place of the local disk:

```csharp
IFileTreeFileSystem fileSystem = LocalFileTreeFileSystem.Instance;   // or a file system of your own
var gitIgnore = new GitIgnoreFilter(root, fileSystem, LocalPathComparisonPolicy.ForCurrentPlatform);

foreach (string file in FileTreeWalker.List(root, root, filter, fileSystem, gitIgnore, entryFilter: null, cancellationToken))
    Console.WriteLine(file);
```

A filter of the host judges each entry by its path, name, kind and attributes, so a walk can list only the files of one language:

```csharp
var include = new PathGlobFilter(["*.lua"], LocalPathComparisonPolicy.ForCurrentPlatform);

var entryFilter = new FileTreeEntryFilter((entry, relativePath) =>
    entry.IsDirectory || include.Matches(relativePath) ? FileTreeEntryVisibility.Shown : FileTreeEntryVisibility.Hidden);

foreach (string file in FileTreeWalker.List(root, root, filter, fileSystem, gitIgnore: null, entryFilter, cancellationToken))
    Console.WriteLine(file);
```

## Remarks

- **Names and paths.** A glob without a slash matches the name of an entry at any depth. A glob with a slash before its last name, or at its start, is anchored at the root and matches segment by segment, and its `**` segment spans folders.
- **Folders.** A folder that matches is skipped with everything below it, and `ExcludesPath` tests each folder of a path.
- **Selecting.** `Matches` reads the same globs as a selection: it tells whether one path is chosen by a glob itself, without looking at the folders above it.
- **Case.** The `LocalPathComparisonPolicy` decides whether casing matters, and the walk uses the same policy to place an entry below the root.
- **Links.** The walk includes hidden files and skips every link: an entry with a link target, such as a symbolic link or a junction. A cloud-sync placeholder, such as a file that OneDrive keeps on demand, carries the reparse-point attribute without a link target, so the walk lists it whatever the placeholder compatibility mode of the process, and opens none.
- **The `.gitignore` files.** `GitIgnoreFilter` follows the pattern format of Git: anchoring, `**`, a trailing slash for folders, `!` to include again, and a deeper file overriding a shallower one. It always excludes an entry named `.git`, as Git does, and it does not read POSIX classes such as `[[:alpha:]]`. It caches what it read, so create one for each walk.
- **The entry filter.** `FileTreeEntryFilter` shows, dims or hides each entry after the globs and the `.gitignore` files ran. A walk skips a hidden entry and does not enter a hidden folder, and it lists only what shows at full strength, so a dimmed entry and everything below a dimmed folder stay out. The rule reads the attributes of the listing, runs on any thread and never throws, and `Invalidate` tells every tree and file list that shares the filter to read again. The [file tree filtering design](https://github.com/Nickelony/Toolkit/blob/main/docs/FileTreeFilteringDesign.md) gives the reasons.
- **A file system of your own.** `IFileTreeFileSystem` reads the folders, the attributes and the text of a file, so a host with a virtual or remote file system lists its own files with the same walk.

## License

MIT © 2018-2026 Kewin Kupilas.
