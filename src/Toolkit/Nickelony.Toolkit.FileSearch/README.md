# Nickelony.Toolkit.FileSearch

**Find and replace in the files of a folder** for any application in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family. It runs a literal or regular-expression search with case and whole-word options, include and exclude globs, and the `.gitignore` files, skips binary and large files, reads the unsaved text of open documents in place of the disk, and streams its results with progress, a cap and cancellation.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.FileSearch.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.FileSearch)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The walk and the globs come from [`Nickelony.Toolkit.FileEnumeration`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.FileEnumeration/README.md), and the decoding of a file from `Nickelony.Toolkit.TextFiles`. The regular expression of a query comes from `Nickelony.Toolkit.FindPattern`, as the find bar of an editor does, so one query finds the same text in both. The package names no editor, so a host with one connects the replacement to its editing path.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.FileSearch --prerelease
```

```csharp
using Nickelony.Toolkit.FileSearch;

var query = new FileSearchQuery("TODO") { MatchWholeWord = true, IncludeGlobs = ["*.cs"], ExcludeGlobs = ["bin", "obj", ".git"] };

FileSearchHandle search = FileSearchOperations.StartSearch(@"C:\Projects\Tomb", query, cancellationToken: token);

// The loop runs on the context that awaits it, so a UI thread receives each file there, in the order of the walk.
await foreach (FileSearchFileMatch file in search.Files)
{
    foreach (FileSearchMatch match in file.Matches)
        Console.WriteLine($"{file.FilePath}:{match.Line + 1}:{match.Character + 1}  {match.Preview}");
}

FileSearchResult summary = await search.Completion;

Console.WriteLine($"{summary.Progress.Matches} matches in {summary.Progress.MatchedFiles} files{(summary.Truncated ? " (truncated)" : "")}");
```

A replacement plans its edits against the text the host will change, so the host applies them through its own path:

```csharp
foreach (FileSearchEdit edit in FileSearchOperations.PlanReplacement(text, query, replacement: "NOTE"))
    Console.WriteLine($"{edit.Line}:{edit.Character} to {edit.EndLine}:{edit.EndCharacter} becomes '{edit.NewText}'");
```

Pass `preserveCase: true` and each replacement takes the case shape of its match, as the preserve-case switch of a find bar does (`ReplacementCase` of `Nickelony.Toolkit.FindPattern` holds the rule).

A host that searches text it already holds, such as the open documents or the selection of one, lists the matches of one text with the positions and previews of a search:

```csharp
IReadOnlyList<FileSearchMatch> matches = FileSearchOperations.FindMatches(text, query);
```

## Remarks

- **Open documents.** `FileSearchOptions.GetUnsavedText` answers with the text of an open document, so the search reads what the user sees and not the file.
- **Skipped files.** A file larger than `MaxFileBytes`, an unreadable file, a file with a zero byte within the [`MaxBinaryProbeBytes`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.TextFiles/TextFileCodec.cs) of `TextFileCodec` and no UTF-16 mark, and a file that no candidate encoding decodes are counted in `FilesSkipped`.
- **Timed-out files.** A file in which a match attempt exceeds its time limit of two seconds is counted in `FilesTimedOut`, which tells a host that the pattern is too slow. `Truncated` does not cover such a file, so a host that replaces in every file checks `FilesTimedOut` as well.
- **Progress.** `FileSearchHandle.Progress` holds the totals so far, and a host reads it whenever it shows them.
- **Limits.** The search stops at `MaxMatches` or `MaxMatchedFiles` and sets `Truncated`; a match found before the stop stays streamed. `FindMatches` returns at most `MaxMatches` matches, so a list whose count equals the limit may be cut.
- **Positions.** A line and a character are zero-based, and a character counts UTF-16 code units, which the edits of a language server use too.
- **Cancellation.** A canceled token ends the search: the enumeration of `Files` and `Completion` throw an `OperationCanceledException`, and the files already streamed stay streamed.

## License

MIT © 2018-2026 Kewin Kupilas.
