# Editor guide

`Nickelony.CodeKit.Editor` holds the editor-neutral engines that bindings and hosts call, over the text model of
`Nickelony.CodeKit.Text`, whose conventions the [Text guide](TextGuide.md) owns. This guide covers the conventions
of those engines, comment and string scanning, the behavior rules of auto-closing, find and replace,
indentation, the language configuration, bookmarks, navigation history, problems, output links and the diff view,
and the trade-offs the package accepts deliberately. The types of every other area document themselves.

## Editor conventions

- **Indentation, trailing-whitespace trimming, and line-comment toggling recognize spaces and tabs only**, so any
  other Unicode whitespace is content; comment scanning, auto-closing, and range anchoring follow
  `char.IsWhiteSpace`.
- **"Delimiter"** names comment delimiters only; CR, LF, and CRLF are line terminators.
- **A `null` line** is blank for `CommentOperations.IsBlankOrStartsWithLineComment`; every other content argument
  of the package throws `ArgumentNullException`.
- **A no-op returns the original instance** for the transform helpers (`CommentOperations` string overloads,
  `WhitespaceOperations`, `TrimTrailingWhitespaceFormatter`), so a caller detects a no-op by reference.

## Comment and string scanning

`Editor.Scanning` finds comments, string literals and statement-continuation markers in text, and `Editor.Comments`
plans line-comment edits on top of it. The scanning helpers are dependency-free approximations, not a parser:
each `StringLiteralStyles` flag models one quote shape and documents the dialects it approximates, so a host that
already has a tokenizer or grammar should use it for full-fidelity scanning. The styles combine as flags on
`CommentSyntax.StringStyle`.

A `CommentSyntax` carries the line delimiter, an optional block pair, and the string-literal styles. A block
pair recognizes block comments alongside line comments, so a block opener inside a `//` comment does not start
one, and `BlockCommentSyntax.AllowNesting` models nested comments:

```csharp
var cStyle = new CommentSyntax("//", new BlockCommentSyntax("/*", "*/"),
    StringLiteralStyles.DoubleQuoted | StringLiteralStyles.TripleDoubleQuoted);

var luaStyle = new CommentSyntax("--", new BlockCommentSyntax("--[[", "]]", allowNesting: true),
    StringLiteralStyles.LongBracketQuoted);
```

A `null`, empty, or whitespace-only line delimiter disables line-comment awareness, and a `null` block pair
disables block-comment awareness. An unclosed comment extends to the end of the text, and delimiters are fixed
strings, so parameterized long-bracket forms such as Lua's `--[==[` are not modeled.

String-aware scanning ignores delimiters inside multi-line strings, so a `//` inside a raw string is not a
comment:

```csharp
int start = CommentOperations.FindComment(
    "string s = \"\"\"\n// not a comment\n\"\"\";", cStyle)?.Range.Offset ?? -1;   // -1
```

`CommentOperations` offers one-shot helpers (`FindComment`, `RemoveComments`, `MaskComments`, `GetCodeRange`,
`GetCodeEnd`) and `EnumerateComments`, which returns a `CommentSpanEnumerator`, a `ref struct` over every comment span in one
forward pass. A `ref struct` cannot cross an `await` boundary or be stored in a field, so keep its lifetime
local to a synchronous method, and prefer the one-shot helpers unless iterating the spans in order is needed.

A `CommentSpan` reports its `CommentKind`, `Line` or `Block`, and the offset of its delimiter. A line comment's
`CommentSpan` starts at the whitespace before its delimiter on the same line. When only
whitespace precedes the comment on its line, the span also absorbs the one line terminator before that line,
and a CRLF counts as one terminator. The span ends before the comment's own terminator, and it never starts
before the previous comment's end. A block comment's span runs from its opener through its closer, or to the
end of the text when it is unclosed.

Removal and masking differ at a line terminator because of that rule. Removal drops the whole span, so a
comment-only line vanishes together with the terminator before it, and a comment-only first line, which has no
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
    new CommentSyntax("%", null, StringLiteralStyles.None),
    "...");   // true
```

The single-character overload takes the marker as a `char` (PowerShell's trailing backtick); the sequence
overload's `markerMustBePrecededByWhitespace` models Visual Basic, where an identifier may itself end with the
marker character:

```csharp
bool ps = ContinuationMarkerProbe.EndsWithContinuationMarker(
    "Get-ChildItem `",
    new CommentSyntax("#", null, StringLiteralStyles.None),
    '`');   // true

var vb = new CommentSyntax("'", null, StringLiteralStyles.None);
bool vbc = ContinuationMarkerProbe.EndsWithContinuationMarker(
    "Dim total As Integer = 1 + _", vb, "_", markerMustBePrecededByWhitespace: true);   // true
bool vbi = ContinuationMarkerProbe.EndsWithContinuationMarker(
    "Dim foo_", vb, "_", markerMustBePrecededByWhitespace: true);   // false
