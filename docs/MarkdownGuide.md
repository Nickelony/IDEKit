# Markdown guide

`Nickelony.CodeKit.Markdown.Wpf` (WPF) and `Nickelony.CodeKit.Markdown.Avalonia` (Avalonia) render
Markdown inside an editor for a host. Both are a static facade over the neutral `Nickelony.CodeKit.Markdown`
package (the Markdig parse and the engine-neutral content model) and emit that model into their engine's
controls.

The wiring reads the same in either binding; the divergences are noted where they are real. The tier model
is in the [editor binding guide](EditorBindingGuide.md), and the shared-source rules are in the
[editor sharing guide](EditorSharingGuide.md). The hover tooltip of
[`SampleHover`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Hover/SampleHover.cs) renders its content with the facade,
and so does the completion tooltip of
[`SampleCompletion`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Completion/SampleCompletion.cs), through
`CompletionPresenterHooks.BuildMarkdownContent`.

## What renders

The parser is a deliberately narrow Markdig pipeline: CommonMark plus pipe tables (with GFM column alignment),
strikethrough, autolinks, task lists, and footnotes. HTML entity references are decoded to their characters.
CommonMark soft line breaks render as spaces and hard breaks as line breaks. Raw HTML (block and inline, for
example `<br>`) is not interpreted and renders as literal text, so authored content is never dropped.

A task-list item shows a ballot box glyph (checked or unchecked) at the start of its first paragraph. A
bulleted list whose items are all tasks shows no bullet, because the glyph is the marker, and any other list
keeps its markers. The glyph is display only: it takes no focus and no input, and clicking it changes nothing.

A footnote reference shows its number in superscript digits, numbered in the order the references appear. The
definitions follow a thematic break at the end of the document as an ordered list with the same numbers. A
reference is display text and does not move to its footnote, a definition has no back reference, and a
definition that no reference uses is left out.

Extensions left disabled render as literal text: mathematics, definition lists, custom containers, and the
subscript, superscript, marked, and inserted emphasis variants. An image whose alt text is empty renders a
muted placeholder showing the image target (or `ImagePlaceholderText`, `image` by default, when the target is also empty)
instead of nothing.

