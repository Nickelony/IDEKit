# Editor usage editing behaviors

This page of the [editor usage guide](EditorUsageGuide.md) owns the behaviors that the user triggers while
editing: indentation, line commands, line terminators, pasted blocks, wheel zoom, and the save pass.

## Indentation

`PolicyIndentationStrategy` bridges an `IIndentationPolicy` of `Editor` onto the engine's indentation strategy:

```csharp
editor.TextArea.IndentationStrategy = new PolicyIndentationStrategy(editor.Options, myPolicy);
```

The policy answers each new line with an `EnterAction`, which is relative to the line above:

```csharp
public EnterAction GetEnterAction(in IndentationRequest request) =>
	request.PreviousLineText.TrimEnd().EndsWith('{') ? EnterAction.Indent : EnterAction.None;
```

`ApplyDetectedIndentation` guesses what the document indents with and sets the options of the editor to it, and the
conversions change the text and the options together:

```csharp
IndentationDetection detection = codeEditor.ApplyDetectedIndentation(defaultInsertSpaces: true, defaultSize: 4);

IndentationConversionPlan plan = codeEditor.ConvertIndentationToTabs();
```

- `ConvertIndentationToSpaces` and `ConvertIndentationToTabs` read the tab size from `CodeEditor.IndentationSize`, and
  `ResizeIndentation` takes the current and the new size. Each one sets `InsertSpaces` to match the text,
  even when no line changes, and `ResizeIndentation` also sets `IndentationSize` to the new size. Each returns the
  `IndentationConversionPlan` that it applied, and `plan.Edits.Count` is the number of lines that changed.
- A conversion replaces only the leading whitespace of the lines that change, as one batch in one undo step, so
  the scroll position stays and the engine's anchors keep the caret and the selection, a rectangle included, on
  their text.
- A caret or a selection end inside a replaced indentation keeps its visual column by default
  (`IndentationCaretMode.VisualColumn`), clamped to the new width. A column that falls inside a tab puts the position
  before that tab, and a rectangular selection stays as the anchors leave it. Pass
  `caretMode: IndentationCaretMode.Anchored` to `ConvertIndentationToSpaces` or `ConvertIndentationToTabs` to let the
  engine's anchors place the position at an end of the new indentation instead.
- The options are not part of the undo step, so an undo restores the text and keeps the options.
- A conversion that changes nothing leaves the document, the undo stack and the selection untouched, and returns a
  plan without edits.
- `ApplyDetectedIndentation` copies the lines that the detector reads and no more, and returns what the text showed, so a
  host can show a detected value differently from a default.
- An optional `ITextEditTarget` routes the batch through a host-owned target that holds the same content as the
  editor.

The text inside a multi-line string must keep its tabs and spaces. Pass the lines to leave alone, which the grammar of
a TextMate session names, and read the plan to see what the conversion did:

```csharp
IReadOnlySet<int>? lines = session.GetLineNumbersInsideStrings();

IndentationConversionPlan plan = codeEditor.ConvertIndentationToTabs(
	new IndentationConversionOptions { LiteralLineNumbers = lines ?? new HashSet<int>() });
```

- `GetLineNumbersInsideStrings` returns `null` until the tokenizer has read every line, and after the session is
  disposed. A host converts later, or after the user waits. The numbers are one-based, and the lines are those
  that begin inside a string.
- The plan's `KeptLineCount` tells how many lines kept their whitespace, for a status message.
- A language whose blocks are its indentation sets `BlockWords` to the words that open a block. A conversion that could
  change a block then changes nothing, not even the options of the editor, and the plan's `BlockAtRiskLineNumber` names
  the line.
- The options are optional (`null` means `IndentationConversionOptions.Default`, which converts every line and checks no
  block), and each conversion takes the caret mode and an optional `ITextEditTarget`, which routes the batch. `ResizeIndentation`
  takes the options after the two sizes. A host that applies the edits itself plans with `IndentationConversionPlanner`,
  whose plans all take the options.

`IndentationGuideRenderer` draws a dim vertical line at each indentation level of the visible lines:

```csharp
var guides = new IndentationGuideRenderer(editor.TextArea);
```

- The renderer adds itself to the background renderers of the text view in its constructor and removes itself in
  `Dispose`, as `BracketPairColorizer` and `CharacterMarkRenderer` do, so a host that adds it as well draws the guides
  twice. The host disposes the renderer when it drops the editor, which detaches it. A renderer without a `Dispose`, such as
  `DiagnosticsRenderer`, is added by its host or factory.
- A guide sits at each indentation level that a line's leading whitespace reaches, so a tab advances to the
  next level. `Options.IndentationSize` sets the columns of one level.
