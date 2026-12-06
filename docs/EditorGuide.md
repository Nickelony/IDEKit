# Editor guide

`Nickelony.CodeKit.Editor` holds the editor-neutral engines that bindings and hosts call, over the text model
of `Nickelony.CodeKit.Text`, whose conventions the [Text guide](TextGuide.md) owns. The types of every other
area document themselves.

This guide owns the conventions of those engines, comment and string scanning, auto-closing, brackets,
character marks, the language configuration, the save pass, the editor context and the trade-offs the package
accepts deliberately. The three pages below own the rest:

- [Editor indentation](EditorIndentationGuide.md) owns the indentation of a text and the line commands.
- [Editor navigation](EditorNavigationGuide.md) owns find and replace, the overview ruler and minimap, the
  wheel zoom, bookmarks and navigation history.
- [Editor problems and diff](EditorProblemsAndDiffGuide.md) owns the problem tracker of a workspace, the
  output links, and the diff and merge views.

## Editor conventions

- **Indentation, trailing-whitespace trimming, and line-comment toggling recognize spaces and tabs only**, so
  any other Unicode whitespace is content. Comment scanning, auto-closing, and range anchoring follow
  `char.IsWhiteSpace`.
- **"Delimiter"** names comment delimiters only; CR, LF, and CRLF are line terminators.
- **A `null` line is blank for `CommentOperations.IsBlankOrStartsWithLineComment`**, and every other content
  argument of the package throws `ArgumentNullException`.
- **A no-op returns the original instance** for the transform helpers (`CommentOperations` string overloads,
  `WhitespaceOperations`, `TrimTrailingWhitespaceFormatter`), so a caller detects a no-op by reference.

## Comment and string scanning

`Editor.Scanning` finds comments, string literals and statement-continuation markers in text, and
`Editor.Comments` plans line-comment edits on top of it. The scanning helpers are dependency-free
approximations, not a parser. Each `StringLiteralStyles` flag models one quote shape and documents the
dialects it approximates, so a host that already has a tokenizer or grammar should use it for full-fidelity
scanning. The styles combine as flags on `CommentSyntax.StringLiteralStyles`.

A `CommentSyntax` carries the line delimiter, an optional block pair, and the string-literal styles. A block
pair recognizes block comments alongside line comments, so a block opener inside a `//` comment does not start
one. `BlockCommentSyntax.AllowNesting` models nested comments:

```csharp
var cStyle = new CommentSyntax("//", new BlockCommentSyntax("/*", "*/"),
    StringLiteralStyles.DoubleQuoted | StringLiteralStyles.TripleDoubleQuoted);

var luaStyle = new CommentSyntax("--", new BlockCommentSyntax("--[[", "]]", allowNesting: true),
    StringLiteralStyles.LongBracketQuoted);
```

A `null`, empty, or whitespace-only line delimiter disables line-comment awareness, and a `null` block pair
disables block-comment awareness. A language with no block comments takes the shorter constructor,
`new CommentSyntax("//", StringLiteralStyles.DoubleQuoted)`, which passes no block pair. An unclosed comment
extends to the end of the text, and delimiters are fixed strings, so parameterized long-bracket forms such as
Lua's `--[==[` are not modeled.

String-aware scanning ignores delimiters inside multi-line strings, so a `//` inside a raw string is not a
comment:

```csharp
int start = CommentOperations.FindComment(
    "string s = \"\"\"\n// not a comment\n\"\"\";", cStyle)?.Range.Offset ?? -1;   // -1
```

`CommentOperations` offers one-shot helpers (`FindComment`, `RemoveComments`, `MaskComments`, `GetCodeRange`,
`GetCodeEnd`) and `EnumerateComments`, which returns a `CommentSpanEnumerator`, a `ref struct` over every
comment span in one forward pass. A `ref struct` cannot cross an `await` boundary or be stored in a field, so
keep its lifetime local to a synchronous method. Prefer the one-shot helpers unless iterating the spans in
order is needed.

A `CommentSpan` reports its `Kind`, which is a `CommentKind` of `Line` or `Block`, and the offset of its
delimiter, `DelimiterStart`. A line comment's `CommentSpan` starts at the whitespace before its delimiter on
the same line, and a block comment's span runs from its opener through its closer, or to the end of the text
when it is unclosed. When only whitespace precedes a line comment on its line, the span also absorbs the one
line terminator before that line, and a CRLF counts as one terminator. The span ends before the comment's own
terminator, and it never starts before the previous comment's end.