```

## Comment commands

`LineCommentPlanner` and `BlockCommentPlanner` plan the comment commands, and `CommentContinuationPolicy` plans what the Enter key does,
over the [comment syntax](#comment-and-string-scanning) of a language. A `LineCommentRequest` returns a `LineCommentEdit`, and a
`BlockCommentRequest` returns a `BlockCommentPlan`.

- **A line comment can align.** `LineCommentRequest.Placement` set to `LineCommentPlacementMode.AtMinimumIndentation` puts every
  delimiter after the leading run of spaces and tabs that all the non-blank selected lines share, as VS Code does, so the
  delimiters line up. A blank line stays as it is, unless every selected line is blank, and then each one gets the delimiter.
  The default, `AtLineIndentation`, puts each delimiter after the indentation of its own line. `LineCommentSpacingStyle` says
  whether a space follows the delimiter.
- **A block comment toggles around the selection.** `BlockCommentPlanner.TryPlan` wraps the selection in the delimiters with one
  space inside each, or removes them when the selection is a block comment or sits inside one. A caret with no selection removes
  the comment it is in, or inserts an empty one with the caret in its middle.
- **A language with no block comment falls back to line comments.** The planner then toggles the selected lines with aligned
  delimiters, and a syntax with no comment at all plans nothing.
- **Enter continues a comment.** `CommentContinuationPolicy` wraps an `IIndentationPolicy` and gives the new line the text that continues the
  comment above it as `EnterAction.AppendText`, ahead of the policy it wraps. A line comment
  that stands alone continues with its own marker, a marker with no text after it ends the comment, and a comment that trails code
  does not continue. A block comment in the `/*` and `*/` style continues with a star on each line, until the line that closes it.
  A line that starts with a star continues only when `IndentationRequest.Snapshot` shows the comment open at the start of
  the line, so `* factor;` in a wrapped expression stays code; `PolicyIndentationStrategy` supplies the snapshot.

## Auto-closing

`AutoClosingPlanner` is the stateless half of auto-closing. It reads a snapshot, the caret offset, the typed
text, and a `AutoClosingOptions`, and returns the insert or skip action for the editor binding to apply. The
binding owns input handling, the read-only policy, document edits, and the tracking of text it inserted. The gates
that decide between insert, skip, and wrap are documented on `AutoClosingOptions` and `AutoClosingPair`.
Those flags, such as `SuppressAfterWordCharacter` and `CheckUnmatchedClosingText`, are the whole resolution
policy: no policy interface replaces them until a second host needs rules the flags cannot express.

- **Pair order decides.** The pairs are tried in the order of `AutoClosingOptions.Pairs` and the first pair
  that resolves wins, so each opening token should appear once.
- **`TrackedOnly` needs a tracker.** The default `TrackedOnly` mode skips existing closing text, and
  `TryPlanPairDeletion` removes a pair, only when the request's `IsTrackedClosingText` callback reports the
  text at the caret as inserted by the binding. A caller that resolves without that callback gets neither, so it
  selects `Always` or `Never` explicitly.
- **A host that knows its scopes keeps a pair out of strings and comments.** `AutoClosingRequest.ScopeAtOffset`
  classifies the insertion point at an offset as `StringLiteral`, `Comment` or plain code (`None`), and a pair whose
  `NotIn` names that kind inserts no closing text there; a skip over a typed closing text and the wrap of a
  selection ignore the scope. The editor services take the same classification as `AutoClosingOptions.GetScopeAt`,
  which receives the snapshot of the request.
- **A scope also steers the lookahead.** With a classification, the scan for an unmatched closing text counts only the
  text that has the scope of the caret, so a closer inside a string or a comment does not suppress an insert in
  code. A character after the caret that starts or ends a string or a comment counts as a boundary, as whitespace does.
- **`AutoClosingScopeProbe` classifies from a comment syntax.** On a question it scans the snapshot from its start through the end of
  the line that holds the point, so the cost grows with the caret's position and not with the size of the document; a host creates one
  for each snapshot, and a host with a tokenizer answers from its tokens instead. An insertion point is inside a string
  after its opening quote and before the closing one, and inside a comment after the delimiter, up to the end of the line for a
  line comment and before the closer for a block comment.

## Find and replace

`FindReplaceOperations` runs a `RegexFindQuery` over a string and has no document or UI dependency.
`RegexFindQuery.From` turns the `FindQuery` of a find box into one. The rules the signatures do not show:

- **An empty pattern is no search text.** The helpers report no match instead of matching at every position, and
  `ReplaceAll` returns the text unchanged.
- **The helpers own the search direction.** A non-empty pattern with `RegexOptions.RightToLeft` throws an
  `ArgumentException`.
- **A finite `MatchTimeout` can throw.** A zero timeout means no timeout, and a match attempt that exceeds a
  finite one throws `RegexMatchTimeoutException`; for `FindAllMatches` it surfaces while the collection is
  enumerated.
- **`FindPreviousMatch` rescans from the start of the text on every call**, so a host that steps through many
  matches enumerates `FindAllMatches` once instead.

`FindController` holds the state of a find box over a text, so a host writes no navigation or counter code of its
own:

- **A query matches exactly.** `FindQuery` carries the text and the case, whole-word and regular-expression
  switches, and the controller has no fuzzy matcher because a replacement must change what was matched.
- **A CRLF is one line break.** `^` and `$` match at each line of LF and CRLF text, `\n` outside a class matches a whole
  CRLF, and a match never starts or ends between the CR and the LF of one line break, so a replacement never leaves a
  lone CR or LF: replacing `\n` with a space turns `a\r\nb` into `a b`. `.` and a class such as `\s` can still match a
  CR, and a match that would end behind it gives way. `FindPatternBuilder` of `Nickelony.Toolkit.TextSearch` carries
  the rule for a host that builds its own query, and the search of a folder in `Nickelony.Toolkit.FileSearch` builds
  its expression with it.
- **A find that cannot run is reported, not thrown.** A malformed or runaway pattern sets `FailureKind` and
  `FailureMessage` and leaves `Matches` empty.
- **A slow search continues off the UI thread.** A controller made with a dispatcher gives a search `MatchBudget` on
  the calling thread. A search that runs past it continues on a pool thread under the cap of `MatchTimeout`, and
  `IsSearching` is `true` and `Matches` empty until `Changed` is raised on the dispatcher. A change of the query, the
  scope or the text ends the search that runs. A controller without a dispatcher runs the whole search under the cap.
- **The match list is bounded.** `Matches` holds at most `MaxMatchCount` matches and `HasMoreMatches` says the text
  holds more; `GetReplaceAllEdits` still covers every match.
- **A replace-all has a size bound.** `GetReplaceAllEdits` refuses a result that would pass `MaxReplaceResultLength`:
  it returns no edit and sets `FailureKind` to `ResultTooLarge` with the reason in `FailureMessage`. The refusal
  leaves the matches, so the current match still replaces, and the next change of the query or the text clears it.
- **`MoveToNext` and `MoveToPrevious` wrap and leave the current match behind.** They take the editor selection, so
  repeated calls walk through the matches, and a zero-width match at the caret is skipped once it is current.
- **A replacement is a batch of one edit per match.** `GetReplaceAllEdits` and `GetReplaceCurrentEdit` build
  `TextIncrementalEdit` values, and the host applies them as one batch, so the replacement is one undo step and
  anchors move per match. Both take the replacement text as an argument: in a regular-expression query it is a
  substitution pattern, and `preserveCase` gives a replacement the case shape of its match.
- **`Scope` limits the matches to a range**, such as the selection, and a match that crosses its end is left out.

Each binding ships a `FindMatchRenderer`, which paints the matches of the visible lines and marks the current one
below the selection, and a `FindBar` over one shared body. The host places the bar over the editor; it handles
Ctrl+F, Ctrl+H, F3 and Shift+F3 itself unless `HandlesEditorKeys` is off for a host that routes strokes through a
key binding service. The bar is a lookless control and the renderer reads its fills through the text view, so
the keys of `EditorResourceKeys` color both and follow a switch of the theme variant, as the
[theming guide](ThemingGuide.md) says. The bar is a group named `Find and replace`, and each field and button has a name
for what it does, such as `Find`, `Replace with` and `Match case`, because the control shows a glyph or a short word.

## Overview ruler and minimap

`OverviewRuler` is a control that a host places in a column beside an editor, because neither engine has a margin
collection to the right of the text. It shows the whole document in a narrow strip and scrolls the editor on a click or a
drag. The facts the signatures do not show:

- **A mark sits at the fraction of the document its line has.** The ruler reads the visual top of a line from the text
  view, so a folded line takes the top of its fold and the folded height counts out, and a wrapped line needs no rule.
  `OverviewRulerOperations` holds the mapping, and it merges marks that touch, so ten thousand marks draw no more bands
  than the ruler fits.
- **The strip has lanes.** Tracks added with `AddTrack` mark the left lane and take any `ILineStatusSource`, such as the
  change and bookmark trackers; `FindMatches` marks the middle lane from a `FindController`; and `ApplyDiagnostics` marks
  the right lane by severity. The caret line marks the strip across its width.
- **A source that raises `Changed` is read again only after it did or the text changed.** The ruler keeps the bands of
  each track, of the find matches and of each severity between renders, so a caret move or a scroll step maps no mark
  again; a source that raises no event is read on every render.
- **The ruler copies the diagnostics and reads their lines when it draws.** A host applies the segments again after the
  text changed enough to move them, as it does for a diagnostics renderer.
- **The minimap is off until `IsMinimapShown` is set.** It paints one block for each character, one pixel wide, and its window
  follows the scroll proportionally, so the cost follows the lines of the window and not the document.
  `MinimapSurface` repaints only the lines that a scroll, an edit or a recolor touched, and `MinimapOptions` bounds it: a
  document with more lines than `MaxColoredLineCount` paints in one color and never asks for colors.
- **A narrow editor shrinks the minimap.** The minimap takes at most a quarter of the width that the editor and the
  ruler share, so it paints fewer columns of each line in a narrow editor group and hides when too few are left. The
  ruler follows the resize of the editor and of itself, so a host places it in a column beside the editor.
- **A color source colors the minimap.** `ILineColorSource` answers the runs of a line, and `TextMateHighlightingSession`
  implements it over the tokens of its model, so the minimap shows the colors of every line and not only the lines on screen;
  a line the tokenizer has not reached paints in the plain color until `LineColorsChanged` repaints it.

## Indentation

`IndentationOperations` builds indentation text, `WhitespaceOperations` converts between spaces and tabs,
`IndentationDetector` guesses what a text indents with, `LineTextOperations.GetLeadingWhitespaceLength` measures
indentation, and `IIndentationPolicy` is where a language supplies its own rules. Only spaces and tabs count as
indentation, as the [editor conventions](#editor-conventions) state.

- **A policy returns an `EnterAction`, relative to the line above.** `Indent` and `Outdent` move the new line one
  unit from the indentation of the line above, `None` keeps it, and the strategy replaces the leading whitespace
  of the line with the result. `Keep` leaves the line untouched, whether a line break created it or a range is
  re-indented, so a policy returns it for a line inside a multi-line literal. With
  `IndentationRequest.UseSmartIndent` set to `false`, a policy returns `EnterAction.None` instead of applying
  language rules.
- **`AppendText` and `IndentOutdent` apply only to a line that a line break created.** `AppendText` goes
  after the indentation of the new line, and a policy sets it on a preset, as in
  `EnterAction.None with { AppendText = " * " }`. `IndentOutdent` moves the text after the caret to a further line at
  the indentation of the line above, as between `{` and `}`. A range that is re-indented applies the
  indentation alone, and `IndentOutdent` counts as `None` there, because the text of the line ends up on the
  outdented line. `IndentationOperations.ApplyEnterIndent` computes the indentation of the new line.
- **Truncation is by length, not by match.** `TruncateIndentationByUnitLength` removes as many trailing characters
  as the unit has, so a tab unit removes one character from two spaces. An empty unit removes one character, and
  the removal never exceeds the indentation; an outdent that works in columns computes its own result.
- **A non-positive size or level does not throw.** `CreateIndentationUnit` falls back to a fixed width when
  spaces are requested with a non-positive size, and `BuildIndentation` returns the current indentation unchanged
  for a non-positive level.
- **A detection reports its two halves apart.** `IndentationDetector.Detect` follows the guess of VS Code, and
  `IndentationDetection.InsertSpacesDetected` and `SizeDetected` say whether the text showed the style and the size
  or the defaults supplied them. The defaults are parameters, not process state, and
  [how detection votes](#how-detection-votes) gives the evidence each half needs.
- **A size is guessed whenever the style is spaces.** The style can be the default, so a text that shows its size
  but not its style gets a detected size with the default style.
- **A conversion of the indentation leaves the rest of the line alone.** `ConvertIndentationToSpaces` converts the
  tabs of the leading whitespace only, so a tab inside a string or after code stays, while `ExpandTabs` expands
  every tab.
- **A resize works on spaces.** `ResizeIndentation` gives each whole level the new size and keeps a remainder that
  is not a whole level, and it leaves a line whose leading whitespace holds a tab as it is.
- **A plan converts a snapshot without copying it.** `IndentationPlanner` returns one edit per line whose leading
  whitespace changes, by the same rules as `WhitespaceOperations`, so a binding applies a conversion as one batch.
- **A conversion leaves the text of a literal alone.** The leading whitespace of a line inside a multi-line string, a
  heredoc or a preformatted element is part of that text. The plans that take an `IndentationConversionOptions` leave
  the lines of its `LiteralLineNumbers` (one-based) as they are, and `IndentationConversionPlan.KeptLineCount` counts
  the lines they kept. Only the language layer knows those lines, so a host names them: the TextMate session finds the
  lines inside the strings of a grammar, and a language the grammar does not cover brings its own set.
- **A language whose blocks are its indentation can refuse.** With `BlockWords` set, the two tab conversions return a
  plan without edits and with `BlockAtRiskLineNumber` when a line could move into another block. A reader such as the
  tokenizer of Python counts a tab as eight columns, so a line whose indentation holds a tab is at risk when the
  editor's tab is wider than eight columns, or is narrower and a tab sits after a space. A conversion to tabs puts
  whole tabs in front of the remaining spaces, so a line that opens a block at a part of a level is at risk too. A
  literal line is no block's, and a resize changes no block.
- **A caret can keep its column through a conversion.** `IndentationCaretMapper.MapOffset` maps an offset inside a
  replaced indentation by the visual column of the old text, counting a tab up to the next stop, and an offset outside
  every replaced indentation as `PreparedTextEdits.MapOffset` does. A column inside a tab of the new indentation
  stops before that tab.
- **A size is bounded.** `IndentationOperations.MaxSize` is the limit of the engines' own indentation size.
  `WhitespaceOperations`, `IndentationPlanner` and `IndentationDetector` reject a larger size or a non-positive one,
  while `CreateIndentationUnit` takes any size.
- **A pasted block of lines moves to the indentation of its place.** `PasteReindentPlanner` reads a
  `PasteReindentRequest`, which holds the text after the paste and the range the paste inserted, and edits the leading
  whitespace of the pasted lines only. The lines keep their indentation relative to each other. The block takes the whitespace before the caret, or the indentation
  of the line when code precedes the caret, or, at the start of a line, the indentation of the line the block pushes
  down, otherwise the answer of the `IIndentationPolicy` for that line, otherwise the indentation of the line above.
  A policy that answers `Keep` keeps the paste, and a paste of one line and blank lines stay as they are. The new
  indentation is written in the style of the indentation unit. A block that starts at its first non-whitespace
  character takes the shallowest of its later lines as its base, because the text does not say how deep its first
  line was.

### How detection votes

- Each line's leading whitespace is compared with the previous non-blank line's, the line pairs vote for the size
  of one level, and the lines indented with tabs are weighed against the lines indented with spaces.
- The style is tabs when more lines indent with tabs than with spaces, and spaces when more do and there are at
  least two, because one space line can be an alignment; a tie shows none.
- The size needs two votes, and it is guessed when the style is spaces, detected or default; a tab text keeps the
  default size, which then is the width of a tab.
- The candidates are 2, 4, 6 and 8 first, then 3, 5 and 7, and a size of 2 wins over a size of 4 when it has at
  least two thirds of its votes.
- A line pair that aligns after a comma does not vote unless the default is spaces of that size, because the
  alignment says nothing about the size of a level.

## Brackets

`BracketOperations.Scan` finds the round, square and curly brackets of a text in one pass and pairs them. Each
`BracketToken` carries its offset, its nesting depth and the offset of its partner.

- **A string or a comment holds no brackets.** The scan reads the text through the `CommentSyntax` it is given, and
  a `default` syntax skips nothing.
- **Every kind of bracket nests with the others.** The depth counts all the brackets around one, and a bracket
  and its partner share a depth.
- **A bracket can lack a partner.** A closer with no opener of its kind above it is unmatched, an opener that
  nothing closes is unmatched, and a closer that reaches past an opener of another kind leaves that opener unmatched.
  An unmatched bracket has a `PartnerOffset` of `-1`.
- **A caret touches the bracket after it, or else the one before it.** `FindAtCaret` follows that rule, except that
  an unmatched bracket after the caret gives way to a matched one before it. `FindFirstAtOrAfter` finds the first
  bracket of a line by a binary search, so a colorizer visits only the brackets of the line it paints.
- **The caret can jump to the partner.** `CodeEditorBracketExtensions.MoveToMatchingBracket` lands on the same side
  of the partner as the caret was on of the bracket it touched, so a second call goes back. A caret that touches no
  bracket, or one without a partner, stays.

## Character marks

`CharacterMarkOperations.Scan` finds the characters that make source read differently from how it compiles and returns
each as a `CharacterMark` with its offset, the character and its `CharacterMarkKind`.

- **Each kind has an option of its own.** `CharacterMarkOptions` turns a kind on or off, and the scan returns only the
  kinds that are on, so a kind that a later release adds reaches no host that did not turn it on.
- **A byte order mark at the start of the text is the signature of the file.** The scan leaves it unmarked and marks
  one anywhere else, including the start of a later line.
- **Comments and strings can be left out.** `MarkInComments` and `MarkInStrings` read the `CommentSyntax` the scan is
  given, and a `default` syntax has neither, so nothing is left out.
- **A mark names its character.** `CodePoint` is the Unicode notation, such as `U+202E`, `Name` is the Unicode name,
  `Label` is the short name that a renderer draws in the character's place, and `Description` joins the code point and
  the name for a hover.
- **A renderer finds a mark by offset.** `FindFirstAtOrAfter` and `FindAt` search the list by bisection, so a renderer
  visits only the marks of the lines it paints.

## Language configuration

`LanguageConfigurationParser.Parse` reads the `language-configuration.json` format of Visual Studio Code into a
`LanguageConfiguration`, so the comments, brackets, pairs, indentation rules, folding markers and words of a language
come from a file that a language extension already ships. Each member feeds the feature that has it:

```csharp
LanguageConfiguration lua = LanguageConfigurationParser.Parse(File.ReadAllText("language-configuration.json"));

