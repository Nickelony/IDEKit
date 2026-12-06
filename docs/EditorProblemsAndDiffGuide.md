# Problems, output links, diff and merge

This page owns the problem tracker of a workspace, the output links, and the diff and merge views; the [editor
guide](EditorGuide.md) owns the conventions that apply to them.

## Problems

`ProblemTracker` of `Nickelony.CodeKit.Editor.Problems` holds the problems of the documents of a workspace for
a problems panel. It groups them as its options say, counts them by severity, and cuts them by a filter. A
host sets the problems of one document as a language server publishes them, and reads `Groups`:

```csharp
var tracker = new ProblemTracker(new ProblemTrackerOptions { Grouping = [ProblemGroupKind.Source, ProblemGroupKind.Document] });

tracker.SetDocumentProblems(uri, [new ProblemEntry(uri, DiagnosticSeverity.Error, "Undefined name", range) { Source = "lua" }]);
tracker.SetFilter(new ProblemFilter { Text = "undefined" });

foreach (ProblemGroup source in tracker.Groups)
    Console.WriteLine($"{source.Label}: {source.Counts.Errors} errors in {source.Children.Count} files");
```

- **A problem carries the detail of its diagnostic.** `ProblemEntry.Tags`, `CodeLink` and `RelatedInformation`
  hold what `Diagnostic` holds, with each related place as a `ProblemRelatedInformation`. So a panel can
  strike a deprecated problem, link its code and list the places that explain it. The tracker neither groups
  nor filters by them.
- **A set replaces one document.** `SetDocumentProblems` replaces the problems of a document, and an empty
  list removes it. `RemoveDocumentProblems` and `Clear` drop problems as well. A problem is filed under the document
  that the call names, whatever its own `DocumentUri` says.
- **A batch replaces many documents at once.** `SetDocumentProblems(IReadOnlyDictionary<DocumentUri,
  IReadOnlyList<ProblemEntry>>)` replaces the problems of every listed document under one lock and raises `Changed`
  once, and an empty list removes that document. A workspace analysis that publishes many documents calls it, so a
  view lists the groups once and the host coalesces nothing.
- **A source set replaces one source.** `SetSourceProblems` replaces every problem that a tool reported, in
  whatever documents, and stamps each with the source name. A build that reports in many files therefore
  replaces its earlier report as a whole. An empty list removes the source.
- **The two kinds of set live side by side.** A build and a language server can both report on one document,
  because `SetDocumentProblems` replaces no problem of a source, and `SetSourceProblems` replaces no problem
  of a document. `RemoveDocumentProblems` leaves the problems of a source alone, and `Clear` drops them.
- **The tracker never merges a source problem with a document problem.** A build and an analysis that report one
  problem both hold it, so `Groups`, `TotalCounts` and `ShownCounts` count it twice. A host that wants one row merges
  before it sets, because which fields make two problems the same is the host's choice.
- **The identity policy tells documents apart.** `ProblemTrackerOptions.IdentityPolicy` is the
  `DocumentIdentityPolicy` of the host. So two spellings of one `file` URI share a document under the case
  rule of its volume, and a document group holds the problems of a document set and of a source set together.
- **Rows follow their text between two sets.** `HandleTextChanged` takes the text before the edits, the
  changes in the order they were made, and the text after them, and it moves the ranges of that document. The
  next set replaces what the server reports.
- **A problem's ends follow the edits.** A start moves right with text typed at it, and an end stays put, so
  typing at the edge of a problem does not grow it. An edit inside a problem stretches or shrinks it. An edit
  across an edge moves that edge to the front or the back of the replacement, and an edit that deletes all of
  its text leaves an empty range where the text was.
- **The groups nest as the options say.** `ProblemTrackerOptions.Grouping` lists each `ProblemGroupKind` at
  most once, outermost first, and it defaults to project, then document. A group holds its `Counts` and sorts by
  its label, ignoring case.
- **Only the last level holds problems.** That level holds `Entries`, ordered by severity, line and character,
  with a problem of no severity last. A problem with no source or no project falls under the group
  `(no source)` or `(no project)`.
- **A flat read ignores the filter.** `Entries` lists every problem in the order that `Groups` visits them, and
  `GetEntries(documentUri)` lists the problems of one document, a document set and the source sets together, under
  the identity policy, ordered by severity, line and character. Both are copies that a later change leaves as they
  were, so a host walks them without the recursive walk over the groups.