Removal and masking differ at a line terminator because of that rule. Removal drops the whole span, so a
comment-only line vanishes together with the terminator before it. A comment-only first line, which has no
terminator before it, leaves an empty first line. Masking keeps CR and LF, so a masked comment-only line stays
a blank line of its own instead of merging with the line above.

### Statement-continuation markers

`ContinuationMarkerProbe.EndsWithContinuationMarker` reports whether the code on a line ends with a
continuation marker, which is a single character or a multi-character sequence. It strips a trailing line or
block comment that the language's `CommentSyntax` declares first, so a marker followed by a comment still
counts and a marker inside a comment does not:

```csharp
bool continues = ContinuationMarkerProbe.EndsWithContinuationMarker(
    "total = 1 + 2 + ...",
    new CommentSyntax("%", StringLiteralStyles.None),
    "...");   // true
```

The single-character overload takes the marker as a `char`, such as PowerShell's trailing backtick. The
sequence overload's `markerMustBePrecededByWhitespace` models Visual Basic, where an identifier may itself end
with the marker character:

```csharp
bool ps = ContinuationMarkerProbe.EndsWithContinuationMarker(
    "Get-ChildItem `",
    new CommentSyntax("#", StringLiteralStyles.None),
    '`');   // true

var vb = new CommentSyntax("'", StringLiteralStyles.None);
bool vbc = ContinuationMarkerProbe.EndsWithContinuationMarker(
    "Dim total As Integer = 1 + _", vb, "_", markerMustBePrecededByWhitespace: true);   // true
bool vbi = ContinuationMarkerProbe.EndsWithContinuationMarker(
    "Dim foo_", vb, "_", markerMustBePrecededByWhitespace: true);   // false