CommentSyntax comments = lua.Comments;                      // the comment commands, the scope of auto-closing
AutoClosingOptions pairs = lua.CreateAutoClosingOptions();  // the auto-closing service
IIndentationPolicy indentation = lua.CreateIndentationPolicy();  // the indentation strategy of a binding
```

- **A pattern is a .NET pattern with a timeout.** A pattern is a string or an object with `pattern` and `flags`, and
  the flags `i`, `m` and `s` become the matching options. A pattern that runs past its timeout does not match, because
  these patterns run on the thread of the editor.
- **A failure names the member.** `Parse` throws `FormatException` for text that is no JSON, a member of the wrong
  shape or a pattern that .NET rejects, and the message holds the path of the member. A member that the editor has no
  feature for, such as `colorizedBracketPairs`, is ignored.
- **The on-enter rules decide before the indentation rules.** The policy tries `onEnterRules` in order and takes the
  first rule whose patterns all match: `beforeText` reads the text before the caret, `afterText` the text after it, and
  `previousLineText` the line above, which needs `IndentationRequest.Snapshot`. Otherwise `increaseIndentPattern` and
  `indentNextLinePattern` read the line above, `decreaseIndentPattern` reads the new line, and a line that opens a block
  next to a line that closes one gets `IndentOutdent`. The `removeText` member has no counterpart in `EnterAction`, and
  the line after a line that matches `indentNextLinePattern` stays at that line's level.
- **A host can build the rules in code.** `IndentationRules` is a `LanguageIndentationRules`, each entry of
  `OnEnterRules` is a `LanguageOnEnterRule`, and `Folding` is a `LanguageFoldingRules` with the `MarkerStart` and
  `MarkerEnd` patterns of a region and the `OffSide` flag, so a language with no file declares them in a `with`
  expression on `LanguageConfiguration.Default`.
- **The pairs keep their scope.** `notIn` becomes `AutoClosingPair.NotIn`, so a quote typed in a comment closes
  nothing. `autoClosingPairs` falls back to `brackets` as the format says, and `surroundingPairs` sets
  `AutoClosingPair.WrapSelection`. A pair that only `surroundingPairs` lists has no place in `AutoClosingPairs`,
  because a pair there also closes.
- **The string literals come from the quote pairs.** A pair whose two tokens are one quote names a string style, and
  `stringLiterals`, a member that Visual Studio Code ignores, names the styles outright, such as `longBracket` for Lua.
- **`Brackets` holds the pairs of one character.** A bracket such as `begin` and `end` colors nothing, because bracket
  matching works on characters.

### Languages by file name

`LanguageManifestParser.Parse` reads the `package.json` of a Visual Studio Code extension, or any object that holds its
`languages` and `grammars` arrays, into one `LanguageDefinition` per language: the extensions, the exact file names, the
first-line pattern, and the absolute paths of the configuration and the grammar. `LanguageCatalog` finds the language
of a file, so a host adds a language by dropping a folder of files in a place it reads:

```csharp
IReadOnlyList<LanguageDefinition> languages = LanguageManifestParser.Parse(File.ReadAllText(manifestPath), Path.GetDirectoryName(manifestPath)!);
var catalog = new LanguageCatalog(languages);

