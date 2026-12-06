# Text guide

`Nickelony.CodeKit.Text` is the editor-neutral text model that the other `CodeKit` packages and `Nickelony.Lsp.Provider` build on, and it references
only the [text diff](TextDiffGuide.md) leaf, which `TextIncrementalEditCalculator` compares lines with, and the
`Nickelony.Toolkit.TextFiles` leaf, which owns the line-terminator rules that the line maps apply. This guide
covers the conventions that model follows, the choice between the line-shaped inputs, the text-edit kernel,
diagnostic anchoring, and the trade-offs the package accepts deliberately. The types of every other area document
themselves.

## Text conventions

### Positions, lines and text

- **Offsets** are zero-based UTF-16 code-unit indexes, so a surrogate pair counts as two units.
- **Line numbers** are one-based on `ITextLine`, and `TextLineMap` and `DiagnosticAnchorResolver` use zero-based
  line indexes.
- **The whole text of a snapshot** is `snapshot.GetText()`, the extension of `ITextSnapshotExtensions` that calls
  `GetText(0, snapshot.TextLength)`. It is not a member of the interface, so `StringTextSnapshot` keeps returning its
  backing string for the whole range.
- **Line lengths and end offsets** exclude the terminator. LF, CRLF, and lone CR terminate a line, and CRLF counts
  as one terminator.
- **A `TextRange` answers its boundary questions with four members**, so a host picks the rule by name. `Contains(offset)`
  is half-open (`Offset` is in, `EndOffset` is out, and an empty range holds nothing), `Touches(offset)` is the closed
  rule of a caret, `Contains(range)` asks whether a range encloses another, and `OverlapsWith(range)` asks for a
  shared character. `IntersectsWith(range)` is the closed rule for two ranges, in which touching ranges meet.
- **Blank lines** are empty or hold only spaces and tabs. A `null` line text counts as blank where a member accepts
  it.
- **Parameter names** follow one vocabulary: a raw text operand is `text`, a line's content is `lineText`, and a whole
  document passed to a formatter is `content`.
- **A `null` content argument** is empty for `StringTextSnapshot`, `TextLineSplitter.Split`,
  `TextLineSplitter.SplitIncludingTerminators`, `TextLineMap.Build`, `TextIncrementalEditCalculator.Compute` and
  `ComputeHunkEdits`. `TextTruncator.Truncate` and `OptionalTextNormalizer.Normalize` return `null` for it, and other
  content arguments throw `ArgumentNullException`.

### Terminators, truncation and names

- **A text's line terminator style** comes from `LineTerminatorDetector` of `Nickelony.Toolkit.TextFiles`. It reports
  `Mixed` for a text with more than one terminator and `None` for one with none.
- **`GetDisplayName`** names a style for a status bar, and for `None` it names the platform's terminator, which the
  editor engines insert for the first new line.
- **A line terminator plan** comes from `LineTerminatorPlanner`, which returns one edit per terminator of another style
  without copying the snapshot, so a binding applies a conversion as one batch. It takes a `LineTerminator`, which names
  one of `CrLf`, `Lf` and `Cr`, so a detected style goes through `ToTerminator` first, and a value outside the three
  throws `ArgumentOutOfRangeException`.
- **`LineTerminatorNormalizer`** returns the original instance when the text has no carriage return, so a caller
  detects a no-op by reference.
- **`TextTruncator.Truncate`** cuts text for a log line and appends `[cut: N characters]`, where N is the length of
  the whole text. The cut never splits a surrogate pair, and a `null` bound keeps the whole text.
- **Identifier names** follow one vocabulary: "identifier" names the feature area, "token" names a resolved range
  (`IdentifierOperations.FindTokenRange`), and "word" names the caret-adjacent text that is being typed
  (`IdentifierOperations.GetWordEndingAt`).
- **Payload record structs** (queries, requests, contexts, results) carry `null` text members on a `default`
  instance despite the annotations, so build them through their initializers or factories.

### Out-of-range and invalid input

The package picks the policy per type, so a host selects the type whose policy matches its risk:

| Type | Policy |
|---|---|
| `StringTextSnapshot`, `TextRange` | Throws `ArgumentOutOfRangeException` |
| `TextLineMap` | Clamps line indexes and characters |
| `TextPosition`, `TextPositionRange` | Deliberately lenient; endpoints clamp when converted to offsets, and a reversed range fails |

`TextRange.GetText(string)` names `text` and parenthesizes the offending range component, so a stale range is
easy to identify.

## Choosing a line-shaped input

Pick the entry point by what the caller needs:

| Shape | Use when | Policy |
|---|---|---|
| `StringTextSnapshot` | Line metadata (`Lines`, `ITextLine`) is read repeatedly | Out-of-range coordinates throw; the line table is built on first line access |
| `TextLineMap` | Coordinates may be stale or from a different revision | Out-of-range line indexes and characters clamp |
| `TextLineSplitter.Split` | A plain `string[]` is enough | No metadata; one string per line |

`TextLineReader` reads the lines of a `ReadOnlySpan<char>` without allocating: `Read()` moves to the next line, and
`Content`, `Terminator` and `StartOffset` hold the line it moved to, as a `Utf8JsonReader` holds its token. It keeps each
line's content and its terminator apart, and it always reads a final line, so an empty text is one empty line. A
`ref struct` cannot cross an `await` boundary or be stored in a field, so keep its lifetime local to a
synchronous method.