```

## Comment commands

`LineCommentPlanner` and `BlockCommentPlanner` plan the comment commands, and `CommentContinuationPolicy`
decides the indentation of the line that Enter adds, over the [comment syntax](#comment-and-string-scanning)
of a language. `LineCommentPlanner.TryPlan` takes a `LineCommentRequest` and returns a
`LineCommentEdit`. `BlockCommentPlanner.TryPlan` takes a `BlockCommentRequest` and returns a
`BlockCommentPlan`. Both return `false` for a transformation that would leave the text as it is.
`LineCommentService.ApplyEdit` and `BlockCommentService.ApplyEdit` plan over a snapshot of an editor and apply the
plan through one path, and both return `true` when the text changed, or `false` with the document and its undo stack
untouched.

- **A line comment can align.** With `LineCommentRequest.Placement` set to
  `LineCommentPlacementMode.AtMinimumIndentation`, every delimiter goes after the leading run of spaces and
  tabs that all the non-blank selected lines share, as in VS Code, so the delimiters line up. A blank line
  stays as it is, unless every selected line is blank. Then each one gets the delimiter.
- **The default places each delimiter by its own line.** Its mode, `AtLineIndentation`, puts each delimiter
  after the indentation of its own line. `LineCommentSpacingStyle` says whether a space follows the delimiter.
- **A block comment toggles around the selection.** `BlockCommentPlanner.TryPlan` wraps the selection in the
  delimiters with one space inside each, or removes them when the selection is a block comment or sits inside
  one. A caret with no selection removes the comment it is in, or inserts an empty one with the caret in its
  middle.
- **A language with no block comment falls back to line comments.** The planner then toggles the selected
  lines with aligned delimiters, and a syntax with no comment at all plans nothing.
- **Enter continues a comment.** `CommentContinuationPolicy` wraps an `IIndentationPolicy`. It gives the new
  line the text that continues the comment above it, as `EnterAction.AppendText`, ahead of the policy it
  wraps.
- **A line comment continues only when it stands alone.** It continues with its own marker, and a marker with
  no text after it ends the comment. A comment that trails code does not continue.
- **A block comment continues with a star.** A block comment in the `/*` and `*/` style continues with a star
  on each line, until the line that closes it. A line that starts with a star continues only when
  `IndentationRequest.Snapshot` shows the comment open at the start of the line, so `* factor;` in a wrapped
  expression stays code. `PolicyIndentationStrategy` supplies the snapshot.

## Auto-closing

`AutoClosingPlanner` is the stateless half of auto-closing. It reads a snapshot, the caret offset, the typed
text and an `AutoClosingOptions`, and returns the action for the editor binding to apply. The binding owns
input handling, the read-only policy, document edits, and the tracking of text it inserted. The gates that
decide between insert, skip, and wrap are documented on `AutoClosingOptions` and `AutoClosingPair`. Those
flags, such as `SuppressAfterWordCharacter` and `CheckUnmatchedClosingText`, are the whole resolution policy.
No policy interface replaces them until a second host needs rules the flags cannot express.

- **Pair order decides.** The pairs are tried in the order of `AutoClosingOptions.Pairs`, and the first pair
  that resolves wins, so each opening token should appear once.
- **`TrackedOnly` needs a tracker.** The default `TrackedOnly` mode skips existing closing text, and
  `TryPlanPairDeletion` removes a pair, only when the request's `IsTrackedClosingText` callback reports the
  text at the caret as inserted by the binding. A caller that resolves without that callback gets neither, so
  it selects `Always` or `Never` explicitly.
- **A host that knows its scopes keeps a pair out of strings and comments.**
  `AutoClosingOptions.GetScopeAt` classifies the insertion point at an offset of the request's snapshot as
  `StringLiteral`, `Comment` or plain code (`None`), and the planner calls it with an offset clamped to the
  snapshot. A pair whose `NotIn` names that kind inserts no closing text there. A skip over a
  typed closing text and the wrap of a selection ignore the scope. `IsWrappingSelection` and
  `IsTrackedClosingText` are init-only properties of the request, beside the positional snapshot, caret, input and
  options.
- **A scope also steers the lookahead.** With a classification, the scan for an unmatched closing text counts
  only the text that has the scope of the caret. So a closer inside a string or a comment does not suppress an
  insert in code. A character after the caret that starts or ends a string or a comment counts as a boundary,
  as whitespace does.
- **`AutoClosingScopeProbe` classifies from a comment syntax.** On each question it scans the snapshot from
  its start through the end of the line that holds the point. The cost therefore grows with the caret's
  position and not with the size of the document. A host creates one probe for each snapshot, or answers from
  its tokens when it has a tokenizer. A host that has only a comment syntax passes
  `AutoClosingScopeProbe.CreateClassifier(syntax)` as `GetScopeAt`, which keeps one probe while the snapshot is the
  same reference and is safe to call from any thread.
- **An insertion point is in a string or a comment by position.** Inside a string it lies after the opening
  quote and before the closing one. Inside a comment it lies after the delimiter, up to the end of the line
  for a line comment, and before the closer for a block comment.

## Brackets

`BracketOperations.Scan` finds the round, square and curly brackets of a text in one pass and pairs them. Each
`BracketToken` carries its offset, its nesting depth and the offset of its partner.

- **A string or a comment holds no brackets.** The scan reads the text through the `CommentSyntax` it is
  given, and a `default` syntax skips nothing.
- **Every kind of bracket nests with the others.** The depth counts all the brackets around one, and a bracket
  and its partner share a depth.
- **A bracket can lack a partner.** A closer with no opener of its kind above it is unmatched. An opener that
  nothing closes is unmatched, and a closer that reaches past an opener of another kind leaves that opener
  unmatched. An unmatched bracket has a `PartnerOffset` of `-1`.
- **A caret touches the bracket after it, or else the one before it.** `FindAtCaret` follows that rule, except
  that an unmatched bracket after the caret gives way to a matched one before it. `FindFirstAtOrAfter` finds
  the first bracket of a line by a binary search, so a colorizer visits only the brackets of the line it
  paints.
- **The caret can jump to the partner.** `CodeEditorBracketExtensions.MoveToMatchingBracket` moves the caret
  to the partner, on the same side of it as the caret was of the bracket it touched, so a second call goes
  back. A caret that touches no bracket, or one without a partner, stays.

## Character marks

`CharacterMarkOperations.Scan` finds the characters that make source read differently from how it compiles,
and it returns each as a `CharacterMark` with its offset, the character and its `CharacterMarkKind`.

- **Each kind has an option of its own.** `CharacterMarkOptions` turns a kind on or off, and the scan returns
  only the kinds that are on. So a kind that a later release adds reaches no host that did not turn it on.
- **A byte order mark at the start of the text is the file signature.** The scan leaves it unmarked and marks
  one anywhere else, including the start of a later line.
- **Comments and strings can be left out.** `MarkInComments` and `MarkInStrings` read the `CommentSyntax` the
  scan is given. A `default` syntax has no comments or strings, so the scan leaves nothing out.
- **A mark names its character.** `CodePoint` is the Unicode notation, such as `U+202E`. `Name` is the Unicode
  name, and `Label` is the short name that a renderer draws in the character's place. `Description` joins the
  code point and the name for a hover.
- **A renderer finds a mark by offset.** `FindFirstAtOrAfter` and `FindAt` search the list by bisection, so a
  renderer visits only the marks of the lines it paints.

## Language configuration

`LanguageConfigurationParser.Parse` reads the `language-configuration.json` format of Visual Studio Code into
a `LanguageConfiguration`. So the comments, brackets, pairs, indentation rules, folding markers and words of a
language come from a file that a language extension already ships. Each member feeds the feature that has it:

```csharp
LanguageConfiguration lua = LanguageConfigurationParser.Parse(File.ReadAllText("language-configuration.json"));