LanguageDefinition? language = catalog.FindByPath("scripts/sample.lua");
LanguageConfiguration configuration = LanguageConfigurationParser.Parse(File.ReadAllText(language!.ConfigurationPath!));
```

- **An exact file name wins, then the longest extension, then the first line.** `.d.ts` beats `.ts`, the first-line
  pattern serves a file with no extension, such as a script that starts with a shebang, and the name and the extension
  ignore case.
- **A definition listed later wins.** Two definitions that claim one extension leave the file to the later one, as an
  extension that is installed later does in Visual Studio Code.
- **The reader opens no file.** The host reads the configuration with `LanguageConfigurationParser` and the grammar with
  the [TextMate binding](TextMateGuide.md#grammars-from-files).

## Line commands

`LineEditPlanner.TryPlan` plans the commands of `LineEditKind` over a snapshot, the selection and the
collapsed fold ranges, and returns a `LineEditPlan`: the edits with the caret and the selection to apply after
them. The commands duplicate, move, join, delete, start, sort, reverse, deduplicate and trim lines, delete to
the end of a line, convert case, and swap characters and words.

- **A command acts on the lines the selection touches.** A selection that ends at the start of a line leaves
  that line out, and a collapsed selection acts on the caret's line. `DeleteToLineEnd`, the swaps and the case
  commands do not act on lines.
- **A collapsed fold counts as one line.** `LineEditRequest.FoldedRanges` names the folds; a block that
  reaches into one takes the whole fold, a move steps over a whole fold, and a sort, a reversal and a
  deduplication handle a fold as one unit.
- **A move keeps the block's text in place.** The planner deletes the stepped-over line and inserts it on the other
  side, so the block keeps its own anchors, and a text that ends without a terminator still does.
- **A copy takes the terminator of the block's last line**, otherwise the nearest earlier one, otherwise
  `Environment.NewLine`.
- **A join drops the indentation of the joined line and adds one space** unless a side is empty or the left side
  ends with whitespace. A line of whitespace only joins as nothing, and the caret lands on the last junction.
- **A delete keeps the column.** The caret goes to the line that took the block's place, at the same column or at
  its end; a block that ends the text takes the terminator before it, so no empty last line remains.
- **A new line takes the indentation of the line it starts beside.** `InsertLineBelow` starts the line below the last
  line the selection touches, `InsertLineAbove` the line above the first, and the caret lands on it. With
  `LineEditRequest.IndentationPolicy` and `IndentationUnit`, the policy answers as for a line that a line break creates
  after the line above the new one, so a line below `then` is indented a level deeper and the `AppendText` of the answer
  starts the line below. Without them, or after a `Keep`, the new line copies the indentation of the line beside it.
- **`DeleteToLineEnd` acts from the caret.** It removes the text up to the end of the line, or the line break when
  the caret is at the end of the line, so the next line joins it, and the selection plays no part.
- **A sort or a reversal moves the text of the lines and leaves the terminators where they are.** A text
  without a final terminator stays without one, and a mixed text keeps the terminator that follows each
  position. `SortLinesAscending` and `SortLinesDescending` compare lines in code point order, so a capital
  sorts before a lower case letter, and equal lines keep their order. The selection becomes the lines the
  command acted on.
- **`RemoveDuplicateLines` keeps the first of each line.** It compares the whole line with its whitespace and
  removes each repeat with its terminator; a run of repeats that ends the text takes the terminator before it,
  so no empty last line remains.
- **`TrimTrailingWhitespace` removes the spaces and tabs that end each line.** Other Unicode whitespace stays,
  as it does for `TrimTrailingWhitespaceFormatter`, and a caret inside the removed whitespace moves to the new
  end of its line.
- **`ToggleCase` acts on the selected text, or on the word at the caret.** A word is letters, digits and
  underscores. The text becomes upper case, or lower case when it is upper case already.
- **`ConvertToTitleCase`, `ConvertToCamelCase`, `ConvertToSnakeCase` and `ConvertToKebabCase` act on the same
  text.** They split a phrase into the words that `IdentifierOperations.FindWordParts` reports, set the case
  of each word and join the words in the style of the command, so `HTMLParser` becomes `html_parser` and
  `my var` becomes `myVar`. A phrase is letters and digits that underscores, hyphens, spaces and tabs may
  join, each line of a selection converts on its own, and every other character stays and ends the phrase.
  Underscores and hyphens that start or end a phrase stay, and a caret in a word stays among the same letters.
- **`SwapCharacters` and `SwapWords` act from the caret.** `SwapCharacters` swaps the characters before and
  after the caret, or the last two characters of the line when the caret ends it, and a surrogate pair counts
  as one character. `SwapWords` swaps the word at the caret, or the word before it, with the next word of the
  line, or the last two words when no word follows. Both put the caret after the pair and ignore the
  selection.
- **A command that changes nothing reports `false`.** That covers a move above the first line or below the
  last, a join on the last line, a delete in an empty text, a delete to the end of the text, a toggle or a
  conversion of text that has no letter to change, a sort of lines that are in order, a deduplication with no
  repeat, a trim with no trailing whitespace, and a swap with no pair.
- **The set of commands can grow.** `LineEditKind` is open to new members, so a host that switches over it keeps a
  default branch, and `TryPlan` plans every member that the release defines.

## Save pass

`SavePassPlanner.Plan` plans what a save changes in a text, over a snapshot, and returns one batch of edits:

- **The final newline ends a non-empty text.** It takes the style of `SavePassOptions.LineTerminator`, otherwise
  the last terminator of the text, otherwise `SavePassRequest.FallbackTerminator`, otherwise
  `Environment.NewLine`. An empty text stays empty, and a blank last line gets none, because the terminator before
  it already ends the text.
- **The trim removes spaces and tabs only**, as the [editor conventions](#editor-conventions) say, and it spares
  every line that holds a caret of `SavePassRequest.CaretOffsets`, because a person who stopped there is still
  typing and a trim would remove the whitespace under the caret.
- **The line terminators convert as `LineTerminatorPlanner` converts them**, one edit per terminator of another
  style. `Mixed` and `None` are rejected, because they name no single terminator.
- **The three changes are one batch.** A line that needs more than one change gets one edit, so the edits never
  overlap and a binding applies the pass as one undo step.
- **The pass reads no `.editorconfig`.** `SavePassOptions` mirrors its `insert_final_newline`,
  `trim_trailing_whitespace` and `end_of_line` settings, and a host that reads them copies the ones that are set.

## Wheel zoom

`WheelZoomAccumulator` turns the deltas of a mouse wheel into whole zoom steps, and `WheelZoomOptions` bounds the
font size they move:

- **The accumulator takes the delta of one notch.** A wheel reports a notch as a fixed delta, 120 in WPF and 1 in
  Avalonia, and `Add` returns a step for each whole notch. A trackpad reports many small deltas, so the rest of an
  unfinished notch waits for the next event.
- **A reversal acts at once.** A delta in the other direction than the waiting rest drops the rest, and a delta that
  is not a finite number adds nothing.
- **`WheelZoomOptions.Zoom` keeps a size between the bounds.** A size that a host set beyond them is never moved
  further out, and a zoom toward the bounds brings it back by the step.

## Bookmarks

`IBookmarkStore` persists the one-based line numbers of bookmarks, which a bookmark model otherwise keeps in
memory. A bundled store keeps the bookmarks of the `file` document it receives by the path of its file and reports
`false` for a document that has no file. Take the store that fits the host:

- **`BookmarkWorkspaceStore` for a host that opens a project folder.** It keeps the bookmarks of every document in one
  state file of a `WorkspaceStateStore`, so the folders hold no file per document and the host chooses where the
  file lives. A file that does not parse or has an unknown `version` fails every load, save and rename and stays as
  it is, so a host that cannot read a newer file never overwrites it. The
  [workspace state guide](WorkspaceStateGuide.md) describes the places, keys and concurrent saves.
- **`BookmarkSidecarStore` for a host with no workspace.** It writes the numbers to a sidecar file next to each
  document, one decimal line number per line in ascending order, and a reader skips a line that is not a whole
  number of at least one.

Both follow one contract:

- **`TryLoad` separates failure from empty.** It returns `true` with an empty list when nothing was stored and
  `false` when the load could not be performed. `TrySave` returns `false` for any save that did not persist the
  numbers, and the reason is not part of the contract.
- **The store holds a set, not a sequence.** The numbers are written sorted and de-duplicated, an empty set
  removes what is stored (the sidecar file, or the entry of the document), and a non-empty set with no number at or
  above one fails and leaves what is stored untouched.
- **`TryRename` leaves the new document holding exactly what the old one held.** It returns `true` when the
  numbers of the old document now sit under the new one and not under the old one, and when nothing was stored for
  the old document and the new document now holds nothing.
- **A rename replaces what the new document held.** Numbers stored for the new document are replaced by the old
  one's, or cleared when the old one had none. `TryRename` returns `false` when the move failed, and then the numbers
  of the old document are whole.
- **A host that deletes a document clears its entry.** `TrySave` with an empty set removes the entry, and a deleted
  document that leaves it behind hands its bookmarks to a new document of the same name, which loads them.
- **A restore can land on a different line.** The bookmark model matches the numbers against the document when it
  restores them, so edits between a save and a restore can move a bookmark.
- **The I/O is synchronous**, so keep the store off per-change handlers; the
  [deliberate trade-offs](#deliberate-trade-offs) describe what a save guarantees.

To replace the sidecar store, import once. Load from the workspace store, and when it holds nothing, load from the
sidecar store. When that holds numbers, save them into the workspace store and then delete the sidecar by saving the
empty set through the sidecar store:

```csharp
if (workspace.TryLoad(documentUri, out var numbers) && numbers.Count == 0 && sidecars.TryLoad(documentUri, out var old) && old.Count > 0)
{
    if (workspace.TrySave(documentUri, old))
        sidecars.TrySave(documentUri, []);

    numbers = old;
}
```

## Navigation history

`NavigationHistory` in `Editor.Navigation` keeps the places a person left, so a host can go back, go forward and
go to the last edit. A place is a caret and a selection in a document, held as offsets that the edits of the
document move. The history has no editor: the host reports what it sees, and it carries out each navigation
through a `NavigationStep`.

```csharp
var history = new NavigationHistory();
history.AvailabilityChanged += (_, _) => RefreshBackAndForwardItems();

