# Nickelony.Toolkit.ArchiveExtraction

**Archive extraction that never writes outside its folder** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: it reads zip files in this version, resolves every entry before anything is written, publishes each file whole or not at all, reports its progress and honors cancellation.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.ArchiveExtraction.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.ArchiveExtraction)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

An archive from the network can name an entry that climbs out of the target folder (a zip slip), and a write that fails halfway leaves a broken file. A host that unpacks a downloaded engine or a plugin needs neither failure. The package references only `Nickelony.Toolkit.AtomicFiles` and `Nickelony.Toolkit.LocalPaths`, so an application with no file operations and no editor can use it as it is.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.ArchiveExtraction --prerelease
```

```csharp
using Nickelony.Toolkit.ArchiveExtraction;

var extractor = new ArchiveExtractor();

ArchiveExtractionResult result = await extractor.ExtractArchivesAsync(
    [@"C:\Downloads\engine.zip"],
    @"C:\Engines\Current",
    new ArchiveExtractionOptions { PathPrefixToTrim = "Engine/Bin/" },
    progress,
    cancellationToken);
```

## Remarks

- **Every path is resolved before anything is written.** `ConfinedPathResolver.Resolve` refuses an empty or blank name, a rooted path, a name that no path can hold (on Windows a segment that is a device name such as `CON`, `aux.txt` or `COM1`, in any folder of the path, alone or with an extension; a character that a path cannot contain) and a path that climbs out of the folder on every system, and on Windows a drive-relative path and an alternate stream (a colon), with an `InvalidDataException`, so an archive with one bad entry extracts nothing. On Linux and macOS a colon is an ordinary character of a name.
- **A file is published whole or not at all.** Each entry is staged beside its target and published through `AtomicFileWriter`, with the modification time of the entry.
- **The options pick and rename entries.** `Overwrite = false` keeps a file that is there, and `PathPrefixToTrim` and `ShouldExtract` choose the entries before the path check.
- **`ConfinedPathResolver` serves other formats too.** A host that unpacks another archive format resolves its entry paths with the same rule.

The [archive extraction guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ArchiveExtractionGuide.md) owns the confinement rules, the progress and the order of several archives.

## License

MIT © 2018-2026 Kewin Kupilas.