CommentSyntax comments = lua.Comments;                      // the comment commands, the scope of auto-closing
AutoClosingOptions pairs = lua.CreateAutoClosingOptions();  // the auto-closing service
IIndentationPolicy indentation = lua.CreateIndentationPolicy();  // the indentation strategy of a binding
```

- **A pattern is a .NET pattern with a timeout.** A pattern is a string or an object with `pattern` and
  `flags`, and the flags `i`, `m` and `s` become the matching options. A pattern that runs past its timeout
  does not match, because these patterns run on the thread of the editor.
- **A failure names the member.** `Parse` throws `FormatException` for text that is no JSON, a member of the
  wrong shape, or a pattern that .NET rejects, and the message names the member. A member that the editor has
  no feature for, such as `colorizedBracketPairs`, is ignored.
- **A file that a user edits is read with `Read`.** `LanguageConfigurationParser.Read` returns a
  `LanguageConfigurationReadResult`: the `Configuration`, or a `LanguageReadIssue` whose `Member` names the member
  that is wrong (`(document)` for text that is no JSON) and whose `Exception` carries the exception that the reader caught,
  as the `ColorThemeReader` of the theming guide does. `Parse` is the throwing form of `Read`.
- **The on-enter rules decide before the indentation rules.** The policy tries `onEnterRules` in order, and it
  takes the first rule whose patterns all match. `beforeText` reads the text before the caret, and `afterText`
  reads the text after it. `previousLineText` reads the line above the line that the break splits, which needs
  `IndentationRequest.Snapshot`.
- **Otherwise, the indentation rules decide.** `increaseIndentPattern` and `indentNextLinePattern` read the
  line above, and `decreaseIndentPattern` reads the new line. A line that opens a block next to a line that
  closes one gets `IndentOutdent`. A line that matches `indentNextLinePattern` indents only the line after it,
  and the line after that keeps the indentation of the line before it. The `removeText` member has no
  counterpart in `EnterAction`.
- **A host can build the rules in code.** `IndentationRules` is a `LanguageIndentationRules`, each entry of
  `OnEnterRules` is a `LanguageOnEnterRule`, and `Folding` is a `LanguageFoldingRules`. The folding rules hold
  the `MarkerStart` and `MarkerEnd` patterns of a region and the `OffSide` flag. A language with no file
  declares them in a `with` expression on `LanguageConfiguration.Default`.
- **The pairs keep their scope.** `notIn` becomes `AutoClosingPair.NotIn`, so a quote typed in a comment
  closes nothing. `autoClosingPairs` falls back to `brackets` as the format says, and `surroundingPairs` sets
  `AutoClosingPair.WrapSelection`. A pair that only `surroundingPairs` lists has no place in
  `AutoClosingPairs`, because a pair there also closes.
- **The string literals come from the quote pairs.** A pair whose two tokens are one quote names a string
  style. The `stringLiterals` member, which Visual Studio Code ignores, names the styles outright, such as
  `longBracket` for Lua.
- **`Brackets` holds the pairs of one character.** A multi-character bracket such as `begin` and `end` has no
  place there, because bracket matching works on characters, so the reader skips it.

### Languages by file name

`LanguageManifestParser.Parse` reads the `package.json` of a Visual Studio Code extension, or any object that
holds its `languages` and `grammars` arrays, into one `LanguageDefinition` per language. A definition holds
the extensions, the exact file names, the first-line pattern, and the absolute paths of the configuration and
the grammar. `LanguageCatalog` finds the language of a file among the definitions that a host gives it. A host
adds a language by dropping its files in a folder that the host reads:

```csharp
IReadOnlyList<LanguageDefinition> languages = LanguageManifestParser.Parse(File.ReadAllText(manifestPath), Path.GetDirectoryName(manifestPath)!);
var catalog = new LanguageCatalog(languages);

