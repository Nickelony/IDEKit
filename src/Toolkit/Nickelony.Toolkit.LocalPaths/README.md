# Nickelony.Toolkit.LocalPaths

**Local file-system paths with one spelling and one identity** for any application: normalize a path, compare two paths by the case rule of the operating system, and test whether a path lies below a folder.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.LocalPaths.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.LocalPaths)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A local path names one file in many spellings: `C:/Maps/../Maps/Level.map`, `c:\maps\level.map` and `C:\Maps\Level.map\` can all be the same file. A host that keys a dictionary, a cache or an open-file list by path needs one spelling and one comparison, so every part of the program agrees on which paths are the same file. The package references nothing, so a host with no editor takes it as it is.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.LocalPaths --prerelease
```

```csharp
using Nickelony.Toolkit.LocalPaths;

LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.ForCurrentPlatform;

string map = LocalPath.Normalize(@"C:/Maps/../Maps/Level.map");           // C:\Maps\Level.map
var known = new HashSet<string>(policy.Comparer) { map };

bool same = known.Contains(LocalPath.Normalize(@"c:\maps\LEVEL.MAP"));      // true on Windows and macOS
bool inside = LocalPath.IsDirectoryOrDescendant(map, @"C:\Maps", policy);   // true
string? where = LocalPath.DescribeFolder([@"C:\Maps"], @"C:\Maps\Rooms", policy); // "Rooms"
```

## Remarks

- **A path must be fully qualified.** A relative path resolves against the current directory of the process, which would make its identity depend on ambient state, so `Normalize` throws for it and `TryNormalize` returns `false`.
- **A stream or a device is not a file path.** On Windows `Normalize` throws `NotSupportedException` for a colon after the volume identifier (`c:\a.lua:stream`) and for a path that the operating system resolves to a device (`c:\NUL`), and `TryNormalize` returns `false`.
- **The package keeps no list of reserved names**, because which names are devices depends on the Windows version.
- **Normalizing keeps the casing.** The result has unified separators and no trailing separator, and it keeps the input casing, so compare normalized paths with a `LocalPathComparisonPolicy` and never with `==`.
- **The case rule is an assumption.** `ForCurrentPlatform` ignores case on Windows and macOS and compares ordinally elsewhere. It never probes the volume, and it does not normalize Unicode, so the NFC and NFD spellings of one macOS file are two paths.
- **Every component that compares paths needs the same policy.** Pass one `LocalPathComparisonPolicy` to all of them.

## License

MIT © 2026 Kewin Kupilas.