// For each move of the caret that the person makes, and each edit, with the text of the document.
history.Observe(location, snapshot);
history.HandleTextChanged(documentUri, textChange);
history.RecordEdit(caretLocationAfterTheEdit, snapshot);

// Back changes the lists only when the host calls Complete, after it showed the place.
using NavigationStep? step = history.BeginBack(currentLocation);

if (step is { Target: { } target } && await ShowAsync(target))
    step.Complete();
```

- **A place is recorded when the caret leaves it.** A move of less than `MergeLineDistance` lines (10 by default)
  from the place the caret is at takes that place along and records nothing. Any other move, to another
  line far away or to another document, puts the place it left on the back list and empties the forward list.
  The distance counts lines, never characters, so a long line and a short one weigh alike.
- **A jump is recorded on purpose.** A reference, a search result or a diagnostic of the host calls `BeginJump`
  with the place it leaves, before it opens the other document, and calls `Complete` once the target is shown.
  While a step is pending, `Observe` takes the place as the new starting point and records nothing, so the caret of
  a document that opens leaves no place behind. The go to entry points of the language features begin their own
  jump in the history that is attached to the editor.
- **A step that does not complete changes nothing.** A host that cannot open the target disposes the step, and
  both lists are as they were. It then calls `HandleDocumentDeleted` for that document when the document is gone,
  so the next `BeginBack` reaches the next place instead of the same one.
- **Places move with the text.** `HandleTextChanged` takes each change of a document in order, and a place
  before the replaced text stays, a place after it moves by the difference in length, and a place inside it or
  at either end lands after the inserted text. A host that replaces a whole text reports the change that
  differs, because one change that replaces everything carries every place to the end.
- **Documents are keyed by `DocumentUri`.** An untitled document has places like a file. The
  `DocumentIdentityPolicy` of `NavigationHistoryOptions` decides which spellings are one document, so a
  case-sensitive volume keeps `File.lua` and `file.lua` apart. `HandleDocumentRenamed` covers a rename, a move
  and a save as of an untitled document, `HandleDirectoryRenamed` moves the places below a directory, and
  `HandleDocumentDeleted` and `HandleDirectoryDeleted` drop only the places of what is gone.
- **Each list is bounded.** The back list, the forward list and the list of edit places keep `MaxPlaceCount`
  places (50 by default) each, and the oldest place leaves first.
- **The last edit location has a list of its own.** `RecordEdit` takes the caret after an edit; an edit within
  the merge distance of the last edit place replaces it. `BeginLastEdit` goes to the latest edit place away from
  the caret and then to older ones, `BeginNextEdit` goes back toward the latest, and the next edit starts
  again from the latest. Going to an edit place puts the place the person left on the back list.
- **`AvailabilityChanged` tells a command surface** when `CanGoBack`, `CanGoForward`, `CanGoToLastEdit` or
  `CanGoToNextEdit` changed, on the thread of the call.

The history follows the back and forward rules of VS Code: the same bound of 50 places, the same distance of ten
lines, the places of a moved file kept with their selections, and the places of a deleted file or folder dropped.
It differs where this list says:

- It keeps two lists and an explicit starting point where VS Code keeps one list with an index, which gives the same
  result.
- It always records the place a jump leaves, where VS Code lets a similar place win.
- It steps through the edit places in both directions and passes over the ones near the caret, where VS Code goes
  to the last one only.

A host with an AvalonEdit or AvaloniaEdit control does not write that reporting. `NavigationHistoryObserver` of
the binding reports the caret moves, the focus, the document changes and the edit places of one `TextEditor`, and
`CreateLocation` reads the place the person is at for a step. It reports a caret only while the text area holds the
keyboard focus, because the caret of a background editor moves when an edit shifts it, and a host calls
`HandleActivated` when the person switches to an editor without giving it the focus, such as a click on its tab.
Several editors of one document set `ReportsTextChanges` to `false` on all but one observer, so a change moves the
places once.

The observer also attaches its history to the editor, so a host passes the history to no go to call. Each entry point
of `CodeEditorDefinitionExtensions` and the Ctrl+click of `AttachPointerNavigation` begins a jump from the caret
before it shows its target and completes it once the target is shown. A request that finds no location, a stale or
canceled request and a cross-file callback that reports `false` leave the history as it was. A host with a
`CodeEditor` of its own, and no observer, calls `CodeEditor.AttachNavigationHistory` once and disposes the
attachment to detach; `CodeEditor.BeginJump(documentUri)` begins the same step for a navigation of the host.

The history is not thread-safe; it belongs to the thread of the editors it observes.

## Editor context

`EditorContextService` reads what an agent or a tool may know of the editor: the active document with its
caret, its selection and the lines on screen, and the open documents with their unsaved state and diagnostics.
The result is an `EditorContextSnapshot` of plain records, so it carries no transport and no agent type.

```csharp
var context = new EditorContextService(dispatcher, diagnostics);