- A renderer made with a text area marks the guide of the caret's scope with `ActivePen`: the block that the caret
  line opens when the next line goes deeper, or else the block the line sits in. The mark spans the lines around the
  caret that stay deeper than that guide, and the view redraws when the caret changes line. A renderer made without
  a text area marks nothing. `Dispose` removes the renderer from the background renderers and stops the redraws.
- A whitespace-only line takes its guides from the content lines nearest to it. When those lines reach the
  same level, it takes that level's guides. When they differ, it takes one guide for each whole level that the
  shallower line reaches, plus one for the level beneath them. A long run of blank lines can leave its middle
  lines without guides, because the search for content lines is bounded.
- The pens are the keys `IndentationGuideRendererBrush` and `IndentationGuideRendererThickness`, and the keys that end in
  `Active` for the active guide. A pen assigned to `Pen` or `ActivePen` outranks them, and the assignment redraws
  the background layer.
- The guides draw in the background layer, so the text and the selection cover them.

## Line commands

`ApplyLineEdit` duplicates, moves, joins, deletes, starts, sorts, reverses, deduplicates or trims the lines of the editor's
selection, deletes to the end of a line, converts case, or swaps characters and words:

```csharp
codeEditor.ApplyLineEdit(LineEditKind.MoveLinesDown);
```

- The command is one undo step, and it returns `false`, with the document and the undo stack untouched, when it
  changes nothing, for example a move above the first line.
- A collapsed fold of the editor's `FoldingManager` counts as one line, so a move steps over it and a delete takes
  it whole.
