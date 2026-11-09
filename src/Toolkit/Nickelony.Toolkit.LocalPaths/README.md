# Nickelony.Toolkit.LocalPaths

**Local file-system paths with one spelling and one identity** for any application: normalize a path, compare two paths by the case rule of the operating system, test whether a path lies below a folder, find its casing on disk, and convert it to a `file:` URI and back.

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

A path written in another casing, such as one typed on Windows, fails to open on a case-sensitive file system.
`LocalPathResolver` returns each segment as the disk spells it, and `FileUriConversion` converts a path to a `file:` URI
and back:

```csharp
string projectFolder = @"C:\Projects\Tomb"; // an example folder that holds maps\Level.map
string onDisk = LocalPathResolver.Uncached.Resolve(Path.Combine(projectFolder, "maps", "LEVEL.MAP")); // <projectFolder>/Maps/Level.map
string uri = FileUriConversion.FromPath(@"C:\Maps\Level 1.map");                                       // file:///C:/Maps/Level%201.map
```

## Remarks

- **A path must be fully qualified.** A relative path would make its identity depend on the current directory, so `Normalize` throws for it and `TryNormalize` returns `false`.
- **Normalizing keeps the casing**, so compare normalized paths with a `LocalPathComparisonPolicy` and never with `==`.
- **The case rule is an assumption.** `ForCurrentPlatform` ignores case on Windows and macOS and never probes the volume, so a case-sensitive volume on Windows or a case-insensitive one on Linux compares by the wrong rule.
- **Components share one policy.** Pass the same `LocalPathComparisonPolicy` to every component that compares paths, because two rules disagree about which documents are open.
- **A remote `file:` authority is not a local path.** `TryGetPath` returns `false` for it unless the host passes `FileUriAuthorityPolicy.AllowRemote`.

The [local paths guide](https://github.com/Nickelony/Toolkit/blob/main/docs/LocalPathsGuide.md) owns the case policy, the identity rule, the resolver and the URI rules.

## License

MIT © 2026 Kewin Kupilas.