context.SetDocuments([new EditorContextDocument(editor.GetCodeEditor(), uri, isActive: () => true, languageId: "lua")]);

EditorContextSnapshot snapshot = context.Capture();
```

- **The host hands over the documents.** `SetDocuments` replaces the set whenever a tab opens, closes or takes
  the focus. `EditorContextDocument` reads one `CodeEditor`, and a host with a document
  that has no editor implements `IEditorContextDocument` itself and returns an `EditorViewSnapshot` from `CaptureView`.
- **The host decides what is exposed.** `EditorContextOptions` drops the selected text, the open documents or
  the diagnostics, bounds the selected text and the diagnostics of a document, and hides a document with
  `IsDocumentExposed`. A hidden document appears nowhere and is never the active one.
- **Positions are zero-based.** Lines and characters count UTF-16 code units, the end of a range is exclusive,
  and the visible lines are `null` until the editor has been laid out.
- **The diagnostics are the ones the editor shows.** `ContextDiagnosticsSource` of
  `Nickelony.CodeKit.LanguageFeatures.Controllers` reads the controller of each document, so a diagnostic sits
  where an edit moved its text and one whose text an edit removed is left out.
- **The change notice fires once.** `Changed` runs on the dispatcher thread after a caret, selection, scroll,
  text, diagnostics or document-set change has been quiet for `EditorContextOptions.ChangeDelay`.

The commands that serve a snapshot to an agent are in `Nickelony.CodeKit.Editor.Commands`, which the
[commands guide](CommandsGuide.md#the-editor-commands) describes.

## Problems

`ProblemTracker` of `Nickelony.CodeKit.Editor.Problems` holds the problems of the documents of a workspace for a
problems panel: grouped by source, project and file, counted by severity and cut by a filter. A host sets the
problems of one document as a language server publishes them, and reads `Groups`:

```csharp
var tracker = new ProblemTracker(new ProblemTrackerOptions { Grouping = [ProblemGroupKind.Source, ProblemGroupKind.File] });

tracker.SetDocumentProblems(uri, [new ProblemEntry(uri, DiagnosticSeverity.Error, "Undefined name", range) { Source = "lua" }]);
tracker.SetFilter(new ProblemFilter { Text = "undefined" });

foreach (ProblemGroup source in tracker.Groups)
    Console.WriteLine($"{source.Label}: {source.Counts.Errors} errors in {source.Children.Count} files");
