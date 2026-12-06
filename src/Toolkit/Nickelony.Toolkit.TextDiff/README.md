# Nickelony.Toolkit.TextDiff

**A text diff and merge** for any application: a line diff that stays linear in space and stops at a time budget, the changed
words inside the changed lines, hunks to stage or revert one by one, and a three-way merge with conflict decisions.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.TextDiff.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.TextDiff)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A file compare, a review of a change that someone else made, and the merge of two edits of one settings file
need the same four answers. They are which lines changed, which words inside them changed, how to undo one
change without the rest, and an answer in bounded time for any input. The package references nothing, so an
application with no editor can use it as it is, and the editor bindings of `Nickelony.CodeKit` build their
diff views on it.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.TextDiff --prerelease
```

```csharp
using Nickelony.Toolkit.TextDiff;

DiffResult diff = LineDiffer.Compare(savedText, editedText);

foreach (DiffHunk hunk in diff.Hunks)
    Console.WriteLine($"lines {hunk.Original.Start + 1}+{hunk.Original.Count} became {hunk.Modified.Start + 1}+{hunk.Modified.Count}");

// Undo the first change and keep the others.
string withoutFirst = diff.GetRevertEdit(diff.Hunks[0]).ApplyTo(editedText);
```

Merge two edits of one base text:

```csharp
MergeResult merge = ThreeWayMerger.Merge(baseText, currentText, incomingText);

if (merge.HasConflicts)
    merge = merge.DecideAll(MergeDecision.Current);

string merged = merge.GetText();
```

## Remarks

- **A budget bounds every search.** `DiffOptions.MaxComputationTime` is five seconds by default. A search that runs out
  keeps the lines it matched, reports the rest as changed and sets `DiffResult.HitTimeout`. A merge has the same budget
  for the diff of each side, which `MergeOptions.MaxComputationTime` changes, and sets `MergeResult.HitTimeout`.
- **Hunks are independent.** `GetRevertEdit` and `GetStageEdit` return an edit for one hunk, and the edits of several
  hunks apply from the last to the first.
- **Whitespace modes decide equality only.** A hunk keeps the exact lines, so a revert or a stage writes them as
  they are; a line the mode treats as equal is no hunk and keeps its own text. A last line without a
  terminator never equals a line with one.
- **The merge compares lines exactly.** A conflict without a decision renders as text-merge conflict markers.

The [text diff guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TextDiffGuide.md) covers the options, the
result and the merge in full.

## License

MIT © 2018-2026 Kewin Kupilas.
