# Nickelony.Toolkit.LocalPaths

**Local file-system paths with one spelling and one identity** for any application: normalize a path, compare two paths by the case rule of the operating system, test whether a path lies below a folder, find its casing on disk, find where it finally leads through links, convert it to a `file:` URI and back, and name a document that is not a file by URI.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.LocalPaths.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.LocalPaths)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A local path names one file in many spellings: `C:/Maps/../Maps/Level.map`, `c:\maps\level.map` and `C:\Maps\Level.map\` can all be the same file. A host that keys a dictionary, a cache or an open-file list by path needs one spelling and one comparison, so every part of the program agrees on which paths are the same file. The package references nothing, so a host with no editor can use it as it is.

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
bool inside = LocalPath.IsFolderOrDescendant(map, @"C:\Maps", policy);   // true
string? where = LocalPath.DescribeFolder([@"C:\Maps"], @"C:\Maps\Rooms", policy); // "Rooms"
```

A path written in another casing, such as one typed on Windows, fails to open on a case-sensitive file system.
`LocalPathCasingResolver` returns each segment as the disk spells it, and `FileUriConversion` converts a path to a `file:` URI
and back:

```csharp
string projectFolder = @"C:\Projects\Tomb"; // an example folder that holds maps\Level.map
string onDisk = LocalPathCasingResolver.Uncached.Resolve(Path.Combine(projectFolder, "maps", "LEVEL.MAP")); // <projectFolder>/Maps/Level.map
string uri = FileUriConversion.FromPath(@"C:\Maps\Level 1.map");                                       // file:///C:/Maps/Level%201.map
```

## Remarks

- **Identity.** What counts as the same file, and why a path must be fully qualified, is in the [identity rule](https://github.com/Nickelony/Toolkit/blob/main/docs/LocalPathsGuide.md#the-identity-rule).
- **Comparison.** Compare normalized paths with a `LocalPathComparisonPolicy` and never with `==`; the [case policy](https://github.com/Nickelony/Toolkit/blob/main/docs/LocalPathsGuide.md#the-case-policy) says why every component shares one.
- **Links.** `FileSystemLinkProbe` tells a symbolic link or a junction from a cloud-sync placeholder, which carries the same reparse-point attribute and has no link target; the [link test](https://github.com/Nickelony/Toolkit/blob/main/docs/LocalPathsGuide.md#links) has the example.
- **Final paths.** `LocalPath.TryGetFinalPath` finds where a path finally leads through symbolic links, junctions and mount points, and `IsFolderOrDescendantThroughLinks` tests a path against a folder by those final paths, so a link inside a folder that leads out of it fails the test; a path whose links cannot be followed is outside, and a path on a drive, server or share that the folder does not name is never opened. Both read the disk and block. The [final paths section](https://github.com/Nickelony/Toolkit/blob/main/docs/LocalPathsGuide.md#final-paths) has the example.
- **Forecasts.** A `FileForecast` tells where files will be once the changes of a step ran, so an undo entry checks itself before the first one runs; [what a step will leave](https://github.com/Nickelony/Toolkit/blob/main/docs/LocalPathsGuide.md#what-a-step-will-leave) has the example.
- **URIs.** Which `file:` URIs convert to a local path is in the [file URI rules](https://github.com/Nickelony/Toolkit/blob/main/docs/LocalPathsGuide.md#file-uris).
- **Documents.** A `DocumentUri` names a file, an unsaved buffer or any other document, and a `DocumentIdentityPolicy` decides which spellings are one document and which volumes are case-sensitive; the [document identity rules](https://github.com/Nickelony/Toolkit/blob/main/docs/LocalPathsGuide.md#document-identity) have the example.

The [local paths guide](https://github.com/Nickelony/Toolkit/blob/main/docs/LocalPathsGuide.md) owns the resolver as well.

## License

MIT © 2018-2026 Kewin Kupilas.
