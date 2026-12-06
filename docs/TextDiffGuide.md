# Text diff guide

`Nickelony.Toolkit.TextDiff` compares two texts line by line, finds the changed words inside the changed lines, hands
back hunks that a host stages or reverts one at a time, and merges two edits of one base text. It references nothing
and names no editor, so an application that compares two files, reviews a change or merges a settings file can use it
alone. The text model, the document views and the diff views of the editor bindings build on its one search.

```csharp
using Nickelony.Toolkit.TextDiff;

DiffResult diff = LineDiffer.Compare(savedText, editedText);

foreach (DiffHunk hunk in diff.Hunks)
{
    // hunk.Original and hunk.Modified are zero-based line runs; hunk.InlineChanges are the changed words.
}

string reverted = diff.GetRevertEdit(diff.Hunks[0]).ApplyTo(editedText); // the first change undone, the rest kept
```

## Compare two texts

`LineDiffer.Compare` takes two strings, or two line lists, and an optional `DiffOptions`. The string overloads split
at LF, CRLF and lone CR and keep each terminator on its line, so the lines concatenate to the text and every offset the
result reports is an offset into that text. Empty text is one empty line, as an editor counts it.

| Option | Effect |
| --- | --- |
| `Comparison` | `LineComparisonMode` decides which lines are equal: exactly, ignoring the line terminator, the trailing whitespace, the surrounding whitespace or all whitespace. The hunks still carry the exact lines. A later release can add a mode, and the existing values keep their meaning. |
| `MaxComputationTime` | The time budget of the search, five seconds by default; `Timeout.InfiniteTimeSpan` sets none. |
| `ComputeInlineChanges` | Whether a hunk that replaces lines with lines lists the changed words, on by default. |
| `InlineMode` | An `InlineDiffMode`: `Word` compares words, runs of whitespace and single punctuation characters, and `Character` compares single characters. A later release can add a mode, and the existing values keep their meaning. |
| `DetectMovedBlocks` | Whether the result lists the blocks of lines that moved, off by default. |

## Read the result

- **`Hunks`** lists the runs of changed lines in text order. A `LineSpan` is a zero-based start and a count, and an
  insertion has an empty `Original` while a deletion has an empty `Modified`. Two hunks never touch.
- **`InlineChanges`** of a hunk lists `InlineChange` pairs of `CharacterSpan`, the replaced and the replacing
  characters, as offsets into the whole text of each side. A run may cross a line terminator, and a hunk too large
  for the inline search carries none.
- **`MovedBlocks`** lists a `MovedBlock` for each block of at least three lines and fifteen non-whitespace
  characters that one hunk removes and another adds. The hunks still report the removal and the addition, so a view
  may draw the move on top.
- **`FindNextHunkIndex`, `FindPreviousHunkIndex` and `FindHunkIndexAtModifiedLine`** step through the hunks from a
  line, and **`MapOriginalLineToModified` and `MapModifiedLineToOriginal`** find the line that faces another, which is
  what two views need to scroll together.

## Stage and revert hunks

`GetRevertEdit` returns a `DiffEdit` for the modified text that gives the lines of one hunk their original text back,
and `GetStageEdit` returns one for the original text that accepts the modified lines of the hunk. `DiffEdit.ApplyTo`
applies an edit to a string. An edit fits the texts that were compared, so compare again after each edit, or apply the
edits of several hunks from the last to the first.

## The time budget

The search is the linear-space refinement of the Myers algorithm over interned lines. It trims the equal start and end
first, then splits the rest around a middle snake, so memory stays proportional to the changed middle. When the budget
runs out, the search keeps the lines it has matched and reports the rest as changed, `DiffResult.HitTimeout` is
`true`, and the hunks are a correct but coarser diff: a hunk may cover lines or words that did not change, and
applying the edits of every hunk still reproduces each text. The inline search shares the same deadline.

## Merge two edits

`ThreeWayMerger.Merge` takes the common base and two edits, named current and incoming, and returns a `MergeResult`.

- **Segments.** `Segments` lists every run in text order as a `MergeSegment` with a `MergeSegmentKind`: unchanged,
  changed by one side, changed alike by both, or a `Conflict`. A conflict is a region that both sides changed to
  different lines. Changes of the two sides conflict when they share a base line or insert at the same point, so
  edits of adjacent lines merge, where a text merge such as Git's reports a conflict.
- **Decisions.** `Decide` and `DecideAll` return a new result in which a `MergeDecision` settles a conflict, and
  `Undecide` returns one in which the conflict is open again. Its `MergeDecisionKind` says which lines it takes: the current
  lines, the incoming lines, both (current first), or lines the user wrote with `MergeDecision.Edit`. Both enums can
  grow, so a host that switches over one keeps a default branch.
- **Text.** `GetText` and `GetLines` render the merge, and `GetSegmentLines` renders one segment, which tells a
  host where a segment sits in the merged text. A conflict without a decision renders as the `<<<<<<<`, `=======`
  and `>>>>>>>` markers of a text merge, with the line terminator of the text.

The merge compares lines exactly, because a merged text keeps the whitespace of each side.

The diff of each side against the base has a time budget of five seconds, so a merge can run for up to ten. A host that
cannot wait that long passes a `MergeOptions` with a shorter `MaxComputationTime`, which must be positive, or
`Timeout.InfiniteTimeSpan` for no limit:

```csharp
var options = new MergeOptions { MaxComputationTime = TimeSpan.FromSeconds(1) };
MergeResult merge = ThreeWayMerger.Merge(baseText, currentText, incomingText, options);
```

A side that runs out of time can turn a change into a larger conflict, and `MergeResult.HitTimeout` says so.
`MergeOptions` is not a `DiffOptions`, because a merge ignores the comparison mode and the inline settings.

## Remarks

- **Lines are compared as supplied.** A line list that drops the terminators sees a CRLF-to-LF change as no change, and
  `GetRevertEdit` of such a list cannot reproduce the terminators, so keep them on the lines when the edits matter.
- **A whitespace mode keeps the last line apart.** A line without a terminator, which only the last line of a text
  can be, never equals a line with one in any `LineComparisonMode`, so staging or reverting a hunk never joins two
  lines. Stage or revert every hunk and the two texts are equal under the mode, and identical in `Exact`.
- **Many longest common subsequences exist.** The one the search picks can place a hunk at either end of a run of
  repeated lines, and a diff against a different base may place it differently.
- **`DiffHunk` compares its inline list by reference**, as a record compares any collection member.
