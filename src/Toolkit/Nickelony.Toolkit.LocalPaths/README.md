# Nickelony.Toolkit.LocalPaths

**Local file-system paths with one spelling and one identity** for any application: normalize a path, compare two paths by the case rule of the operating system, test whether a path lies below a folder, find the casing a path has on disk, and convert a path to a `file:` URI and back.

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

The part of a path below a folder comes from the same rule, so a key or a glob does not strip the folder by hand. `Path.GetRelativePath` cannot stand in for it, because it compares ordinally on a Unix-like system and answers `..` for a path outside:

```csharp
bool below = LocalPath.TryGetRelativePathWithSlashes(@"C:\Maps\Rooms\A.map", @"C:\Maps", policy, out string key); // true, key is "Rooms/A.map"
string moved = LocalPath.Rebase(@"C:\Maps\Rooms\A.map", @"C:\Maps", @"D:\Backup", policy);                       // D:\Backup\Rooms\A.map
```

A path written in another casing, such as one typed on Windows, fails to open on a case-sensitive file system. `LocalPathResolver` lists the folders on the way and returns each segment as the disk spells it. Both calls take a fully qualified path, here a folder `projectFolder` that holds `Maps/Level.map`:

```csharp
string onDisk = LocalPathResolver.Uncached.Resolve(Path.Combine(projectFolder, "maps", "LEVEL.MAP"));
string entry = LocalPathResolver.Uncached.ResolveEntry(Path.Combine(projectFolder, "Maps"), "LEVEL.MAP");
// both: <projectFolder>/Maps/Level.map
```

A dropped file, a saved project or an agent's resource names a file as a `file:` URI. `FileUriConversion` builds one from a fully qualified path and reads one back with the same guards as `LocalPath`:

```csharp
string uri = FileUriConversion.FromPath(@"C:\Maps\Level 1.map");   // file:///C:/Maps/Level%201.map

bool local = FileUriConversion.TryGetPath(uri, out string path);   // true, path is C:\Maps\Level 1.map
bool remote = FileUriConversion.TryGetPath("file://server/share/a.map", out _); // false
```

## Remarks

- **A path must be fully qualified.** A relative path resolves against the current directory of the process, which would make its identity depend on ambient state, so `Normalize` and `LocalPathResolver` throw for it and `TryNormalize` returns `false`.
- **A stream or a device is not a file path.** On Windows `Normalize` throws `NotSupportedException` for a colon after the volume identifier (`c:\a.lua:stream`) and for a path that the operating system resolves to a device (`c:\NUL`), and `TryNormalize` returns `false`.
- **The package keeps no list of reserved names**, because which names are devices depends on the Windows version.
- **Normalizing keeps the casing.** The result has unified separators and no trailing separator, and it keeps the input casing, so compare normalized paths with a `LocalPathComparisonPolicy` and never with `==`.
- **The case rule is an assumption.** `ForCurrentPlatform` ignores case on Windows and macOS and compares ordinally elsewhere. It never probes the volume, and it does not normalize Unicode, so the NFC and NFD spellings of one macOS file are two paths.
- **Every component that compares paths needs the same policy.** Pass one `LocalPathComparisonPolicy` to all of them.
- **Resolving reads the disk; `LocalPath` never does.** Where a folder holds several spellings of a name, the spelling named wins, and otherwise the first in ordinal order, whatever order the folder lists them in. A segment that does not exist keeps its casing, and so does everything below it.
- **On a case-sensitive file system an existing entry wins.** A name that differs from an entry only in case resolves to that entry, so a path about to be created in another casing names the file that exists.
- **`Resolve` lists every folder on the way.** The cost grows with the entry count of each ancestor, so a caller that holds the resolved folder calls `ResolveEntry`, and one that resolves many paths uses a new instance.
- **`Uncached` sees every change and is safe to share.** `new LocalPathResolver()` lists each folder once and keeps the listing, so it never sees a file created after that, and it is not safe to share between threads; use one for a phase that writes no file.
- **A remote authority is not a local path.** `TryGetPath` returns `false` for `file://server/share/a.map`, because a UNC path can make Windows authenticate to the machine the URI names. A call that passes `FileUriAuthorityPolicy.AllowRemote` gets the UNC path on Windows, and other platforms still return `false`. The empty and `localhost` authorities are local under either policy.
- **`TryGetPath` never throws, and `FromPath` throws like `LocalPath.Normalize`.** A URI whose path the rules reject, such as a stream name or a device on Windows, returns `false`. `FromPath` escapes `%`, `#` and `?` itself, so a file name such as `a%41b.txt` survives the round trip.

## License

MIT © 2026 Kewin Kupilas.
