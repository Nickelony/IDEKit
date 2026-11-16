# Indentation and line commands

This page owns the indentation of a text and the line commands; the [editor guide](EditorGuide.md) owns the
conventions that apply to them.

## Indentation

`IndentationOperations` builds indentation text, `WhitespaceOperations` converts between spaces and tabs,
`IndentationDetector` guesses what a text indents with, `LineTextOperations.GetLeadingWhitespaceLength` measures
indentation, and `IIndentationPolicy` is where a language supplies its own rules. Only spaces and tabs count as
indentation, as the [editor conventions](EditorGuide.md#editor-conventions) state.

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
