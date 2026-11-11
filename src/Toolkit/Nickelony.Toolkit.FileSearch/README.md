# Nickelony.Toolkit.FileSearch

**Find and replace in the files of a folder** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: a literal or regular-expression search with case and whole-word options, include and exclude globs and the `.gitignore` files, which skips binary and large files, reads the unsaved text of open documents in place of the disk, and streams its results with progress, a cap and cancellation.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.FileSearch.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.FileSearch)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The walk and the globs come from [`Nickelony.Toolkit.FileEnumeration`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.FileEnumeration/README.md), and the decoding of a file from `Nickelony.Toolkit.TextFiles`. The package names no editor, so a host with one connects the replacement to its editing path.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.FileSearch --prerelease
```

```csharp
using Nickelony.Toolkit.FileSearch;

var query = new FileSearchQuery("TODO") { MatchWholeWord = true, IncludeGlobs = ["*.cs"], ExcludeGlobs = ["bin", "obj", ".git"] };

// A Progress<T> created on the UI thread delivers each report there.
var results = new Progress<FileSearchFileResult>(file =>
{
    foreach (FileSearchMatch match in file.Matches)
        Console.WriteLine($"{file.Path}:{match.Line + 1}:{match.Character + 1}  {match.Preview}");
});

FileSearchResult summary = await FileSearchOperations.SearchAsync(@"C:\Projects\Tomb", query, results, cancellationToken: token);

Console.WriteLine($"{summary.Progress.Matches} matches in {summary.Progress.MatchedFiles} files{(summary.Truncated ? " (truncated)" : "")}");
```

A replacement plans its edits against the text the host will change, so the host applies them through its own path:

```csharp
foreach (FileSearchEdit edit in FileSearchOperations.PlanReplacement(text, query, replacement: "NOTE"))
    Console.WriteLine($"{edit.Line}:{edit.Character} to {edit.EndLine}:{edit.EndCharacter} becomes '{edit.NewText}'");
```

## Remarks

- **Open documents.** `FileSearchOptions.UnsavedText` answers with the text of an open document, so the search reads what the user sees and not the file.
- **Skipped files.** A file larger than `MaxFileBytes`, a file with a zero byte in its first 8,000 bytes and no UTF-16 mark, and a file that no candidate encoding decodes are counted in `FilesSkipped`.
- **Limits.** The search stops at `MaxMatches` or `MaxMatchedFiles` and sets `Truncated`; a match found before the stop stays streamed.
- **Positions.** A line and a character are zero-based, and a character counts UTF-16 code units, which the edits of a language server use too.
- **Cancellation.** A canceled token ends the search with an `OperationCanceledException`; the files already streamed stay streamed.

## License

MIT © 2026 Kewin Kupilas.
