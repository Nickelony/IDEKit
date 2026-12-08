# Archive extraction guide

`Nickelony.Toolkit.ArchiveExtraction` reads zip files in this version and writes their entries into a folder and never
outside it. It resolves every entry path before it writes anything, publishes each file whole or not at all, and reports
its progress. The package references only `Nickelony.Toolkit.AtomicFiles` and `Nickelony.Toolkit.LocalPaths`, so an
application that has no file operations and no editor can use it alone.

## Example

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

## Rules

- **Every path is resolved before anything is written.** `ConfinedPathResolver.Resolve` refuses an empty or blank name, a
  rooted path, on Windows a drive-relative path such as `C:rel` and a colon (an alternate data stream), a name that no path
  can hold (a character that a path cannot contain, and on Windows a segment that is a device name, in any folder of the
  path), and on every system a path that climbs out of the folder. It refuses each with an `InvalidDataException`, because
  an entry name is archive data and not an argument; then an archive with one bad entry extracts nothing, and the folder is
  not even created. On Linux and macOS a colon is an ordinary character of a name, and `a:b.txt` extracts as it is named.
  A device name on Windows is `CON`, `PRN`, `AUX`, `NUL`, `COM0` to `COM9`, `LPT0` to `LPT9`, their superscript forms,
  `CONIN$` or `CONOUT$`, in any case, with spaces after it or with any extension (`aux.txt`, `PRN.tar.gz`, `CON `);
  `CONSOLE.txt` and `COM10` are ordinary names.
  A host that unpacks another archive format resolves its entry paths with the same method.
- **A file is published whole or not at all.** Each entry is staged beside its target and published by
  `AtomicFileWriter.WriteStreamAsync`, with the modification time of the entry, so a cancellation or a full disk leaves the
  file that was there, or none. Files extracted before the failure stay. An I/O or access error that left the file
  as it was reaches the caller as it is. A write whose effect is not known, such as a replace that raised an error that
  does not say whether it took effect, or that failed for another reason, throws the `AtomicWriteException` of the
  atomic files package, which the extraction does not wrap. It carries the `Outcome`, the `DestinationPath` and the
  `StagedFilePath`, and it derives from `IOException`, so a caller that catches that type keeps working. A host that
  knows more, such as which program holds the file, filters on the `Outcome` and adds it.
- **`Overwrite = false` keeps a file that is there** and counts the entry as skipped, and `PathPrefixToTrim` and
  `ShouldExtract` pick and rename entries before the path check. An entry whose path is empty after the trim, such as
  the folder of the prefix, is skipped and counts as processed, not in `FilesSkipped`.
- **The progress is one report per entry.** `ArchiveExtractionProgress` carries the number processed, the total and the path of
  the entry, skipped entries included. `ArchiveExtractionResult` counts the files written and skipped and the folders
  created, which are the folders that did not exist before, for folder entries and for the parents of files, so a run
  into an existing tree counts none.
- **The format is zip in this version.** `ExtractArchivesAsync` opens its files as zip files and throws an
  `InvalidDataException` for a file that is not an archive of a format this version reads, so a later version can read more
  formats without changing what a zip does. A Unix symlink stored in a zip is written as a regular file that holds its
  target text in this version.
- **Later archives win.** `ExtractArchivesAsync` extracts in the order given, so an entry of a later file replaces one of an
  earlier file.
- **The work before the first await runs on the calling thread.** `ExtractArchivesAsync` opens the archives there, and
  the `ZipArchive` constructor reads the central directory of each zip file. Both methods plan every entry there,
  calling `ShouldExtract` for each, and create the destination folder there. After that only the copy of the entries
  is asynchronous, so a UI caller that opens large archives on a slow drive wraps the call in `Task.Run`.

The [atomic files guide](AtomicFilesGuide.md) owns the publication of a file, and the [local paths
guide](LocalPathsGuide.md) owns the containment test that `ConfinedPathResolver` uses.