```

- **A problem carries the detail of its diagnostic.** `ProblemEntry.Tags`, `CodeLink` and `RelatedInformation` hold what
  `Diagnostic` holds, with each related place as a `ProblemRelatedInformation`, so a panel can strike a deprecated
  problem, link its code and list the places that explain it. The tracker neither groups nor filters by them.
- **A set replaces one document.** `SetDocumentProblems` replaces the problems of a document and an empty list removes
  it, while `RemoveDocument` and `Clear` drop problems too. A problem is filed under the document the call names,
  whatever its own `DocumentUri` says.
- **A source set replaces one source.** `SetSourceProblems` replaces every problem that a tool reported, in whatever
  documents, and stamps each with the source name, so a build that reports in many files replaces its earlier report as a
  whole. An empty list removes the source. The two kinds of set live side by side, so a build and a language server can
  both report on one document: `SetDocumentProblems` replaces no problem of a source and `SetSourceProblems` replaces no
  problem of a document. `RemoveDocument` leaves the problems of a source alone, and `Clear` drops them.
- **The identity policy tells documents apart.** `ProblemTrackerOptions.Identity` is the `DocumentIdentityPolicy` of
  the host, so two spellings of one `file` URI share a document under the case rule of its volume, and a file group
  holds the problems of a document set and of a source set together.
- **Rows follow their text between two sets.** `HandleTextChanged` takes the text before, the changes in the order
  they were made and the text after, and moves the ranges of that document. A start moves right with text typed at it
  and an end stays put, so typing at the edge of a problem does not grow it. An edit inside a problem stretches or
  shrinks it, an edit across an edge moves that edge to the front or the back of the replacement, and an edit that
  deletes all of its text leaves an empty range where the text was. The next set replaces what the server reports.
- **The groups nest as the options say.** `ProblemTrackerOptions.Grouping` lists each `ProblemGroupKind` at most once,
  outermost first, and is project then file by default. A group holds its `Counts` and sorts by label ignoring case,
  and only the last level holds `Entries`, ordered by severity, line and character, with a problem of no severity last.
  A problem with no source or no project falls under the group `(no source)` or `(no project)`.
- **The filter cuts the groups and not the total.** `ProblemFilter.Severities` keeps the severities it lists and `Text`
  keeps the problems that hold it, ignoring case, in the message, code, source, project or file name. `ShownCounts`
  follows the filter and `TotalCounts` ignores it, so a header can say that three of twelve problems show.
- **One event tells a view to list again.** `Changed` is raised on the thread that made a change, and a call that
  changes nothing, such as `Clear` on an empty tracker, raises nothing. Every member is safe to call from any thread,
  and a `Groups` list stays as it was when a later change comes.

### Problems of a task

`SetTaskProblems` of `Nickelony.CodeKit.Editor.Tasks` files the problems that a task of the
[tasks guide](TasksGuide.md) found, and each set replaces the earlier problems of the task:

```csharp
using Nickelony.CodeKit.Editor.Tasks;

var runner = new TaskRunner();

await runner.RunAsync(
    new TaskRunRequest { Task = compileTask, ProblemsPublished = problems => tracker.SetTaskProblems(problems) },
    cancellationToken);
```

- **The task name is the source.** The set calls `SetSourceProblems` with the name of the task, so a problem that the tool
  stops reporting disappears at the next run, and an empty set clears the task.
- **A line and a column become zero-based.** A tool prints them from 1, and a problem with no place starts at the top of its
  file. A problem with no end is an empty range at its start, an end column with no end line ends on the start line, and an
  end line with no end column ends at the start of that line.
- **A problem with no file lists under the task.** Its document is an `untitled` URI named for the task, so a message that
  is about the whole run still has a row.
- **The callback runs on the pool.** `ProblemsPublished` arrives on a thread of the pool, and `ProblemTracker` raises
  `Changed` on the thread that called it, so a host that lists the groups in a UI posts the call to its UI thread.

## Output links

`OutputLinkScanner` of `Nickelony.CodeKit.Editor.Output` finds the links in a line of output text, such as a build log
or a console, and says where each one leads. A host scans a line when the pointer rests on it or when the output
arrives, and turns a link into a navigation:

```csharp
var scanner = new OutputLinkScanner(new OutputLinkScannerOptions { Folders = [projectFolder] });