- The caret and the selection come back as the `LineEditPlanner` places them, as the [indentation and line
  commands](EditorIndentationGuide.md#line-commands) page describes, and the view scrolls to the caret. Bind
  the commands to keys through the host's key bindings; the samples use Alt+Up and Alt+Down to move,
  Shift+Alt+Up and Shift+Alt+Down to duplicate, Ctrl+J to join and Ctrl+Shift+K to delete.
- An optional `ITextEditTarget` routes the edit through a host-owned target that holds the same content as the editor
  and applies the edit before it returns.
- `LineEditKind.InsertLineBelow` and `LineEditKind.InsertLineAbove` start a line and put the caret on it.
  Through `ApplyLineEdit`, they take the indentation from the `IIndentationPolicy` passed as
  `indentationPolicy`, with the editor's indentation settings as the unit. Without a policy, the new line
  copies the indentation of the line beside it. The samples bind Ctrl+Enter and Ctrl+Shift+Enter.
- `DeleteToLineEnd` removes the text from the caret to the end of the line, or the line break at the end of a line,
  and `ToggleCase` turns the selected text, or the word at the caret, into upper case, or into lower case when it is
  upper case already. The samples bind Ctrl+Shift+Delete and Ctrl+Shift+U, and cut the text to the clipboard first.
- The transforms run the same way. `SortLinesAscending`, `SortLinesDescending`, `ReverseLines`, `RemoveDuplicateLines`
  and `TrimTrailingWhitespace` act on the lines the selection touches. `ConvertToTitleCase`, `ConvertToCamelCase`,
  `ConvertToSnakeCase` and `ConvertToKebabCase` act on the selected text, or on the word at the caret. `TransposeCharacters`
  and `TransposeWords` act from the caret. The samples list them in the Transform menu.
- `LineEditKind` can grow, so a host `switch` over it keeps a default branch, and a new command arrives as a new
  member:

```csharp
string Describe(LineEditKind kind) => kind switch
{
    LineEditKind.DuplicateLinesUp or LineEditKind.DuplicateLinesDown => "Duplicate",
    LineEditKind.MoveLinesUp or LineEditKind.MoveLinesDown => "Move",
    LineEditKind.JoinLines => "Join",
    LineEditKind.DeleteLines => "Delete",
    _ => kind.ToString(),
};
```

## Line terminators

`ConvertLineTerminators` gives every line terminator of the document one terminator:

```csharp
codeEditor.ConvertLineTerminators(LineTerminator.Lf);
```

- It replaces only the terminators, as one batch in one undo step, so the scroll position stays and the engine's
  anchors keep the caret and the selection, a rectangle included, on their text.
- A caret at the end of a line stays there, and a caret at the start of the next line stays on it.
- A conversion that changes nothing leaves the document, the undo stack and the selection untouched, and returns
  `false`. A value that is not a defined `LineTerminator` throws an `ArgumentOutOfRangeException`.
- The engine inserts the terminator of the caret's line when the user presses Enter, or of the line before it on the
  last line, so a converted document gets the new style for its new lines.
- A document without any line terminator has nothing to convert, so the engine inserts `Environment.NewLine` for its
  first new line, whichever style the host recorded for it. `UseLineTerminator` chooses that style instead:

  ```csharp
  using IDisposable choice = codeEditor.UseLineTerminator(LineTerminator.Lf);
  ```

  The Enter key and a paste that bring line breaks into a text with no terminator then insert the chosen style, and
  the replacement runs inside the undo step of the input. The choice lasts as long as the editor, until the handle is
  disposed or another call for the editor replaces it, and it leaves a text that has a terminator alone.
- The conversion changes the text only. A host with a document view, which the [document views
  guide](DocumentViewsGuide.md#an-editor-view) covers, needs no other call, because the view publishes the
  style of the text it holds; `GetDisplayName` of `LineTerminatorStyle` gives the label for a status bar, and
  `ToTerminator` of a recorded style gives the `LineTerminator` to convert to.
- An optional `ITextEditTarget` routes the batch through a host-owned target that holds the same content as the
  editor.

## Pasted blocks

`PasteReindentSession` moves a block of lines that is pasted into an editor to the indentation of the place it was
pasted at. Create it with the policy that the editor's indentation strategy uses:

```csharp
using var reindent = new PasteReindentSession(editor, policy);
```

- The re-indentation runs right after the paste of the engine, inside its undo step, so one undo takes back
  both. The [editor indentation guide](EditorIndentationGuide.md#indentation) states the rules of the target
  indentation.
- The engines raise no event with the range that a paste inserted. The handler therefore re-indents only when the
  last change of the document inserted the text of the paste, and leaves a paste that the engine turned into other
  text as it is.
- `IsEnabled` turns the re-indentation off and on, and `IndentationPolicy` takes the policy of another language. A
  policy that answers `LeaveUnchanged` for the line keeps the paste.
- A host with its own paste command inserts the text and then calls `codeEditor.ReindentPastedText(range, policy)`,
  which takes the range that the paste inserted and is one edit batch.

## Wheel zoom

`WheelZoomSession`, in the `Zoom` namespace of each editor binding, changes the font size of an editor with the
mouse wheel while Ctrl is held, and the editor does not scroll:

```csharp
using var zoom = new WheelZoomSession(editor, new WheelZoomOptions { MaxFontSize = 40.0 });

zoom.FontSizeChanged += (_, _) => settings.FontSize = editor.FontSize;
```

- One notch changes the size by `FontSizeStep` within the bounds of the options, and a trackpad adds its small steps
  up to whole notches.
- The handler listens before the editor does, and a host that keeps several editors at one size follows
  `FontSizeChanged`, which the session raises after a turn of the wheel and after `ZoomBy`, `ZoomIn` or `ZoomOut`.
  `ZoomBy` applies a wheel delta that a host with its own gesture produced, in the units of the engine: 120 for a
  notch in WPF and 1 in Avalonia. A host command or key calls `ZoomIn` or `ZoomOut`, which moves one step of the
  options whatever the engine, leaves the rest of an unfinished trackpad notch alone, and returns whether the size
  changed.
- `IsEnabled` turns the wheel zoom off and on without losing the session. While it is `false`, a turn of the
  wheel stays unhandled, so the editor scrolls, and `ZoomBy`, `ZoomIn` and `ZoomOut` still zoom. After `Dispose`
  they zoom no more.
- The samples also bind Ctrl+=, Ctrl+- and Ctrl+0 to zoom in, zoom out and reset, and they take the sizes from
  `WheelZoomOptions.Zoom` and not from the session, because they zoom every editor from the size of the active one.

## Save pass

`ApplySavePass` brings the document to the form a save should write, as one undo step. Call it right before the
host reads the text to save:

```csharp
EditorConfigSettings settings = EditorConfigReader.Read(path);

codeEditor.ApplySavePass(
    new SavePassOptions
    {
        InsertFinalNewline = settings.InsertFinalNewline ?? false,
        TrimTrailingWhitespace = settings.TrimTrailingWhitespace ?? hostTrimSetting,
        LineTerminator = settings.EndOfLine,
    }
);
```

- The options mirror the `.editorconfig` settings of `Nickelony.Toolkit.EditorConfig`, and both use the
  `LineTerminator` of `Nickelony.Toolkit.TextFiles`, so `settings.EndOfLine` goes in as it is. A host without
  `.editorconfig` fills the options from its own settings.
- The call returns `false`, with the document and the undo stack untouched, when the text already has the form.
- The caret and the selection stay on their text, also when the final newline lands behind the caret, and a line
  that holds the caret or an end of the selection keeps its trailing whitespace.
- `LiteralLineNumbers` is the set of one-based lines that begin inside a literal, the one that
  `IndentationConversionOptions.LiteralLineNumbers` takes, so a host passes one set to both. The trim keeps the line before
  each entry, which ends inside the literal, so the lines of a multi-line string keep their whitespace and the closing line
  is trimmed. `ExtraCaretOffsets` lists the offsets of the carets that other views of the same document hold, and the trim
  keeps their lines too.
- The [editor guide](EditorGuide.md#save-pass) states the rules of the three changes.