- **The filter cuts the groups and not the total.** `ProblemFilter.Severities` keeps the severities that it
  lists, and `Text` keeps the problems that hold it, ignoring case, in the message, code, source, project or
  file name. `ShownCounts` follows the filter and `TotalCounts` ignores it, so a header can say that three of
  twelve problems show. The filter equals another when its text and its `Severities` set, compared by
  reference, are the same, so `SetFilter` with an equal but new set raises `Changed`.
- **One event tells a view to list again.** `Changed` is raised on the thread that made a change, and a call
  that changes nothing, such as `Clear` on an empty tracker, raises nothing. The tracker is safe to call from
  any thread, and a `Groups` list stays as it was when a later change comes.

### Problems of a task

`SetTaskProblems` of `Nickelony.CodeKit.Editor.Tasks` files the problems that a task of the [tasks
guide](TasksGuide.md) found. Each set replaces the earlier problems of the task:

```csharp
using Nickelony.CodeKit.Editor.Tasks;

var runner = new TaskRunner();

await runner.RunAsync(
    new TaskRunRequest { Definition = compileTask, ProblemsPublished = problems => tracker.SetTaskProblems(problems) },
    cancellationToken);
```

- **The task name is the source.** The set calls `SetSourceProblems` with the name of the task, so a problem
  that the tool stops reporting disappears at the next run, and an empty set clears the task.
- **A line and a column become zero-based.** A tool prints them from 1, and a problem with no place starts at
  the top of its file. A problem with no end is an empty range at its start. An end column with no end line
  ends on the start line, and an end line with no end column ends at the start of that line.
- **A problem with no file lists under the task.** Its document is an `untitled` URI named for the task, so a
  message that is about the whole run still has a row.
- **The callback runs on a pool thread.** `ProblemsPublished` runs on a thread-pool thread that drains the
  task's output, one call at a time, and it returns promptly, because that thread also drains the pipe.
  `ProblemTracker` raises `Changed` on the thread that made the change, so a host that lists the groups in a
  UI posts the call to its UI thread.

## Output links

`OutputLinkScanner` of `Nickelony.CodeKit.Editor.Output` finds the links in a line of output text, such as a
build log or a console, and says where each one leads. A host scans a line when the pointer rests on it or
when the output arrives, and it turns a link into a navigation:

```csharp
var scanner = new OutputLinkScanner(new OutputLinkScannerOptions { Folders = [projectFolder] });

foreach (OutputLink link in scanner.Scan("src/Game.cs(12,5): error CS0103: The name 'x' does not exist"))
{
    if (link.Target is OutputFileTarget { Position: { } position } file)
    {
        // The host opens the document in an editor, then moves the caret to the place the output names.
        CodeEditor editor = host.OpenEditor(file.DocumentUri);
        editor.MoveCaret(position);
    }
}
```

- **A link is a range of the line and a target.** `OutputLink.Range` is a `TextRange` in UTF-16 code units of
  the scanned line, not of the whole output. The target is an `OutputFileTarget`, or an `OutputWebTarget` with an `http` or `https` address.
- **A file has a place when the output names one.** The scanner reads `File.cs(12,5)`, `File.cs(12)` and the
  range forms that MSBuild prints. It also reads a .NET stack frame such as `in /path/File.cs:line 12`, and
  `path:line` or `path:line:column` as a compiler, a linter or an interpreter prints it.
- **A path alone is a link in two cases.** The path is rooted, or it holds a folder separator and a file
  extension.
- **`OutputFileTarget.Position` is zero-based.** The tool printed it from one, and the position is `null` when
  the output names no line.
- **A path is a link only to a file that exists.** A rooted path is tried as written, and a relative one below
  each of `OutputLinkScannerOptions.Folders` in turn. A path with the `/_/` prefix, which a deterministic
  build gives the source root, counts as relative. `FileExists` replaces the disk test, so a host that scans
  every line of a long output keeps the file system out of it.
- **A link never overlaps another.** The web address wins over a path inside it, then the stack frame, the
  compiler message, the `path:line` form and the path alone. Punctuation that ends a sentence or closes a
  bracket after a web address or a path alone stays outside the link. Only a stack frame may name a path with
  a space in it.