foreach (OutputLink link in scanner.Scan("src/Game.cs(12,5): error CS0103: The name 'x' does not exist"))
{
    if (link.Target is OutputFileTarget { Position: { } position } file)
    {
        // The host opens the document in an editor, then moves the caret to the place the output names.
        CodeEditor editor = host.OpenEditor(file.DocumentUri);
        editor.MoveCaret(position.Line + 1, position.Character + 1);
    }
}
```

- **A link is a range of the line and a target.** `OutputLink.Start` and `Length` count UTF-16 code units of the
  line, and the target is an `OutputFileTarget` or an `OutputWebTarget` with an `http` or `https` address.
- **A file has a place when the output names one.** The scanner reads `File.cs(12,5)`, `File.cs(12)` and the range
  forms that MSBuild prints, a .NET stack frame `in /path/File.cs:line 12`, and `path:line` or `path:line:column` as a
  compiler, a linter or an interpreter prints it. A path alone is a link too, when it is rooted or when it holds a directory
  separator and a file extension. `OutputFileTarget.Position` is zero-based, though the tool printed it one-based, and
  is `null` when the output names no line.
- **A path is a link only to a file that exists.** A rooted path is tried as written, and a relative one below each of
  `OutputLinkScannerOptions.Folders` in turn, with the `/_/` prefix that a deterministic build gives the source root
  counted as relative. `FileExists` replaces the disk test, so a host that scans every line of a long output keeps
  the file system out of it.
- **A network path is no link unless its host is allowed.** Output can echo any path, and testing `\\host\share\File.cs`
  or `//host/share/File.cs` makes the machine contact that host, which blocks for many seconds when the host does not
  answer and can send the user's credentials to a host that the output chose. The scanner never passes such a path to
  `FileExists` unless `OutputLinkScannerOptions.AllowedUncHosts` names the host, compared without regard to case.
  A device path (`\\.\`, `\\?\` or the NT spelling `\??\`) is never a link, except that `\\?\UNC\host\share` counts as
  a path of its host.
  The rule reads the spelling of the output, so it holds on every platform.
- **A link never overlaps another.** The web address wins over a path inside it, then the stack frame, the compiler
  message, the `path:line` form and the path alone. Punctuation that ends a sentence or closes a bracket after a
  web address or a path alone stays outside the link, and only a stack frame may name a path with a space in it.
- **A line that defeats the patterns keeps what was found.** A line over `MaxLineCharacters` has no links, and a
  pattern that exceeds its match timeout ends the scan with the links found before it. The scanner holds no state, so
  one instance serves every thread.

## Diff view

`DiffPanel` of `Nickelony.CodeKit.Editor.Wpf` and `Nickelony.CodeKit.Editor.Avalonia` shows two texts and the
difference that [`Nickelony.Toolkit.TextDiff`](TextDiffGuide.md) computes, side by side or inline:

```csharp
var panel = new DiffPanel { OriginalText = savedText };
panel.ModifiedText = editedText; // the right editor, which the user edits

panel.GoToNextChange();
panel.Layout = DiffLayoutMode.Inline;
```

- **Two editors, one diff.** The original editor is read-only and the modified editor is editable unless
  `IsModifiedReadOnly` is set. A change to either text computes the diff again after a short pause and raises
  `DiffUpdated`, and `Refresh` computes it at once.
- **Lines and words are tinted.** `DiffHighlightRenderer` fills the changed lines of its text view and the changed
  words inside them. It paints a `DiffHighlightMap`, which the engine-free `Nickelony.CodeKit.Editor.Diff` namespace
  reads from a diff. The fills are the keys of `EditorResourceKeys` that start with `DiffPanel`, which the text view
  resolves, so a switch of the theme variant repaints the tints and a host overrides one key for every diff, merge
  and inline review.
- **A gutter offers one icon per hunk.** The `DiffHunkMargin` beside the modified editor reverts the hunk to the
  original lines, and the one beside the original editor stages it, which copies the modified lines into the original
  text. `RevertHunk` and `StageHunk` do the same from code. Each is one change of the document, so one undo step
  undoes it, and a call during the pause after an edit only computes the diff, because its hunk may describe older text.
- **A host can take over the icons.** `HunkActionRequested` is raised before the panel stages or reverts a hunk, with
  the hunk and a `DiffHunkActionKind`. A handler that sets `Handled` performs the action itself, as the
  [change review panel](DocumentViewsGuide.md#reviewing-a-change) does by applying the hunk to a document, and
  the panel leaves its texts alone. `StageHunk` and `RevertHunk` raise nothing. When `IsModifiedReadOnly` is set, a
  revert icon only raises the event, so the panel never rewrites text that the user cannot edit.
- **The editors scroll together.** A scroll of one editor moves the other to the line that faces its first visible
  line, by the line mapping of the diff, so lines that one side added do not push the other side out of step.
- **Inline layout is read-only.** `InlineDiffDocumentBuilder` builds the unified text, with the removed lines of each
  hunk above the added lines, and `InlineDiffLine` says which line of which text each row shows. The user edits in the
  side-by-side layout.
- **The panel configures its editors for the diff only.** `SyntaxHighlighting` sets the highlighting definition of
  `OriginalEditor`, `ModifiedEditor` and `InlineEditor` in one assignment, and `ConfigureEditors` runs one action on
  each of them for the font, the options or a highlighting that is not a definition, such as a TextMate session.
- **The panel is a lookless control.** It creates its three editors itself, so a host configures them with no template, and
  its default template shows each in a content presenter named `PART_OriginalEditorHost`, `PART_ModifiedEditorHost` or
  `PART_InlineEditorHost`. `Layout` is the state, which a WPF template triggers on and an Avalonia theme selects as
  `:inline`. The background and the bar between the editors are the `DiffPanelBackground` and
  `DiffPanelSplitterBackground` keys, and the [theming guide](ThemingGuide.md) says how a host includes the theme and
  overrides a key.

The change markers of an ordinary editor are not part of the panel: `UnsavedChangesTracker` marks the lines that differ
from the saved text with the same line diff, and `ChangeMarkerMargin` draws them.

## Merge view

`MergePanel` of the same two packages merges two edits of one base text, the way the merge editor of Visual Studio
Code does. The incoming side and the current side sit above, the base joins them on request, and the result sits
below:

```csharp
var panel = new MergePanel { ShowBase = true };
panel.Load(baseText, currentText, incomingText); // current is "ours", incoming is "theirs"

panel.ResolutionChanged += (_, e) => saveButton.IsEnabled = e.IsResolved;

panel.GoToNextConflict();
panel.ResolveAtCaret(MergeResolution.AcceptBoth);
string merged = panel.ResultText;
```

- **The result is an ordinary editor.** It starts with the merged text, and a conflict that has no decision shows
  the conflict markers of a text merge. `ResultText` is exactly what the editor shows, so a host that saves while
  conflicts remain saves a file with markers.
- **Four actions settle a conflict.** `Resolve` takes a `MergeResolution`: accept current, accept incoming, accept
  both (current first), or ignore, which writes the base lines. Each is one undo step of the result editor. A
  gutter icon beside a conflict in the incoming or current editor accepts that side, and `ResolveAtCaret` acts on
  the conflict that holds the caret of the result.
- **A manual edit marks the conflict edited.** `MergeSession` follows every change of the result text, so a change
  that removes the conflict markers makes its state `Edited` and counts it as resolved, while text that keeps a
  marker line leaves the conflict open. A change or an undo that restores a rendering the panel knows restores
  that state, and a change outside every conflict settles nothing.
- **The host reads the state, not the editors.** `UnresolvedCount` and `IsResolved` describe the conflicts,
  `GetState` tells how one stands, and `ResolutionChanged` carries the `MergeResult` with its decisions each time
  a state changes. `ResultTextChanged` follows every change of the text.
- **Navigation skips settled conflicts.** `GoToNextConflict` and `GoToPreviousConflict` move the caret of the
  result to the next or previous conflict that has no decision, wrap around the text, scroll the other editors to
  the same conflict, and return `false` once every conflict has a decision.
- **Tints match the diff view.** The current and incoming editors tint the lines and words that each side changed
  against the base, and every conflict is tinted by whether it has a decision. The conflict tints are the keys of
  `EditorResourceKeys` that start with `MergePanel`, and the tints of the sides are the keys of the diff view.
- **The same hooks as the diff view.** `SyntaxHighlighting` and `ConfigureEditors` reach every editor of the
  panel, and the titles above the editors are properties.
- **The panel is a lookless control.** Its default template shows each editor in a content presenter named
  `PART_IncomingEditorHost`, `PART_CurrentEditorHost`, `PART_BaseEditorHost` or `PART_ResultEditorHost`, and the grid
  that holds the sides is `PART_Sides`, whose fifth column holds the base. `ShowBase` is the state, which a WPF
  template triggers on and an Avalonia theme selects as `:show-base`, and the captions are properties that the template
  binds. The background, the bars and the captions are keys of `EditorResourceKeys` that start with `MergePanel`.

The engine-free `MergeSession` in `Nickelony.CodeKit.Editor.Diff` holds the logic of the panel and has no editor,
so a host with another control drives it the same way: show `InitialText`, apply the `DiffEdit` that `Resolve`
returns, and report every other change to `ApplyChange`. The conflicts themselves come from
[`Nickelony.Toolkit.TextDiff`](TextDiffGuide.md#merge-two-edits).

## Deliberate trade-offs

- **Tab columns are UTF-16 based.** `WhitespaceOperations` computes a tab stop from UTF-16 code units, so text
  with wide or zero-width characters is approximated; use host font metrics when a display-accurate column is
  required.
- **`ThemeCatalog` compares names ordinally and case-insensitively** and offers no comparer option, because a
  theme name is an identifier; duplicate names are kept, so keeping names unique and applying display order are
  the host's job.
- **`BookmarkSidecarStore` saves are atomic.** `AtomicFileWriter` of `Nickelony.Toolkit.AtomicFiles` stages the
  numbers in a temporary file beside the sidecar and replaces the sidecar, so a failed write, a crash or a power loss
  leaves the old numbers or the complete new ones.
- **A sidecar save flushes to the device.** The writer flushes the staged file before the replace, so each save
  costs a device flush.
- **A sidecar replace carries part of the old file over.** The replace of an existing sidecar keeps its attributes
  and access control entries on Windows when the file system can merge them, and otherwise saves the content without
  them. It keeps the permission bits on a Unix-like system, and ownership and extended attributes are not carried
  across. [The atomic files guide](AtomicFilesGuide.md#the-replacement-is-a-new-file) owns the rule.
- **Concurrent access to one sidecar is not coordinated.** A reader of a concurrently saved sidecar observes the
  old or the new contents, and two processes that save one sidecar are not coordinated.
- **A blocked save fails after retries.** A save blocked by another process that holds the destination open without
  sharing is reported as a failed operation after a bounded number of retries.
- **A sidecar rename is one step.** It moves the sidecar onto the new name in one step on one volume, so a crash
  leaves the numbers under one name and never under both. Between volumes it writes the new sidecar and then deletes
  the old one.
- **A bookmark key rename is one publish.** `BookmarkWorkspaceStore` moves the key in one publish of its file.
- **`BookmarkWorkspaceStore` publishes its state file the same way.** The saves of one process take turns whichever
  store they go through. A save by another process that changed the file before the publish starts again from the
  new file, and a save by another process during the publish itself is lost.
- **An unreadable state file stays as it is.** A file that does not parse, or that has a `version` this store does
  not know, fails a load and a save, so an older host never destroys what a newer one stored.
- **The asynchronous members move the I/O off the calling thread.** `IBookmarkStore.TrySaveAsync`, `LoadAsync` and
  `TryRenameAsync` have default implementations that run the synchronous member on the thread pool, so an existing
  store needs no change and a store with asynchronous I/O of its own overrides them. `LoadAsync` answers a
  `BookmarkLoadResult` in place of the `out` parameter. `BookmarkTracker.SaveToAsync` reads the numbers when it is
  called and sends them to the store after the earlier saves, so the saves land in the order of the calls, and a failed
  or canceled save does not stop the next one. `RestoreFromAsync` applies the numbers on the calling thread and drops
  them when the editor shows another document by the time the load ends. A host that renames a document waits for its
  pending saves first, because a save that is still in flight stores under the old name.