LanguageDefinition? language = catalog.FindByPath("scripts/sample.lua");
LanguageConfiguration configuration = LanguageConfigurationParser.Parse(File.ReadAllText(language!.ConfigurationPath!));
```

- **An exact file name wins, then the longest extension, then the first line.** `.d.ts` beats `.ts`. The
  first-line pattern serves a file with no extension, such as a script that starts with a shebang, and the
  name and the extension ignore case.
- **A definition listed later wins.** Two definitions that claim one extension leave the file to the later
  one, as an extension that is installed later does in Visual Studio Code.
- **The manifest reader opens no file.** The host reads the configuration with `LanguageConfigurationParser`,
  and it reads the grammar with the [TextMate guide](TextMateGuide.md#grammars-from-files).
- **A manifest that a user adds is read with `Read`.** `LanguageManifestParser.Read` returns a
  `LanguageManifestReadResult`: the `Definitions`, or the `LanguageReadIssue` that stopped the read, which names the
  member and carries the caught exception. `Parse` is the throwing form of `Read`.

## Save pass

`SavePassPlanner.Plan` plans what a save changes in a text, over a snapshot, and returns one batch of edits:

- **The final line terminator ends a non-empty text.** It takes the style of `SavePassOptions.LineTerminator`,
  otherwise the last terminator of the text, otherwise `SavePassRequest.FallbackLineTerminator`, otherwise
  `Environment.NewLine`. An empty text stays empty, and a blank last line gets none, because the terminator
  before it already ends the text.
- **The trim removes spaces and tabs only**, as the [editor conventions](#editor-conventions) say. It spares
  every line that holds a caret of `SavePassRequest.CaretOffsets`, because a user who stopped there is still
  typing, and a trim would remove the whitespace under the caret. It also spares the lines of
  `SavePassOptions.ExtraCaretOffsets`, for a document that other views hold carets in, and the lines of
  `SavePassOptions.LiteralLineNumbers`, whose trailing whitespace is part of a literal such as a multi-line string.
  The extra carets are offsets of the text before the pass, clamped like the request's. `LiteralLineNumbers` holds the
  one-based numbers of the lines that begin inside a literal, as a grammar reports them and as
  `IndentationConversionOptions.LiteralLineNumbers` takes them, and the trim spares the line before each entry, because
  that line ends inside the literal: the line that opens the string keeps its whitespace and the line that closes it is
  trimmed. The set is empty for none.
- **The line terminators convert as `LineTerminatorPlanner` converts them**, with one edit per terminator of
  another style. The planner takes a `LineTerminator`, which holds only the three terminators, and it rejects a value
  outside them.
- **The three changes are one batch.** A line that needs more than one change gets one edit, so the edits
  never overlap, and a binding applies the pass as one undo step.
- **The pass reads no `.editorconfig`.** `SavePassOptions` mirrors its `insert_final_newline`,
  `trim_trailing_whitespace` and `end_of_line` settings. A host that reads them copies the ones that are set.

## Editor context

`EditorContextService` reads what an agent or a tool may know of the editor: the active document with its
caret, its selection and the lines on screen, and the open documents with their unsaved state and diagnostics.
The result is an `EditorContextSnapshot` of plain records, so it carries no transport and no agent type.

```csharp
using var context = new EditorContextService(dispatcher, diagnostics);
using var document = new EditorContextDocument(editor.GetCodeEditor(), uri, isActive: () => true, languageId: "lua");

context.SetDocuments([document]);