- **A device path is no link, except an extended UNC path.** A device path (`\\.\`, `\\?\` or the NT spelling
  `\??\`) is never a link. `\\?\UNC\host\share` counts as a UNC path of its host. The rule reads the spelling
  of the output, so it holds on every platform.
- **A line that defeats the patterns keeps what was found.** A line over `MaxLineCharacters` has no links, and
  a pattern that exceeds its match timeout ends the scan with the links found before it. The scanner holds no
  state, so one instance serves every thread.

> [!WARNING]
> A network path is no link unless its host is allowed. Output can echo any path, and testing
> `\\host\share\File.cs` or `//host/share/File.cs` makes the machine contact that host. The contact can block
> for many seconds and can send the user's credentials to a host that the output chose. The scanner never
> passes such a path to `FileExists` unless `OutputLinkScannerOptions.AllowedUncHosts` names the host,
> compared without regard to case.

## Diff view

`DiffPanel` of `Nickelony.CodeKit.Editor.Wpf` and `Nickelony.CodeKit.Editor.Avalonia` shows two texts and the
difference that `Nickelony.Toolkit.TextDiff` computes, side by side or inline. The [text diff
guide](TextDiffGuide.md) describes the computation:

```csharp
var panel = new DiffPanel { OriginalText = savedText };
panel.ModifiedText = editedText; // the right editor, which the user edits

panel.GoToNextChange();
panel.Layout = DiffLayoutMode.Inline;
```

- **Two editors, one diff.** The original editor is read-only, and the modified editor is editable unless
  `IsModifiedReadOnly` is set. A change to either text computes the diff again after a short pause, and it
  raises `DiffUpdated`. `Refresh` computes it at once.
- **Lines and words are tinted.** `DiffHighlightRenderer` fills the changed lines of its text view and the
  changed words inside them. It paints a `DiffHighlightMap`, which the engine-free
  `Nickelony.CodeKit.Editor.Diff` namespace reads from a diff.
- **The tints are theme keys.** The fills are the keys of `EditorResourceKeys` that start with `DiffPanel`.
  The text view resolves them, so a switch of the theme variant repaints the tints, and a host overrides one
  key for every diff, merge and inline review.
- **A gutter offers one icon per hunk.** The `DiffHunkMargin` beside the modified editor reverts the hunk to
  the original lines. The margin beside the original editor stages it, which copies the modified lines into
  the original text. `RevertHunk` and `StageHunk` do the same from code. Each is one change of the document,
  so one undo step undoes it.
- **A hunk action during the pause only recomputes the diff.** A call to `RevertHunk` or `StageHunk` during
  the pause after an edit only computes the diff, because its hunk may describe older text, and returns `false`; a call
  that applied the hunk returns `true`. Both throw `ArgumentException` for a hunk that is not one of `Result.Hunks`, such
  as a hunk of an older diff or of another panel, because such a hunk can fall inside the texts and act on the wrong lines.
- **The names for assistive technology are labels.** The panel is named `Diff`, and each gutter `Diff hunks`, until a
  host assigns `Labels`, a `DiffPanelLabels` record with `AutomationName`, `StageMarginName` and `RevertMarginName`. The
  panel builds its gutters itself, so a host cannot name them any other way. A change applies at once, and a name that
  the host set on the panel itself outranks `AutomationName`.
- **A host can take over the icons.** `HunkActionRequested` is raised when the user clicks a hunk icon, before
  the panel stages or reverts the hunk. It carries the hunk and a `DiffHunkActionKind`. A handler that sets
  `Handled` performs the action itself, and the panel leaves its texts alone. The [undo, review and autosave
  guide](DocumentViewsHistoryGuide.md#reviewing-a-change) shows a change review that applies a hunk to a
  document this way.
- **`StageHunk` and `RevertHunk` raise no `HunkActionRequested`.** When `IsModifiedReadOnly` is set, a revert icon
  only raises the event, so the icon never rewrites text that the user cannot edit. A direct call of `RevertHunk`
  still reverts, because a call of the host is its own decision, as `StageHunk` writes the original text.
- **The editors scroll together.** A scroll of one editor moves the other to the line that faces its first
  visible line, by the line mapping of the diff. Lines that one side added do not push the other side out of
  step.
- **Inline layout is read-only.** `InlineDiffDocumentBuilder` builds the unified text, with the removed lines
  of each hunk above the added lines, and `InlineDiffLine` says which line of which text each row shows. The
  user edits in the side-by-side layout.
- **The panel configures its editors for the diff only.** `SyntaxHighlighting` sets the highlighting
  definition of `OriginalEditor`, `ModifiedEditor` and `InlineEditor` in one assignment. `ConfigureEditors`
  runs one action on each of them, for the font, the options, or a highlighting that is not a definition, such
  as a TextMate session.
- **The panel is a lookless control.** It creates its three editors itself, so a host configures them with no
  template. Its default template shows each editor in a content presenter named `PART_OriginalEditorHost`,
  `PART_ModifiedEditorHost` or `PART_InlineEditorHost`.
- **The panel's state and its look are separate.** `Layout` is the state, which a WPF template triggers on and
  an Avalonia theme selects as `:inline`. The background and the bar between the editors are the
  `DiffPanelBackground` and `DiffPanelSplitterBackground` keys, and the [theming guide](ThemingGuide.md) says
  how a host includes the theme and overrides a key.

The change markers of an ordinary editor are not part of the panel. `UnsavedChangesTracker` marks the lines
that differ from the saved text with the same line diff, and `ChangeMarkerMargin` draws them.

## Merge view

`MergePanel` of the same two packages merges two edits of one base text, the way the merge editor of Visual
Studio Code does. The incoming side and the current side sit above, the base joins them on request, and the
result sits below:

```csharp
var panel = new MergePanel { ShowBase = true };
panel.SetMerge(baseText, currentText, incomingText); // current is the text the user has, incoming is the text merged in

panel.ResolutionChanged += (_, e) => saveButton.IsEnabled = e.IsResolved;

panel.GoToNextConflict();
panel.ResolveAtCaret(MergeResolution.AcceptBoth);
string merged = panel.ResultText;
```

- **The result is an ordinary editor.** It starts with the merged text, and a conflict that has no decision
  shows the conflict markers of a text merge. `ResultText` is exactly what the editor shows, so a host that
  saves while conflicts remain saves a file with markers.
- **Four actions settle a conflict.** `Resolve` takes a `MergeResolution`: accept current, accept incoming,
  accept both (current first), or ignore, which writes the base lines. Each is one undo step of the result
  editor. `ResolveAtCaret` acts on the conflict that holds the caret of the result.
- **A gutter icon accepts one side.** A gutter icon beside a conflict in the incoming or current editor
  accepts that side. The panel is named `Merge`, and each gutter `Merge conflicts`, until a host assigns `Labels`, a
  `MergePanelLabels` record with `AutomationName`, `CurrentMarginName` and `IncomingMarginName`.
- **A manual edit marks the conflict edited.** `MergeSession` follows every change of the result text. A
  change that removes the conflict markers makes the state `Edited`, which counts as resolved. Text that keeps
  a marker line leaves the conflict open, or reopens it when it had a decision. A change or an undo that
  restores a rendering the panel knows restores that state, and a change outside every conflict settles
  nothing.
- **The host reads the state, not the editors.** `UnresolvedCount` and `IsResolved` describe the conflicts, on the
  session, the event data and the `MergeResult` alike, and `GetState` tells how one stands. `ResolutionChanged`
  carries the `MergeResult` with its decisions each time a state changes, and `ResultTextChanged` follows every
  change of the text.
- **Navigation skips settled conflicts.** `GoToNextConflict` and `GoToPreviousConflict` move the caret of the
  result to the next or previous conflict that has no decision. They wrap around the text, scroll the other
  editors to the same conflict, and return `false` once every conflict has a decision.
- **Tints match the diff view.** The current and incoming editors tint the lines and words that each side
  changed against the base, and every conflict is tinted by whether it has a decision. The conflict tints are
  the keys of `EditorResourceKeys` that start with `MergePanel`, and the tints of the sides are the keys of
  the diff view.
- **The same hooks as the diff view.** `SyntaxHighlighting` and `ConfigureEditors` reach every editor of the
  panel, and the titles above the editors are properties.
- **The panel is a lookless control.** Its default template shows each editor in a content presenter named
  `PART_IncomingEditorHost`, `PART_CurrentEditorHost`, `PART_BaseEditorHost` or `PART_ResultEditorHost`. The
  grid that holds the sides is `PART_Sides`, whose fifth column holds the base.
- **The panel's state and captions are bound.** `ShowBase` is the state, which a WPF template triggers on and
  an Avalonia theme selects as `:show-base`. The captions are properties that the template binds, and the
  background, the bars and the captions are keys of `EditorResourceKeys` that start with `MergePanel`.

The engine-free `MergeSession` in `Nickelony.CodeKit.Editor.Diff` holds the logic of the panel and has no
editor. A host with another control drives it the same way: it shows `InitialText`, applies the `DiffEdit`
that `Resolve` returns, and reports every other change to `HandleTextChanged`. The conflicts come from
`Nickelony.Toolkit.TextDiff`, as the [text diff guide](TextDiffGuide.md#merge-two-edits) describes.
