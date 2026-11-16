# Documentation style guide

This guide shows how to write the XML doc comments, inline comments and pages of this repository, with a
reason and a real Before/After pair for each rule. [`AGENTS.md`](https://github.com/Nickelony/Toolkit/blob/main/AGENTS.md#documentation)
owns the principles and the length aims, and this page owns the patterns that apply them.

A doc in this repository has three readers, and each sees a different part of it:

| Reader | Sees | So |
| --- | --- | --- |
| A host developer in the editor | The `<summary>` in member completion, the summary and the current `<param>` in parameter help, and more of the doc on hover, which varies by editor | The summary carries the fact a caller needs at the call site. |
| A reader of the DocFX site | Every element, and the guides | Remarks, exception conditions and lists can carry the detail. |
| A reader of the NuGet page | The package readme only, with no source and no initializer | A readme links each target by its branch URL and shows the call. |

## XML doc comments

### Every public member says what its name does not

Each public and protected member has a `<summary>`, an `<inheritdoc/>` or an `<include>`. A summary that
would restate the name is not deleted but sharpened: it states the unit, the bound, the default, what
`null` means, the wire name, or the concept in plainer terms. A NuGet reader sees the signature and nothing
else, so a fact that the source shows in an initializer or a body is invisible there.

```csharp
// Before (src/CodeKit/Editor/Nickelony.CodeKit.Editor/AutoClosing/AutoClosingPair.cs)
public static AutoClosingPair Parentheses { get; } = new("(", ")");

// After
/// <summary>The pair <c>(</c> and <c>)</c>.</summary>
public static AutoClosingPair Parentheses { get; } = new("(", ")");
```

```csharp
// Before (src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/Keys/KeyStroke.cs)
public KeyModifiers Modifiers { get; }

// After
/// <summary>The modifier keys held with <see cref="Key"/>; <see cref="KeyModifiers.None"/> for a bare key.</summary>
public KeyModifiers Modifiers { get; }
```

A restatement is still a defect. When the parameter name is the whole description, say what the parameter is
for:

```csharp
// Before (src/Toolkit/DragAndDrop/Nickelony.Toolkit.DragAndDrop.Wpf/DragAndDropBehavior.cs)
/// <param name="element">The element.</param>

// After
/// <param name="element">The element whose drops the policy decides.</param>
```

### Open each summary by the kind of member

One opening per kind lets a reader scan a completion list, and the accessors and the type are already in the
signature, so the summary does not repeat them.

| Member | Opening | Example from the tree |
| --- | --- | --- |
| Type | What an instance does or holds, as a verb or a noun phrase | "Scores candidates against one query as a subsequence match ..." (`FuzzyMatcher`) |
| Property or field | A noun phrase, never "Gets" or "Gets or sets" | "The tracked document the change was applied to; never `null`." (`AppliedChange.DocumentUri`) |
| `bool` property | "Whether ...", never "Indicates whether" or "Gets a value that indicates whether" | "Whether the batch was prepared and is ready to apply." (`TextEditPreparationResult.Succeeded`) |
| Delegate property, such as a hook | The call, as a third-person verb | "Returns the current text of the document, ..." (`DocumentSymbolControllerHooks.GetText`) |
| Method | A third-person verb | "Unpins a tab, which moves it to the first place after the pinned tabs of its group." (`EditorLayout.Unpin`) |
| `bool` return | `<see langword="true"/> when ...; otherwise, <see langword="false"/>.` | `FuzzyMatcher.TryMatch` |
| Constructor | "Creates a ... that ...", naming what this overload adds | "Creates a stroke that names its key by character." (`KeyStroke`) |
| Event | "Raised when ..." or "Raised after ..." | "Raised after the lists or the saved point changed." (`UndoHistory.Changed`) |
| Protected hook | "Invoked when ..." or "Invoked after ..." | |
| Dependency or styled property field | "Identifies the <see cref="..."/> dependency property." | `SpacedGrid.RowSpacingProperty` |
| `Dispose` | What it releases or cancels | "Ends the capture without recording an entry when `Commit` did not run." (`UndoCaptureHandle`) |

```csharp
// Before (src/Lsp/Nickelony.Lsp.Provider.Abstractions/LanguageServerFeatureProviderCapabilities.cs)
/// <summary>Indicates whether the server advertises document symbols.</summary>

// After
/// <summary>Whether the server advertises document symbols.</summary>
```

```csharp
// Before (src/Toolkit/Commands/Nickelony.Toolkit.Commands.Surface/CommandSurfaceHooks.cs)
/// <summary>Gets the header of a menu from its path, or <see langword="null"/> to show the last name of the path.</summary>
public Func<string, string?>? GetMenuTitle { get; init; }

// After
/// <summary>Returns the header of a menu from its path, or <see langword="null"/> to show the last name of the path.</summary>
public Func<string, string?>? GetMenuTitle { get; init; }
```

### A summary is one sentence; the rest goes in `<remarks>`

Member completion shows the summary alone, so a second sentence there pushes the first one out of the box and
reads as part of the contract at a glance.

```csharp
// Before (src/Toolkit/Nickelony.Toolkit.TextDiff/DiffResult.cs)
/// <summary>
/// Whether a search stopped at the time budget. The hunks are still correct, but a hunk may cover lines or words that did not change.
/// </summary>

// After
/// <summary>Whether a search stopped at the time budget.</summary>
/// <remarks>The hunks are still correct, but a hunk may cover lines or words that did not change.</remarks>
```

### Write for the caller, not the maintainer

Why a type exists inside the tree is a maintainer fact. It belongs in an inline comment or nowhere, because the
caller reads the summary to decide whether to call.

```csharp
// Before (src/CodeKit/Text/Nickelony.CodeKit.Text/TextOffsetValidation.cs)
/// <summary>
/// Validates offsets and ranges against a document text, so the shared "does this coordinate fit the document" rule and its exception messages live
/// in one place.
/// </summary>

// After
/// <summary>Validates offsets and ranges against a document text or its length.</summary>
```

### State the unit, the default and what `null` means

An options member is read when a host configures it, and a number without its unit forces the reader into the
source. Put the default in the summary after a semicolon, because the summary is what completion shows.

```csharp
// Before (src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox.Avalonia/MessageBoxContent.cs)
/// <summary>The space between two buttons; defaults to <c>8</c>.</summary>

// After
/// <summary>The space between two buttons, in device-independent pixels; defaults to <c>8</c>.</summary>
```

```csharp
// Before (src/Toolkit/Nickelony.Toolkit.NativeIcons/ApplicationIcon.cs)
/// <summary>The theme, context, sizes and SVG of the Linux tree; <see langword="null"/> takes <see cref="IconThemeOptions.Default"/>.</summary>

// After
/// <summary>The theme, context, sizes and SVG of the Linux tree; <see langword="null"/> uses <see cref="IconThemeOptions.Default"/>.</summary>
```

### Each overload says what its parameters add

Parameter help lists the overloads one after another, so a summary that fits every overload helps the reader
pick none of them.

```csharp
// Before (src/Toolkit/Nickelony.Toolkit.FuzzyMatching/FuzzyMatcher.cs)
/// <summary>Scores a candidate that has no description.</summary>
public int Score(string label)

/// <summary>Scores a candidate.</summary>
public int Score(string label, string? description)

// After
/// <summary>Scores a candidate that has no description.</summary>
public int Score(string label)

/// <summary>Scores a candidate by its label and its secondary text, such as a folder path.</summary>
public int Score(string label, string? description)
```

### An implementation inherits its doc

Visual Studio shows an inherited doc for an undocumented override or implementation, but the compiler's XML
file does not carry it, so a NuGet reader in another editor sees nothing. Write `<inheritdoc/>`, and add a
`<remarks>` only for what this implementation adds.

```csharp
// After (src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/Coordination/DocumentViewCoordinator.cs)
/// <inheritdoc/>
public Task<DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>> DiscardAsync(
```

### An exception names its condition; three or more conditions are a list

An `<exception>` reads as if "if" stood before it, as the .NET API docs write it. A condition list in one
sentence hides the case the reader is debugging, so three or more conditions become a bulleted list.

```csharp
// Before (src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/Layout/EditorLayout.cs)
/// <exception cref="ArgumentException">
/// The arrangement cannot be read: a node is both a group and a split or neither, a split has fewer than two children or sizes
/// that do not match them, a group or an area id is named twice, an id is empty, or the main area has bounds. The layout stays as it was.
/// </exception>

// After
/// <exception cref="ArgumentException">
/// The arrangement cannot be read, and the layout stays as it was:
/// <list type="bullet">
/// <item><description>A node is both a group and a split, or neither.</description></item>
/// <item><description>A split has fewer than two children, or sizes that do not match them.</description></item>
/// <item><description>A group id or an area id is named twice, or an id is empty.</description></item>
/// <item><description>The main area has bounds.</description></item>
/// </list>
/// </exception>
```

### Parallel facts in `<remarks>` are a list

Three or more facts that stand alone, such as outcomes, cases or fallbacks, read faster as a list. Each item
is a complete sentence that opens with its condition or its value, and no item ends on a semicolon or
completes the sentence above it.

```csharp
// Before
/// The block then takes the target indentation, which is:
/// </para>
/// <list type="bullet">
/// <item>the whitespace before the caret, when only whitespace precedes the caret on its line;</item>
/// <item>the indentation of the line, when code precedes the caret;</item>
/// <item>
/// at the start of a line, the indentation of the line that the block pushes down when the paste ends with a line break, otherwise the indentation
/// that <see cref="PasteReindentRequest.IndentationPolicy"/> gives the line, otherwise the indentation of the line above.
/// </item>
/// </list>

// After (src/CodeKit/Editor/Nickelony.CodeKit.Editor/Indentation/PasteReindentPlanner.cs)
/// The block then takes a target indentation that depends on the caret:
/// </para>
/// <list type="bullet">
/// <item><description>When only whitespace precedes the caret on its line, the target is that whitespace.</description></item>
/// <item><description>When code precedes the caret, the target is the indentation of the line.</description></item>
/// <item>
/// <description>
/// At the start of a line, the target is the indentation of the line that the block pushes down when the paste ends with a line break;
/// otherwise, the indentation that <see cref="PasteReindentRequest.IndentationPolicy"/> gives the line; otherwise, the indentation of
/// the line above.
/// </description>
/// </item>
/// </list>
```

`LatestRequestGate` shows the outcome form that a reader scans by value: each item opens with its
`<see cref="RequestOutcome.Completed"/>` and says when the operation returns it.

### Use the markup that renders everywhere

DocFX parses a comment as Markdown, and the editor tooltip does not, so Markdown syntax in `///` shows as raw
marks in the editor.

| Element | Use it for | Editor tooltip | DocFX site |
| --- | --- | --- | --- |
| `<see cref="..."/>` | A type or member of the code | A link | A link |
| `<see langword="..."/>` | A C# keyword | Keyword style | Keyword style |
| `<c>...</c>` | A literal value, a wire name, a file name or a key | Code font | Inline code |
| `<para>` | A second fact that depends on the first one | A paragraph break | A paragraph |
| `<list type="bullet">` with `<item><description>` | Three or more facts that stand alone | Bullets | A bulleted list |
| `<list type="number">` | Steps that happen in order | Numbers | A numbered list |
| `<list type="table">` | Values that share fields | Not documented to render as a table | A table |
| `<code>` in `<example>` | A short call on an entry-point type | Varies by editor | A code block |

- Write a list item as `<item><description>...</description></item>`: DocFX drops loose text from an item
  that has a `<term>`, and from every item of a table.
- Give each list a `type`, because DocFX drops the items of a list without one.
- Leave `<b>`, `<i>` and `<br/>` out: a `cref` already marks the term a list item leads with, and a list or a
  `<para>` gives the structure that a forced line break would fake.
- Write `` ` `` and `**` only inside `<c>`, where they are literal text, as `GitIgnoreFilter` does for `<c>**</c>`.

### A wall of remarks becomes a list or a link

A passage past the remarks aim of AGENTS.md is a page topic. Keep each fact, turn the ones that stand alone
into list items, and move the walk-through to the guide that owns it.

```csharp
// Before (src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/Review/ChangeReviewSession.cs): three <para>
// blocks of about 300 words, which begin "A change runs from a before text to an after text, and the hunks between
// them are the pending hunks."

// After
/// <summary>Lets the user accept or reject the hunks of a change to one or more tracked documents, and applies the decisions.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A proposal is a change the document does not hold yet. Accepting a hunk replaces the document with its text plus that hunk through
/// <see cref="IDocumentViewCoordinator.ReplaceAsync"/>, so every view follows and an editor records one undo step. Rejecting a hunk takes it
/// out of the proposal and leaves the document alone.
/// </description>
/// </item>
/// <item>
/// <description>
/// An applied change, such as a write of another program to the file of an open document, is a change the document holds already. Accepting
/// a hunk leaves the document alone, and rejecting one restores the earlier lines of that hunk in one undo step.
/// </description>
/// </item>
/// <item>
/// <description>
/// Before each action, the views publish their edits. A document that changed since the review last read it is diffed again, and the action
/// does nothing and reports <see cref="ChangeReviewOutcome.Rebased"/>, so a hunk never lands on text it was not computed for.
/// </description>
/// </item>
/// <item><description>The actions run one at a time and are safe to call from any thread.</description></item>
/// </list>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsHistoryGuide.md#reviewing-a-change">reviewing a change</see>
/// section covers typed text inside a hunk, a renamed document and a closed one.
/// </remarks>
```

The After moves a fact to the guide only when the guide states it; a fact that no home holds stays on the
member.

## Prose in comments and pages

### Keep the subject and the verb

A sentence cut below its subject and verb saves a word and costs the reader a second pass.

```csharp
// Before (src/Toolkit/DragAndDrop/Nickelony.Toolkit.DragAndDrop/Adapters/DropZoneCalculator.cs)
/// <returns>The placement; over empty space the top level.</returns>

// After
/// <returns>The placement, which is the top level when the pointer is over empty space.</returns>
```

```csharp
// Before (src/Toolkit/Nickelony.Toolkit.FileOperations/FileConflict.cs)
/// <param name="DestinationPath">The path that is taken.</param>

// After
/// <param name="DestinationPath">The path that another item already holds.</param>
```

### Break an "of" chain with a possessive or a compound noun

More than two links of "of" in one noun phrase make the reader parse from the end. A possessive or a
compound noun reads left to right.

```csharp
// Before (src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia/DockedPanel.cs)
/// <summary>The text of the tab of the panel.</summary>

// After
/// <summary>The text of the panel's tab.</summary>
```

```markdown
<!-- Before (src/Toolkit/Nickelony.Toolkit.FuzzyMatching/README.md) -->
a subsequence matcher with the scoring of the quick open of VS Code, the word matcher of its command palette,
and an approximate matcher that tolerates a typo.

<!-- After -->
a subsequence matcher scored like VS Code's Quick Open, the word matcher of its Command Palette, and an
approximate matcher that tolerates a typo.
```

### Use the plain verb

A coined sense of a common verb, such as "takes" for "references" or "uses", reads as a typo to a reader who
has not learned it.

```markdown
<!-- Before (docs/UndoGuide.md) -->
so an application with no code editor and no command runner takes it alone.

<!-- After -->
so an application with no code editor and no command runner can use it alone.
```

### Use commas for the flow

- Write the serial comma before the last item of three or more: "LF, CRLF, and lone CR".
- Put a comma after an opening clause or phrase of more than a few words: "Before each action, the views
  publish their edits."
- Set off a clause that adds a fact with a comma and "which", and keep a clause that picks the thing out
  without a comma and with "that".
- Set off an aside with commas or parentheses, or move it into its own sentence. A pair of " - " marks around
  an aside reads as two breaks.

```markdown
<!-- Before (docs/ClientGuide.md) -->
The stateful provider machinery - tracked documents, the operation scheduler, workspace watching, response
mapping, and semantic-token decoding - lives in `Nickelony.Lsp.Provider`.

<!-- After -->
`Nickelony.Lsp.Provider` holds the stateful provider machinery: tracked documents, the operation scheduler,
workspace watching, response mapping, and semantic-token decoding.
```

### Use one word for one concept

"The user" is whoever works at the keyboard, and "the host" is the application code that calls the library. A
second word for either makes the reader ask whether a second party exists.

```csharp
// Before (src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/Layout/EditorTab.cs)
/// Whether the next preview tab opened in the group replaces this tab, which holds the document a person looked at without choosing to keep it.

// After
/// Whether the next preview tab opened in the group replaces this tab, which holds the document the user looked at without choosing to keep it.
```

## Inline comments

### Say why, not what the next line does

A comment that names the fields below it repeats their names, and it goes stale first.

```csharp
// Before (src/Toolkit/Nickelony.Toolkit.FileWatching/Watching/FileWatcher.cs)
// Watcher registration state.
private readonly string _rootFolderPath;

// After
private readonly string _rootFolderPath;
```

A measurement that justifies a constant is the model: it names what it counts, so the next reader can measure
again.

```csharp
// src/Toolkit/Nickelony.Toolkit.AtomicFiles/FileHolderLocator.cs
// The Restart Manager answers a hundred files in about 25 ms and three thousand in about a second, so a folder is asked about a bounded number.
private const int MaxFiles = 200;
```

### Write a full sentence about the code it sits on

A comment that points at another member makes the reader leave the line to understand it. State why this line
is correct, and name the other member only as its source.

```csharp
// Before (src/Lsp/Nickelony.Lsp.Provider/Mirroring/MirroredDocumentSynchronizer.cs)
// Already invalidated by the send-site catch inside the per-document lane; see
// SynchronizeLatestDocumentAsync. A disposal race needs no unavailable transition.
if (!_context.Disposal.IsDisposed)
    _lifecycle.MarkConnectionUnavailable();

// After
// The send-site catch of SynchronizeLatestDocumentAsync has invalidated the document already, so this catch only
// marks the connection unavailable, and skips that during disposal, which needs no transition.
if (!_context.Disposal.IsDisposed)
    _lifecycle.MarkConnectionUnavailable();
```

```csharp
// Before (src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf/AvalonDockEditorTarget.cs)
// The share of a child as a number in one scale, which a child with a fixed length does not have, so the snapshot reads equal shares for it.
private static double ShareOf(ILayoutDocumentPane child, bool isColumns)

// After
// Returns the share of a child on one scale. A child with a fixed length has none, so the snapshot gives it an equal share.
private static double ShareOf(ILayoutDocumentPane child, bool isColumns)
```

### A long comment wants a name or a page

A comment run past the inline aim of AGENTS.md usually explains a step that a well-named private method
would carry, or a design that a guide owns. Extract the method, or move the design and keep one line with the
link.

## Pages

### Lead with what the subject does, then the call

A page opens with one sentence on what the package does, then the install command and a runnable example,
then the detail. The [undo guide](UndoGuide.md) is the model: a sentence, `dotnet add package`, and one short
block that records a group and undoes it.

### Pick the form by how the facts relate

| The facts | The form |
| --- | --- |
| Stand alone and read in any order | A bulleted list |
| Happen in order | A numbered list |
| Share the same fields, such as a value and its effect | A table |
| Depend on each other through "because", "so" or "unless" | A short paragraph |
| Describe behavior a reader could misread | A Before/After example |
| State a failure mode the reader must not miss | A callout |

### Give the bullets of one list one shape

A bold lead-in takes one of two shapes, and a list keeps the shape it starts with:

- **The term as the subject** of a sentence that defines it, for reference facts: "**Offsets** are zero-based
  UTF-16 code-unit indexes".
- **A claim as a whole sentence**, followed by its explanation, for reasons and trade-offs: "**Pairs
  multiply.** The host keeps one pair per mode alive".

A label with a colon, such as "**Parameter vocabulary**:", is a fragment, so it takes neither shape.

```markdown
<!-- Before (docs/TextGuide.md, three shapes in one list) -->
- **Offsets** are zero-based UTF-16 code-unit indexes, so a surrogate pair counts as two units.
- **Line lengths and end offsets exclude the terminator.** LF, CRLF, and lone CR terminate a line, and CRLF
  counts as one terminator.
- **Parameter vocabulary**: a raw text operand is `text`, a line's content is `lineText`, and a whole
  document passed to a formatter is `content`.

<!-- After -->
- **Offsets** are zero-based UTF-16 code-unit indexes, so a surrogate pair counts as two units.
- **Line lengths and end offsets** exclude the terminator. LF, CRLF, and lone CR terminate a line, and CRLF
  counts as one terminator.
- **Parameter names** follow one vocabulary: a raw text operand is `text`, a line's content is `lineText`, and
  a whole document passed to a formatter is `content`.
```

- A list holds two to about seven items; a longer one becomes a table or splits under subheadings.
- A list item holds one fact. An item that needs a second paragraph is a subsection.
- An item never completes the sentence that introduces the list, and no item ends on a semicolon.

### Mark a failure mode with a callout

A DocFX callout stops a skimming reader at the one fact that breaks a host. Use at most one per section, and
never in a package readme, because NuGet does not render the callout syntax.

```markdown
<!-- Before (docs/ShellIntegrationGuide.md) -->
- **A rewrite invalidates an Authenticode signature.** Sign the executable after the replacement.

<!-- After -->
> [!WARNING]
> A rewrite invalidates an Authenticode signature, so sign the executable after the replacement.
```

### Split a page by task when it stops being one sitting

A page past the page aim of AGENTS.md is read in parts or pasted into a summarizer. Split it where a reader's
task changes, such as setup, a feature area and troubleshooting, and keep one page as the entry point that
links the rest.

### Link each target where it is published

The DocFX site publishes `docs/`, and NuGet shows a package readme outside the repository.

```markdown
<!-- Before -->
The [editor sharing guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorSharingGuide.md)
owns shared source, and [CONVENTIONS.md](../CONVENTIONS.md) owns naming.

<!-- After -->
The [editor sharing guide](EditorSharingGuide.md) owns shared source, and
[CONVENTIONS.md](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md) owns naming.
```

### Break a hand-wrapped line at a clause end

```text
// Before
Cancellation is observed before a file-system mutation starts
, so a `Canceled` result means the file was not written, moved, or deleted.

// After
Cancellation is observed before a file-system mutation starts,
so a `Canceled` result means the file was not written, moved, or deleted.
```

## Verify

```powershell
dotnet test .\Nickelony.slnx --filter TestCategory=Repository
```

- `DocumentationGuardTests` fails the run on a banned phrase or a British spelling, and it reads this page
  without its fenced blocks, so a Before example can quote the phrase that its After fixes.
  `DocumentCommentGuardTests` fails it on `///` markup that does not render. `DocumentationReportTests`
  reports the runs past an aim without failing, and `SummaryReportTests` lists the summaries that repeat their
  member's name; to list them, run `--filter TestCategory=RepositoryReport` with
  `--logger "console;verbosity=detailed"`.
- Rewording a `///` block can trip `warning ZA0901`, the documentation layout rule. Re-wrap the block by hand
  until the build stops reporting it.
- No formatter touches Markdown, so a readme or a guide is wrapped by hand, and the guard checks its wording
  but not its facts or its links.
