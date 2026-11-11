# Nickelony.Toolkit.FileEnumeration

**A path glob filter and a file-tree walk** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: exclude files and folders by gitignore-like globs, and list the files below a root folder without following links.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.FileEnumeration.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.FileEnumeration)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The quick-open file list of `Nickelony.Toolkit.QuickPick.Files` walks a root folder with this package, and a host that needs the same walk for find in files or a project scan takes it alone. It references only `Nickelony.Toolkit.LocalPaths`.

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

## Remarks

- **Names and paths.** A glob without a slash matches the name of an entry at any depth. A glob with a slash before its last name, or at its start, is anchored at the root and matches segment by segment, and its `**` segment spans folders.
- **Folders.** A folder that matches is skipped with everything below it, and `ExcludesPath` tests each folder of a path.
- **Case.** The `LocalPathComparisonPolicy` decides whether casing matters, and the walk uses the same policy to place an entry below the root.
- **Links.** The walk includes hidden files and skips every entry that carries the reparse-point attribute, such as a symbolic link or a junction.

## License

MIT © 2026 Kewin Kupilas.
