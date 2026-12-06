# Indentation and line commands

This page owns the indentation of a text and the line commands; the [editor guide](EditorGuide.md) owns the
conventions that apply to them.

## Indentation

`IndentationOperations` builds indentation text, `WhitespaceOperations` converts between spaces and tabs,
`IndentationDetector` guesses what a text indents with, `LineTextOperations.GetLeadingWhitespaceLength`
measures indentation, and `IIndentationPolicy` is where a language supplies its own rules. Only spaces and
tabs count as indentation, as the [editor guide](EditorGuide.md#editor-conventions) states.

- **A policy returns an `EnterAction`, relative to the line above.** `Indent` and `Outdent` move the new line
  one unit from the indentation of the line above, `None` keeps it, and the strategy replaces the leading
  whitespace of the line with the result. `LeaveUnchanged` leaves the line untouched, whether a line break created it or
  a range is re-indented, so a policy returns it for a line inside a multi-line literal. A strategy whose host turns
  smart indentation off applies `EnterAction.None` itself and does not ask the policy, so a policy needs no check
  for it.
- **`AppendText` and `IndentOutdent` apply only to a line that a line break created.** `AppendText` goes after
  the indentation of the new line, and a policy sets it on a preset, as in
  `EnterAction.None with { AppendText = " * " }`. `IndentOutdent` moves the text after the caret to a further
  line at the indentation of the line above, as between `{` and `}`.
- **A range that is re-indented applies the indentation alone.** It ignores `AppendText`, and `IndentOutdent`
  counts as `None` there, because the text of the line ends up on the outdented line.
  `IndentationOperations.ApplyEnterIndent` computes the indentation of the new line.
- **Truncation is by length, not by match.** `TruncateIndentationByUnitLength` removes as many trailing
  characters as the unit has, so a tab unit removes one character from two spaces. An empty unit removes one
  character, and the removal never exceeds the indentation. An outdent that works in columns computes its own
  result.
- **A non-positive size or level does not throw.** `CreateIndentationUnit` falls back to a fixed width when
  spaces are requested with a non-positive size, and `BuildIndentation` returns the current indentation
  unchanged for a non-positive level.
- **A detection reports its two halves apart.** `IndentationDetector.Detect` follows the guess of VS Code.
  `IndentationDetection.InsertSpacesDetected` and `SizeDetected` say whether the text showed the style and the
  size, or whether the defaults supplied them. The defaults are parameters, not process state, and [how
  detection votes](#how-detection-votes) gives the evidence each half needs.
- **A size is guessed whenever the style is spaces.** The style can be the default, so a text that shows its
  size but not its style gets a detected size with the default style.
- **A conversion of the indentation leaves the rest of the line alone.** `ConvertIndentationToSpaces` converts
  the tabs of the leading whitespace only, so a tab inside a string or after code stays, while `ExpandTabs`
  expands every tab.
- **A resize works on spaces.** `ResizeIndentation` gives each whole level the new size and keeps a remainder
  that is not a whole level, and it leaves a line whose leading whitespace holds a tab as it is.
- **A plan converts a snapshot without copying it.** `IndentationConversionPlanner` returns a plan whose `Edits` hold one edit per line whose
  leading whitespace changes, by the same rules as `WhitespaceOperations`, so a binding applies a conversion
  as one batch.
- **A conversion leaves the text of a literal alone.** The leading whitespace of a line inside a multi-line
  string, a heredoc or a preformatted element is part of that text. The plans that take an
  `IndentationConversionOptions` keep the lines of its `LiteralLineNumbers`, which are one-based, and
  `IndentationConversionPlan.KeptLineCount` counts them.
- **A host names the literal lines.** Only the language layer knows where a literal is, so the TextMate
  session finds the lines inside the strings of a grammar, and a language that its grammar does not cover
  supplies its own set.
- **A language whose blocks are its indentation can refuse.** With `BlockWords` set, the two tab conversions
  return a plan without edits and with `BlockAtRiskLineNumber` when a line could move into another block.
- **A tab can move a line into another block.** A reader such as the tokenizer of Python counts a tab as eight
  columns, so a line whose indentation holds a tab is at risk when the editor's tab is wider than eight
  columns, or narrower with a tab after a space. A conversion to tabs puts whole tabs in front of the
  remaining spaces, so a line that opens a block at part of a level is at risk too.
- **A literal line and a resize never move a line into another block.** A literal line is no block's, and a
  resize changes no block.
- **A caret can keep its column through a conversion.** `IndentationCaretMapper.MapOffset` maps an offset
  inside a replaced indentation to the visual column of the old text, counting a tab up to its next stop. It
  maps an offset outside every replaced indentation as `PreparedTextEdits.MapOffset` does. A column inside a
  tab of the new indentation stops before that tab.
- **A size is bounded.** `IndentationOperations.MaxSize` is the limit of the engines' own indentation size.
  `WhitespaceOperations`, `IndentationConversionPlanner` and `IndentationDetector` reject a larger size or a
  non-positive one, while `CreateIndentationUnit` takes any size.
- **A pasted block of lines moves to the indentation of its place.** `PasteReindentPlanner` reads a
  `PasteReindentRequest`, which holds the text after the paste and the range the paste inserted, and edits the
  leading whitespace of the pasted lines only. The lines keep their indentation relative to each other. Their
  common base is the shallowest of the lines after the first, and the first line too when it starts with
  whitespace.
- **The block takes its target from the caret.** When only whitespace comes before the caret on its line, the
  target is that whitespace. When code precedes the caret, the target is the indentation of the line. At the
  start of a line, the target is the indentation of the line that the block pushes down when the paste ends
  with a line break, otherwise the answer that `PasteReindentRequest.IndentationPolicy` gives the line,
  otherwise the indentation of the line above.
- **A line that the policy answers with `LeaveUnchanged` stays as it is.** A paste of one line and blank lines stay as
  they are. The new indentation is written in the style of `PasteReindentRequest.IndentationUnit`.
- **A block copied from mid-line takes its base from its later lines.** Such a block starts at its first
  non-whitespace character, and its later lines are all deeper than its first line, as a header copied without
  its closer is. It takes the shallowest of those later lines as its base, because the text does not say how
  deep its first line was.

### How detection votes

- **Each line pair votes for a size.** Each line's leading whitespace is compared with that of the previous
  non-blank line, and the line pairs vote for the size of one level. The detector reads only the first
  `IndentationDetector.MaxScannedLines` lines of a text.
- **A line indented by one space counts for neither style, because it can be an alignment.**
- **The style follows the majority of lines.** The style is tabs when more lines indent with tabs than with
  spaces. It is spaces when more lines indent with spaces than with tabs, and there are at least two such
  lines. A tie shows neither style, so the default supplies it.
- **The size needs two votes.** It is guessed whenever the style is spaces, whether detected or default. A tab
  text keeps the default size, which is the width of a tab.
- **Candidates are tried in order.** The candidates are 2, 4, 6 and 8 first, then 3, 5 and 7, and a tie goes
  to the candidate that comes first. A size of 2 wins over a size of 4 when 2 has at least two thirds of the
  votes of 4.
- **An alignment does not vote.** A line pair that aligns after a comma does not vote, unless the default is
  spaces of that size, because the alignment says nothing about the size of a level.

## Line commands

`LineEditPlanner.TryPlan` plans the commands of `LineEditKind` over a snapshot, the selection and the
collapsed fold ranges. It returns a `LineEditPlan`, which holds the edits and the caret and selection to apply
after them. The commands duplicate, move, join, delete, sort, reverse, deduplicate and trim lines, insert a
line above or below, delete to the end of a line, convert case, and swap characters and words.

- **A command acts on the lines the selection touches.** A selection that ends at the start of a line leaves
  that line out, and a collapsed selection acts on the caret's line. `DeleteToLineEnd`, the swaps and the case
  commands do not act on lines.
- **A collapsed fold counts as one line.** `LineEditRequest.FoldedRanges` names the folds. A block that
  reaches into one takes the whole fold, a move steps over a whole fold, and a sort, a reversal and a
  deduplication handle a fold as one unit.

### Moving, joining and inserting lines

- **A move keeps the block's text and terminators.** The planner deletes the line that a move steps over and
  inserts it on the other side of the block, so the block keeps its own text. A move keeps the terminator of
  every line it moves, and a text without a final terminator stays without one.
- **A copy takes the terminator of the block's last line**, otherwise the nearest earlier one, otherwise
  `LineEditRequest.FallbackLineTerminator`, otherwise `Environment.NewLine`.
- **A join drops the indentation of the joined line and adds one space** unless a side is empty or the left
  side ends with whitespace. A line of whitespace only joins as nothing, and the caret lands on the last
  junction.
- **A delete keeps the column.** The caret goes to the line that took the block's place, at the same column or
  at its end. A block that ends the text takes the terminator before it, so no empty last line remains.
- **A new line takes the indentation of the line it starts beside.** `InsertLineBelow` starts the line below
  the last line that the selection touches, and `InsertLineAbove` starts the line above the first one. The
  caret lands on the new line.
- **A new line can take the answer of a policy.** With `LineEditRequest.IndentationPolicy` and
  `IndentationUnit`, the policy answers as it does for a line that a line break creates after the line above
  the new one. A line below `then` is indented a level deeper, and the `AppendText` of the answer starts the
  new line. Without them, or after a `LeaveUnchanged`, the new line copies the indentation of the line beside it.
- **`DeleteToLineEnd` acts from the caret.** It removes the text up to the end of the line, or the line break
  when the caret is at the end of the line, so the next line joins it, and the selection plays no part.

### Sorting, reversing and removing repeats

- **A sort or a reversal moves the text and leaves the terminators in place.** A text without a final
  terminator stays without one, and a mixed text keeps the terminator that follows each position. The
  selection becomes the lines that the command acted on.
- **A sort compares lines by UTF-16 code unit.** `SortLinesAscending` and `SortLinesDescending` compare lines
  ordinally, so a capital sorts before a lower case letter, and equal lines keep their order.
- **`RemoveDuplicateLines` keeps the first of each line.** It compares the whole line with its whitespace and
  removes each repeat with its terminator. A run of repeats that ends the text takes the terminator before it,
  so no empty last line remains.
- **`TrimTrailingWhitespace` removes the spaces and tabs that end each line.** Other Unicode whitespace stays,
  as it does for `TrimTrailingWhitespaceFormatter`, and a caret inside the removed whitespace moves to the new
  end of its line.

### Case and swaps

The case commands act on the selected text, or on the word at the caret when nothing is selected.
`TransposeCharacters` and `TransposeWords` act from the caret, stay on its line, and leave the caret after the swapped
pair.

- **`ToggleCase` changes the case of the text.** A word is letters, digits and underscores. The text becomes
  upper case, or lower case when it is upper case already.
- **The convert commands split a phrase into words.** `ConvertToTitleCase`, `ConvertToCamelCase`,
  `ConvertToSnakeCase` and `ConvertToKebabCase` split a phrase into the words that
  `IdentifierOperations.FindWordParts` reports, set the case of each word, and join the words in the style of
  the command. So `HTMLParser` becomes `html_parser`, and `my var` becomes `myVar`.
- **A phrase is letters and digits that other characters may join.** Underscores, hyphens, spaces and tabs may
  join a phrase. Each line of a selection converts on its own, and every other character stays and ends the
  phrase. Underscores and hyphens that start or end a phrase stay, and a caret in a word stays among the same
  letters.
- **`TransposeCharacters` swaps the characters around the caret.** It swaps the characters before and after the
  caret, or the last two characters of the line when the caret ends it. A surrogate pair counts as one
  character.
- **`TransposeWords` swaps the word at the caret with the next word.** It swaps the word at the caret, or the word
  before it, with the next word of the line. When no word follows, it swaps the last two words instead.

### Results

- **A command that changes nothing reports `false`.** That covers a move above the first line or below the
  last, a join on the last line, a delete in an empty text, a delete to the end of the text, a toggle or a
  conversion of text that has no letter to change, a sort of lines that are in order, a deduplication with no
  repeat, a trim with no trailing whitespace, and a swap with no pair.
- **The set of commands can grow.** `LineEditKind` is open to new members, so a host that switches over it
  keeps a default branch, and `TryPlan` plans every member that the release defines.