EditorContextSnapshot snapshot = context.Capture();
```

- **The host hands over the documents.** `SetDocuments` replaces the set whenever a tab opens, closes or takes
  the focus. `EditorContextDocument` reads one `CodeEditor`. A host with a document that has no editor
  implements `IEditorContextDocument` itself, and it returns an `EditorViewSnapshot` from `CaptureView`.
  The host owns the documents: the service only stops watching a document it drops or when it is disposed, and it
  never disposes one, so the caller disposes each `EditorContextDocument` it created. A document built without
  `isDirty` reports unsaved changes as `false`, which a snapshot reads as saved.
- **A renamed document keeps its context document.** The constructor that takes a `DocumentUri` fixes it. The one that
  takes a `Func<DocumentUri>` reads it on each get of `DocumentUri`, as the service polls `isActive` and `isDirty`, so a
  host that renames or saves a document under another name needs no dispose and rebuild.
- **The host decides what is exposed.** `EditorContextOptions` can leave out the selected text, the open
  documents or the diagnostics. It bounds the selected text and the diagnostics of each document, and it hides
  a document with `IsDocumentExposed`. A hidden document appears nowhere and is never the active one.
- **Positions are zero-based.** Lines and characters count UTF-16 code units, the end of a range is exclusive,
  and the visible lines are `null` until the editor has been laid out.
- **The diagnostics are the ones the editor shows.** `ContextDiagnosticsSource` of
  `Nickelony.CodeKit.LanguageFeatures.Controllers` reads the controller of each document. So a diagnostic sits
  where an edit moved its text, and one whose text an edit removed is left out.
- **The change notice fires once the context is quiet.** `Changed` runs on the dispatcher thread after a
  caret, selection, scroll, text, diagnostics or document-set change has been quiet for
  `EditorContextOptions.DebounceDelay`.
- **A capture is for one request.** `Capture` copies the text of the active document and, when diagnostics are
  collected, the text of every exposed open document, and builds a line map for each, so call it per request and not
  on each `Changed`. `IncludeDiagnostics = false`, or a service with no diagnostics source, is the cheap mode. After
  `Dispose` the service ignores later calls and `Capture` returns an empty snapshot.

The commands that serve a snapshot to an agent are in `Nickelony.CodeKit.Editor.Commands`, which the [agent
tools guide](CommandsAgentToolsGuide.md#the-editor-commands) describes.

## Deliberate trade-offs

**Tab columns are UTF-16 based.** `WhitespaceOperations` computes a tab stop from UTF-16 code units, so text
with wide or zero-width characters is approximated. Use host font metrics when a display-accurate column is
required.

### Bookmark files

- **`BookmarkSidecarStore` saves are atomic.** `AtomicFileWriter` of `Nickelony.Toolkit.AtomicFiles` stages
  the numbers in a temporary file beside the sidecar and replaces the sidecar. A failed write, a crash or a
  power loss leaves the old numbers or the complete new ones.
- **A sidecar save flushes to the device.** The writer flushes the staged file before the replace, so each
  save costs a device flush.
- **A sidecar replace carries part of the old file over.** The replace of an existing sidecar keeps its
  attributes and access control entries on Windows when the file system can merge them, and otherwise saves
  the content without them. It keeps the permission bits on a Unix-like system, and ownership and extended
  attributes are not carried across. [The atomic files
  guide](AtomicFilesGuide.md#the-replacement-is-a-new-file) owns the rule.
- **A blocked save fails after retries.** A save blocked by another process that holds the destination open
  without sharing is reported as a failed operation after a bounded number of retries.
- **A sidecar rename is one step.** It moves the sidecar onto the new name in one step on one volume, so a
  crash leaves the numbers under one name and never under both. Between volumes it writes the new sidecar and
  then deletes the old one. If that delete fails, the rename reports `false` with both sidecars in place.
- **A bookmark key rename is one publish.** `BookmarkWorkspaceStore` moves the key in one publish of its file.

### Concurrent saves

- **Concurrent access to one sidecar is not coordinated.** A reader of a concurrently saved sidecar observes
  the old or the new contents, and two processes that save one sidecar are not coordinated.
- **`BookmarkWorkspaceStore` publishes its state file the same way.** The saves of one process take turns,
  whichever store they go through. A save by another process that changed the file before the publish starts
  again from the new file, up to a bound. A save by another process during the publish itself is lost.
- **An unreadable bookmark file stays as it is.** An older host therefore never overwrites what a newer one
  stored. The [editor navigation guide](EditorNavigationGuide.md#bookmarks) names the failures.

### Asynchronous saves

- **The asynchronous members move the I/O off the calling thread.** `IBookmarkStore.TrySaveAsync`, `LoadAsync`
  and `TryRenameAsync` have default implementations that run the synchronous member on the thread pool, so an
  existing store needs no change. A store with asynchronous I/O of its own overrides them. `LoadAsync` answers
  a `BookmarkLoadResult` in place of the `out` parameter.
- **`BookmarkTracker.SaveToAsync` keeps the order of the saves.** It reads the numbers when it is called and
  sends them to the store after the earlier saves, so the saves land in the order of the calls. A failed or
  canceled save does not stop the next one.
- **`BookmarkTracker.RestoreFromAsync` drops a load that ends on another document.** `RestoreFromAsync`
  applies the numbers on the calling thread, and it drops them when the editor shows another document by the
  time the load ends. A host that renames a document waits for its pending saves first, because a save that is
  still in flight stores under the old name.