## Text edits

An edit has one shape per stage, and each type's summary states its stage. `TextIncrementalEdit` is both the diff
that `TextIncrementalEditCalculator` computes and the batch input of `TextEditKernel`. It is a value type because
a document change and a completion commit each build one on the typing path, and a `default` instance carries
`null` text, which the kernel reports as a preparation issue instead of throwing.

`TextEditOperation` is the validated unit that a prepared batch holds. `TextEditRequest` of `Nickelony.CodeKit.Editor`
is the command an editor binding applies to its document, and `LineCommentEdit` of `Nickelony.CodeKit.Editor` is the
line-comment planner's output. The language-feature `TextEdit` replaces a line and character range, and
`CompletionTextEdit` carries a completion item's insert and optional replace ranges.

`PreparedTextEdits` takes operations ordered from highest to lowest source offset and validates them once at
construction, so a target applies the list in order without sorting.

`TextEditKernel.Prepare` resolves the caller's edits against the document and reports the invalid edits and
conflicts it finds as `TextEditPreparationIssue` values on the returned `TextEditPreparationResult`. Each issue names
its rule as a `TextEditPreparationIssueKind` and the index of the edit it concerns.
`TextEditKernel.PrepareSkippingInvalidEntries` is the lenient form: it skips each invalid edit and each edit that
conflicts with an earlier accepted one. It returns a `LenientTextEditPreparation` that holds the accepted `Edits` and
one skipped issue per skipped edit, so a caller applies the valid edits of a batch and reports the rest.

`TextIncrementalEditCalculator.ComputeHunkEdits` returns one edit per changed line, or per changed
run of lines that adds or removes lines, instead of one edit over the whole region, so an editor that applies
the edits as one batch keeps every position outside them on its text.

- The changed region is the whole lines around the range of `Compute`, and a change inside one line is that single
  edit.
- A region with as many lines on both sides pairs its lines in order and gets one edit for each pair that differs,
  which keeps the cost linear for a change that rewrites lines in place, such as a conversion of the terminators
  or of the indentation.
- A region with another number of lines is compared line by line without the terminators, and each run of lines
  that differs gets one edit, or one edit per pair when both sides of the run have as many lines.
- Each edit is trimmed to the characters that differ, and a range never splits a CRLF or a surrogate pair.
- The comparison is the time-bounded search of [`LineDiffer`](TextDiffGuide.md), and a region of more than `MaxDiffLines` lines on
  either side is not compared at all: the result is the single range of `Compute`.

`MapOffset` maps an offset from the prepared content to the text after the batch. An offset that coincides with an
insertion stays before the inserted text, so an insertion at the end of the text leaves the old end offset before it.

## Converting from the models of Roslyn and the Language Server Protocol

A host that holds positions, ranges and edits in another model converts them through a static helper of the model's own
package, so the text types keep their members.

| Model | Helper | Package |
| --- | --- | --- |
| LSP position | `ProtocolPositionConversion` | `Nickelony.Lsp.Provider` |
| LSP range | `ProtocolRangeConversion` | `Nickelony.Lsp.Provider` |
| LSP text edit | `ProtocolEditConversion` | `Nickelony.Lsp.Provider` |
| Roslyn span, change, line position and line position span | `RoslynTextConversion` | `Nickelony.CodeKit.Text.Roslyn` |

- **An LSP value converts to `TextPosition`, `TextPositionRange`, `TextRange`, `TextEdit` or `TextIncrementalEdit`, and back.**
  The `Try...` members reject a negative coordinate, a reversed range, and an edit without a range or text, so a malformed
  payload never becomes an edit.
- **The LSP offset members clamp to the document.** They take the `TextLineMap` of the document, and a stale range is
  clamped to it.
- **A Roslyn span and change convert to `TextRange` and `TextIncrementalEdit` without the text.**
- **A Roslyn line position converts through the `SourceText` it was counted in, because Roslyn ends a line at U+0085,
  U+2028 and U+2029 too.** Its line numbers differ from a `TextLineMap` built in the standard mode wherever one of them
  occurs.
- **A Roslyn line position past the last line, or with a character past the end of its line, throws
  `ArgumentOutOfRangeException`.** The direction toward Roslyn clamps to the text.
- **A character is one UTF-16 code unit in each of these models,** so no conversion changes a column.

## Diagnostic anchoring

`DiagnosticAnchorResolver` turns the position range of a diagnostic into an offset range that selects text, and it
falls back to an anchor only when the range maps to zero length or is reversed. The anchor is the word at the
start position, then the start line's non-whitespace content, then one character at the start position, so a
whitespace-only start line anchors one whitespace character. When the start line is empty, the resolver instead
searches forward for the first line with non-whitespace content, then backward for the last non-whitespace
character of a preceding line.

## Deliberate trade-offs

- **`StringTextSnapshot` builds its line table on first line access** and caches it, so repeated `Lines` reads
  allocate nothing, but a very large document pays that build cost on its first line read; use the
  metadata-light `TextLineMap` when the richer line model is not needed.
- **Line comparison follows the caller's splitter.** `LineDiffer` compares the lines the caller has already split.
  Lines from `TextLineSplitter.Split` drop their terminators, so a CRLF-to-LF-only change reports no difference;
  `TextLineSplitter.SplitIncludingTerminators` keeps them, so the same change reports every line whose terminator
  changed.