The model keeps `MarkdownDocumentModelBuilder.MaxNestingDepth` levels of nested blocks and inlines. Content
nested deeper becomes the plain text it holds, because a walk or an emitter that recursed once per level would
overflow the stack on a hostile hover or chat answer, and a stack overflow cannot be caught. Markdig refuses
some shapes earlier, such as deep lists, and that failure falls back to plain text as described under
[failure handling](#failure-handling-and-logging).

## The content model

`Nickelony.CodeKit.Markdown` is public API, so a host can render Markdown into its own toolkit instead of the
bindings' controls. `MarkdownDocumentModelBuilder.Build` parses the text into a `MarkdownDocumentModel`: a
list of `MarkdownBlock` records, each holding `MarkdownInline` records where it carries text. The model types
sit in `Nickelony.CodeKit.Markdown.Model` and the render plan in `Nickelony.CodeKit.Markdown.Planning`, while the
theme, the options and the pipeline stay in `Nickelony.CodeKit.Markdown`. The API reference lists the record
types.

```csharp
MarkdownDocumentModel model = MarkdownDocumentModelBuilder.Build(markdown, supportedSchemes);

foreach (MarkdownBlock block in model.Blocks)
{
    switch (block)
    {
        case MarkdownHeading heading:
            // heading.Level, heading.Inlines
            break;

        case MarkdownCodeBlock code:
            // code.Language, code.NormalizedCode
            break;

        default:
            // A node type of a later release lands here: show block.SourceText when it is set, or skip the block.
            break;
    }
}
```

A host emitter walks block nodes and inline nodes. The sample's
[`MarkdownHeadingScanner`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/DocumentSymbols/MarkdownHeadingScanner.cs)
is a walk of this kind: it lists the headings of a file, which the outline and the folds read. The list item, the
table row and the table cell are records of their own and not blocks:

- **Blocks.** `MarkdownParagraph`, `MarkdownHeading`, `MarkdownCodeBlock`, `MarkdownQuote`, `MarkdownThematicBreak`,
  `MarkdownList` and `MarkdownTable`. A list holds `MarkdownListItem` records, a table holds `MarkdownTableRow` records of
  `MarkdownTableCell` records, and an item or a cell holds blocks again.
- **Inlines.** `MarkdownText`, `MarkdownCodeSpan`, `MarkdownLineBreak` for a hard break, `MarkdownEmphasis` for bold,
  italic or strikethrough, `MarkdownLink`, and `MarkdownFootnoteReference`.
- **Other inlines.** `MarkdownSpan` for a plain container such as the alt content of an image,
  `MarkdownImagePlaceholder` for an image whose alt text is empty, and `MarkdownTaskCheckbox` at the start of a task
  item's first paragraph.

The node types are open: a later release can add one, so a `switch` over blocks, inlines or the nodes of the
render plan keeps a default branch, as the [growth routes](ArchitectureEvolutionGuide.md#growth-routes) say.

A code block's `NormalizedCode` is the text to show: it has line feeds only and no final line feed, whereas
`Code` holds the source text. Every block also carries the `SourceText` it was parsed from, except the thematic
break and the list that hold a document's footnotes.

The model carries no brush, font size, or layout value, so the host's renderer resolves those from its own
theme. A link's `OpenableUri` is set only when its scheme is in `supportedSchemes`. The measurements the
bindings share, such as list indentation and table padding, are decided by `MarkdownRenderPlanner`, which the
bindings read, and the plan it returns carries the resulting values.

## Code blocks

Fenced and indented code renders as a read-only editor with syntax highlighting.

The fence name is resolved in order:

1. It tries the definition name with the supplied casing.
2. It tries the registered definition names, matched case-insensitively.
3. It tries a file extension.
4. It looks in the `HighlightingAliases` map, which is empty by default.

A fence name the engine does not know (for example `json5`) is highlighted only when the host supplies a
mapping; names and extensions the engine already knows (for example `cs`, `js`, `python`, or `javascript`) need no
alias. `cs` and `js` resolve through their file extensions, and `python` and `javascript` match the `Python` and
`JavaScript` definition names case-insensitively. Definitions the engine does not ship
(for example Lua or TypeScript) must be host-registered or supplied through the custom highlighting installer
(see [Theme and options](#theme-and-options)).

`CreateCodeBlockEditor` is available for embeddable code content. The displayed text has its line endings
normalized to line feeds and only its single conventional final terminator removed, so authored trailing blank
lines are preserved.

```csharp
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Markdown.Wpf;
using Nickelony.CodeKit.Markdown;

var options = new MarkdownRenderOptions
{
    // csx is neither a definition name nor an extension the engine knows, so the alias names the C# definition.
    HighlightingAliases = new Dictionary<string, string> { ["csx"] = "C#" },
};

TextEditor editor = MarkdownRenderer.CreateCodeBlockEditor("csx", "Console.WriteLine(1);", MarkdownRenderTheme.Default, options);
```

The Avalonia binding returns its own `TextEditor` from the `Nickelony.CodeKit.Markdown.Avalonia` namespace.

Rendered blocks are measured with the editor's own text view, clamped to `MaxVisibleCodeBlockLines`, and
scroll (or clip when scrolling is disabled) beyond that. Code blocks take no keyboard focus unless
`CodeBlockFocus` allows it, and mouse selection and drag-and-drop are suppressed unless
`AllowCodeBlockSelection` is enabled.

## Presentation

`CreateContent` returns tooltip-shaped elements that are passive by default: not focusable, not selectable,
with code blocks suppressing mouse selection and drag-and-drop. `AllowContentInteraction` opts the rendered
content into text selection and keyboard-reachable hyperlinks, and `AllowCodeBlockSelection` opts code blocks
into mouse selection and drag-and-drop.

Inline code is a bordered chip while the content is passive. The chip is an embedded control, so it lies
outside the text range of its paragraph. With `AllowContentInteraction` on, inline code is a run of the
paragraph in the code font on the code background, without the border, so select-all and copy include it.

`CreateContentTree` returns the rendered content for a host that presents it in its own container. The
plain-text fallback is always passive, and a code block is an embedded control, so its text is outside the
document's selection range.

`CreatePlainTextContent` shows its content literally, without parsing it as Markdown. It returns the viewer
that the plain-text fallback uses, so it is always passive too.

### Per-binding presentation

The emission of the neutral model is toolkit-specific. The WPF binding maps the model onto WPF block and
inline elements, and its `CreateContentTree` returns a `FlowDocument`.

The Avalonia binding has no document model, so it builds a native control tree (the standalone
`CreateContentTree` returns a block panel). Tables, quotes, and lists emit as a `Grid`, a `Border` with a
left bar, and a `StackPanel` of marker-and-content rows; an inline hyperlink is hosted in an
`InlineUIContainer` as a small `TextBlock`-derived control, because Avalonia has no inline hyperlink. The control
reports the hyperlink role with its text as the name, as the WPF `Hyperlink` does, and an invoke from assistive
technology opens an openable link like a pointer press.

A code block is an AvaloniaEdit `TextEditor`, and in a `Popup` without a logical parent it renders as an empty
frame. The hover and signature-help presenters of the language-features binding give their popup the text area
as its logical parent. A host that shows the content in a popup of its own does the same through
`ISetLogicalParent.SetParent`.

## Theme and options

`MarkdownRenderTheme` and `MarkdownRenderOptions` are types of `Nickelony.CodeKit.Markdown`, so one theme and
one options value serve every binding and a host that targets both builds them once.

`MarkdownRenderTheme` controls font families, sizes, colors, flow direction, and block spacing. Numeric
values are validated on assignment, font sizes must not exceed the largest value the renderer accepts, blend
ratios are clamped on assignment, and `double.PositiveInfinity` expresses an unbounded size.

`FlowDirection` is a `MarkdownFlowDirection`, which each binding converts to its toolkit's own enum.
`Foreground`, `SurfaceBackground`, and `LinkForeground` are optional neutral
`Nickelony.Toolkit.ColorSpaces.ArgbColor` values, and the font families are family-name strings: a null or blank
body family selects each binding's own default font.

`MarkdownRenderTheme.Default` sets no color. The emitters then refer to the keys of `MarkdownResourceKeys`
(`MarkdownRendererForeground`, `...LinkForeground`, `...BorderBrush`, `...CodeBackground` and
`...MutedForeground`), so the rendered content follows the theme variant of whatever shows it, such as a hover
or a transcript, and needs no new render when the variant switches. A color a host sets is an explicit
override that never follows the variant, and the border and the code background derive from an explicit
surface through the blend ratios. A host that sets only the foreground keeps the keys of the colors that
derive from the surface. The [theming guide](ThemingGuide.md) says how a host includes the theme.

The completion tooltip is the exception to the shared keys: it gives the renderer the colors of its own keys, so the
documentation pairs with the background of the tooltip, as the [completion popup guide](EditorLanguageFeaturesCompletionPopupGuide.md)
says.

A theme is a neutral value that can be constructed on any thread, and the engine brushes and font families
it resolves to are created lazily on first use, so they are first materialized on the thread that renders
with the theme.

`MarkdownRenderOptions` controls scrolling, wide content, wheel chaining, content interaction (text selection and
keyboard-reachable hyperlinks), code-block selection, hyperlink opening, highlighting aliases, and an
optional logger. Assigned hyperlink scheme sets and alias maps are copied and frozen on assignment and
always compared case-insensitively.

`AllowScrolling = false` disables scrolling entirely: overflow is clipped at the theme limits.

- With `AllowScrolling` on (the default), a viewer whose content exceeds `MaxHeight` shows a vertical scroll bar,
  and a code block that exceeds `MaxVisibleCodeBlockLines` scrolls inside the block.
- With it off, scroll bars and keyboard scrolling are unavailable, and vertical overflow is clipped at the theme
  limit.
- Rendered content scrolls horizontally only when `WideContent` asks for it, as [Wide content](#wide-content) says;
  otherwise, content wider than `MaxWidth` is clipped.
- A standalone editor from `CreateCodeBlockEditor` follows the same policy for its vertical scroll bar, so `false`
  leaves it unscrollable. The height clamp stays host-owned, because a standalone editor is not clamped.
- Wheel chaining follows `AllowWheelChaining`, not this flag.

The render options record carries the render callbacks (`OpenHyperlink`, `OpenExternalUri`, and `Logger`)
rather than a separate hooks object, because `MarkdownRenderer` is a static facade: every render call
supplies its own options and a hooks object would have no distinct lifetime.

The custom highlighting installer is the one callback that is not an option, because it is typed to the
engine editor and the options name no engine type. Pass it as the `customHighlightingInstaller` argument of
`CreateContent`, `CreateContentTree`, or `CreateCodeBlockEditor`; the `CodeBlockHighlightingInstaller`
delegate documents its contract. The installer stays typed to the engine editor on purpose: a neutral context
cannot attach the cleanup to that editor's lifecycle, so a callback whose state is disposable attaches its
cleanup to the editor itself.

GFM table column alignment is applied to the text of every block a cell holds, including text nested in
lists and quotes. `BlockSpacing` drives the top and bottom margins of
headings, thematic breaks, and code blocks and the bottom margins of paragraphs, quotes, lists, and tables;
table cells suppress the vertical spacing of their content and tight lists render their items compactly.

The theme also sets the list indent, the quote bar thickness, the table cell and inline code padding, and the
corner radius and border thickness of a code block. The quote padding and the table borders are fixed and have no
theme property.

Every table cell draws its border on all four sides, because a WPF `Table` cannot collapse borders and the
bindings render one layout plan, so an interior grid line reads twice as thick as an outer edge.

## Streaming transcript

`ChatTranscript` models a conversation that grows while an answer streams, and `ChatTranscriptView` of
`Nickelony.CodeKit.Markdown.Wpf` and `Nickelony.CodeKit.Markdown.Avalonia` shows it. The renderers build a
whole document from its text, so a streamed answer would render again from its first character for every
chunk; the transcript renders only the part that changed.

```csharp
var transcript = new ChatTranscript();
var view = new ChatTranscriptView { Transcript = transcript, MarkdownTheme = theme, CodeBlockHooks = new ChatCodeBlockHooks { Insert = InsertAtCaret } };

ChatMessage answer = transcript.BeginAnswer();

await foreach (string chunk in agent.StreamAsync(prompt, cancellationToken))
    transcript.Append(answer, chunk);

transcript.Complete(answer);
```

- **The model is the host's to drive.** `AddMessage`, `BeginAnswer`, `Append`, `Complete`, `Fail` and `Cancel`
  change the transcript, and `MessagesChanged` says what changed. The user acts through the view, which raises
  `CancelRequested` and `ToolCallDecided`, and the host answers them. A message that is not streaming takes no
  more chunks, so the host stops its stream before it cancels the message, and `Clear` throws while a message
  streams. `Cancel` and `Fail` raise a `ToolCallChanged` for each call they end.
- **A block renders once.** `StreamedMarkdown` splits the text into blocks as it arrives. A block closes when
  a later line proves it ended, such as a blank line followed by a line that starts a new block, and a closed
  block never changes. The view renders it once and renders the block that still grows again at most once for
  each turn of the dispatcher, however many chunks arrived. A code fence ends the block before it even under a
  list item, and the code loses the indentation of its fence.
- **A definition renders the whole message once.** A footnote or a link reference resolves only in the document
  that holds its definition, so a block that uses one while it streams shows the reference as text. When the
  message completes and `StreamedMarkdown.HasDefinitions` is true, the view renders the whole text as one
  document, once, and its code blocks then show no insert, propose or copy buttons.
- **A code block streams as plain text.** While a fenced block grows, the view shows its code in a monospace
  block and adds the text that arrives to it, so a fence that never closes costs the view only the new text on
  each turn and not the whole code again. The highlighted editor replaces the block when the closing fence
  arrives. A host that follows the block itself reads `OpenBlockLength` and `ReadOpenBlock` of
  `StreamedMarkdown`, whose copy costs the new text and not the whole block.
- **A code block offers actions.** `ChatCodeBlockHooks` gives the view the callbacks for insert and propose,
  and copy goes to the clipboard unless the host gives its own. The view shows a button for each callback the
  host gives.
- **A tool call waits for the user.** `AddToolCall` with `requiresApproval` shows Approve and Deny buttons,
  which call `Approve` and `Deny` and raise `ToolCallDecided`. The host moves the call on with
  `SetToolCallState`.
- **The end stays in view.** While the transcript grows, the view scrolls to its end until the user scrolls
  up, and follows the end again when the user scrolls back down, sends a message or calls `ScrollToEnd`.
- **A long transcript renders the messages in view.** A message that scrolls out of view drops its elements
  and builds them again from the model when it scrolls back.
- **The words are replaceable.** `ChatTranscriptLabels` holds the English defaults of the names and buttons.
- **The view is a lookless control.** It creates its list of messages and the scroll viewer itself, so a host drives it with
  no template, and its default template names the part `PART_MessagesHost`. The frame of a message is a lookless
  element too, whose background follows the role of the message, and the keys that start with `ChatTranscriptView` in
  `MarkdownResourceKeys` color both. The elements of a message refer to keys and hold no brush, so a switch of the
  theme variant restyles a closed block without a new render, as the [theming guide](ThemingGuide.md) describes.

## Wide content

Text wraps at the width it is given, and a table wraps the text of each cell inside its column, so most content
fits `MaxWidth`. A table with many columns is the exception: its columns stop wrapping at a narrow width, and the
rest is clipped. So is a cell that holds a token that cannot wrap, such as a long URL or path, which stays as wide as
the token. `MarkdownRenderOptions.WideContent` chooses what happens, and its `MarkdownWideContentMode` is an enum
that can grow:

| Strategy | What the host sees | Verdict |
| --- | --- | --- |
| Cap the columns | A cell shows part of its text | Rejected: it hides content |
| Wrap inside the cell | Each cell wraps to its column | Always on; it cannot help a table with more columns than the width holds |
| Scroll horizontally | Every column keeps a readable width and a scroll bar reaches the rest | Chosen as `ScrollHorizontally` |

- **`Clip` is the default.** Content stays within `MaxWidth`, and what does not fit is clipped. A tooltip keeps
  its size, and a document with a table that wraps no further still gets a viewer of the theme width.
- **`ScrollHorizontally` widens the content.** It applies when the widest table needs more than a finite
  `MaxWidth`, and a table needs a fixed width for each column. The content, prose included, takes that width, and
  the viewer shows a horizontal scroll bar, so the host reads the rest by scrolling.
- **The width counts columns and does not measure text.** A cell with a token that cannot wrap, such as a long URL,
  can be wider than the column the width allows, and that part is clipped under `ScrollHorizontally` too.
- **`AllowScrolling = false` wins.** The viewer shows no scroll bar, the prose wraps at `MaxWidth`, and the wide
  table is clipped there.
- **An unbounded `MaxWidth` has nothing to exceed**, so it never widens the content.
- **The tree entry points carry the width.** `CreateContentTree` returns the document with `MinPageWidth` set in
  WPF and the panel with a fixed `Width` in Avalonia, and the host's own container decides whether to scroll.

`MarkdownRenderPlanner.GetRequiredWidth` computes the width from the render plan, so a host emitter reads the same
number.

## Hyperlinks

The renderer never opens a link on its own. Only links whose scheme is in `SupportedHyperlinkSchemes`
(HTTP and HTTPS by default) can be activated. Activation runs the host's `OpenHyperlink` callback first,
then `OpenExternalUri`; a callback that returns `false`, or throws a non-fatal exception, counts as not
handled, and when no callback handles the activation the click is ignored.

The renderer never passes a link to the operating system's protocol handler. The target comes from untrusted
content, and a shell open would hand it to whichever handler is registered for its scheme, so a link opens
only through the host's callbacks.

Pass the callback in the options that `CreateContent` takes:

```csharp
var options = new MarkdownRenderOptions
{
    // OpenInHostBrowser is the host's own method; it returns true when it opened the link.
    OpenHyperlink = uri => OpenInHostBrowser(uri),
};

FrameworkElement content = MarkdownRenderer.CreateContent(
    "[docs](https://example.com)",
    MarkdownRenderTheme.Default,
    options
);
```

The Avalonia binding's `CreateContent` returns a `Control` instead of a `FrameworkElement`.

Link affordances follow the options. A link carries the link brush, and `UnderlineLinks` and
`HandCursorOverLinks` (both on by default) decide the underline and the hand cursor over an openable link.
With the hand cursor off, the link shows the arrow instead. An openable link takes keyboard focus when
`FocusableLinks` is `true`, or when it is unset and content interaction is enabled, and a link the options
cannot open shows the arrow cursor and stays out of the tab order.

A target without a scheme never opens. A relative link such as `docs/a.md` and an in-page anchor such as `#heading` draw
like any other link, with the link brush and the underline, and a click does nothing, because the renderer has no base
address to resolve them against. A host that wants them to open resolves them to absolute targets before it renders.

The `file` scheme depends on the platform. With `file` in `SupportedHyperlinkSchemes`, a rooted path such as `/etc/x`
becomes an openable `file:` link on Linux and macOS and no link on Windows, where it is not absolute, and a UNC path
becomes an openable link. The open still runs only through the host's callbacks, so a host that lists `file` decides in
its callback which local paths it opens.

`CodeBlockFocus` lets a code block take keyboard focus (`Focusable`) or be a Tab stop (`TabStop`), which gives keyboard
selection and copy of its read-only text; `None` is the default.

## Wheel chaining

The engine does not chain the mouse wheel from the nested content viewer to an outer one, so
`MarkdownScrollChaining` routes the wheel event. A wheel over a code block (including its border and padding)
scrolls the block before the viewer.

The WPF binding follows the operating system's lines-per-notch setting: a code-block editor moves by one text
line per line step, three lines per notch by default, the viewer by its fixed 16-DIP line unit, and both by
one page per notch in page-scroll mode. It forwards a wheel the viewer cannot consume to an enclosing host
scroller.

The Avalonia binding has no lines-per-notch setting, so it scrolls the viewer by a fixed pixel step per notch. A
wheel the viewer cannot consume goes to the nearest ancestor `ScrollViewer` that can still scroll.

In every binding the distance follows the size of the wheel event, so a precision-touchpad event of half a notch
scrolls half as far as a full notch.

In every binding a viewer whose scrolling is disabled forwards every wheel event. Set
`AllowWheelChaining = false` to attach no wheel handlers and keep the engine's default wheel consumption
instead.

## Failure handling and logging

Whitespace-only content renders an empty document. A parsing failure falls back to plain-text rendering
of the whole content.

A block that fails while it is rendered, such as a code block whose highlighting installer throws, shows its
`SourceText` as plain text, and the blocks around it and the blocks that contain it stay rendered. Both
`CreateContent` and `CreateContentTree` do this in every binding, because each emitter passes every block through
`MarkdownBlockFallback.Emit`; a host emitter of its own calls it the same way. A block with no
`SourceText` cannot show anything, so its failure falls to the block that contains it and, from the outermost
block, to the plain-text rendering of the whole content.

The renderer accepts an optional `ILogger` through `MarkdownRenderOptions.Logger`: rendering failures and
hyperlink-open failures are reported as warnings, and a code-block language left to built-in resolution that
finds no highlighting is reported at debug level. A failed block is reported once, with the block kind in the
message and the exception attached, so a host learns which block degraded; a failure of the whole content has an
event of its own.

A log line that repeats text from a server, such as the target of a hyperlink that failed to open, is cut at
`TextTruncator.MaxLoggedCharacters` and ends with `[cut: N characters]`, so a long target cannot grow the log.

Without a logger these failures are not reported, and a rendering failure still falls back to plain text.
Event ids follow the [log event ids](ArchitectureGuide.md#log-event-ids) registry.

## Thread affinity

Every rendering entry point creates and touches engine elements and must run on the UI thread that owns
(or will own) the created elements.
