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

The chat transcript of an agent, whose answer streams into this renderer, is a package of its own, and the
[chat guide](ChatGuide.md) owns it.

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
MarkdownDocumentModel model = MarkdownDocumentModelBuilder.Build(markdown);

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
- **Other inlines.** `MarkdownImage` for an image, with its `Url` and its alt content, `MarkdownSpan` for any other
  plain container, and `MarkdownTaskCheckbox` at the start of a task item's first paragraph.

Only the library adds node types, and a later release can add one, so a `switch` over blocks, inlines or the nodes of
the render plan keeps a default branch, as the [growth routes](ArchitectureEvolutionGuide.md#growth-routes) say.

A code block's `NormalizedCode` is the text to show: it has line feeds only and no final line feed, whereas
`Code` holds the source text. Every block also carries the `SourceText` it was parsed from, and the `SourceRange` of
that text in the text `Build` received, except the thematic break and the list that hold a document's footnotes. A host
that maps a block back to its document, as the heading walk below does, reads the range and needs no search.

The model carries no brush, font size, or layout value, so the host's renderer resolves those from its own
theme, and it holds no decision of the host: a link keeps its `Url` as written, and an image keeps its `Url` and
its alt content. `MarkdownRenderPlanner`, which the bindings read, decides which links open, what an image without
alt text shows, and the measurements the bindings share, such as list indentation and table padding, and the plan it
returns carries the resulting values.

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
content into text selection and keyboard-reachable links, and `AllowCodeBlockSelection` opts code blocks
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
left bar, and a `StackPanel` of marker-and-content rows; an inline link is hosted in an
`InlineUIContainer` as a small `TextBlock`-derived control, because Avalonia has no inline link. The control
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

A theme is a neutral value that can be constructed on any thread. The engine brushes and font families it resolves to
are built together on the first `MarkdownThemeResources.Resolve` of the theme instance and kept for it until the
theme is collected. Resolving takes no thread of its own, and only `Apply`, which styles an element, runs on the
element's thread.

`MarkdownRenderOptions` controls scrolling, wide content, wheel chaining, content interaction (text selection and
keyboard-reachable links), code-block selection, link opening, highlighting aliases, and an
optional logger. Assigned link scheme sets and alias maps are copied and frozen on assignment and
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

The render options record carries the render callbacks (`OpenLink`, `OpenLinkFallback`, and `Logger`)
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

### Style your own elements like the rendered Markdown

A host that draws elements beside rendered Markdown, such as the header of a chat message, takes the same fonts and
colors from `MarkdownThemeResources`, which each binding ships next to its facade:

```csharp
MarkdownThemeResources resources = MarkdownThemeResources.Resolve(theme);

var label = resources.Apply(new TextBlock { FontFamily = resources.BodyFontFamily }, TextBlock.ForegroundProperty, MarkdownColorKind.MutedForeground);
```

- `Resolve` returns one instance for each `MarkdownRenderTheme` instance, found by reference and not by value, so keep the
  theme instance and resolve it for every render. A copy made with `with` is another instance.
- `Apply` sets a brush property to the color of a `MarkdownColorKind`: `Foreground`, `LinkForeground`, `BorderBrush`,
  `CodeBackground` or `MutedForeground`. While the theme leaves unset any color that the kind derives from, the element
  refers to the key of the kind in `MarkdownResourceKeys` and follows the theme variant without a new render. Once the
  theme sets every one of them, the element gets the brush the theme resolves to and does not follow the variant. The muted
  foreground derives from the foreground and the surface background, so a theme that sets only the foreground keeps the
  key of the muted foreground. On WPF, an element that is neither a `FrameworkElement` nor a `FrameworkContentElement`
  always gets the brush.
- `Apply` returns its element, so a call wraps the constructor, and it throws `ArgumentOutOfRangeException` for a kind that
  the enum does not define. The enum can grow, so a `switch` over it keeps a default branch.
- `BodyFontFamily` falls back to the default UI font of the engine and `CodeFontFamily` to
  `MarkdownRenderTheme.DefaultCodeFontFamily`, when the theme names none.
- Resolve on the thread that renders, and call `Apply` on the thread of the element, as [Thread affinity](#thread-affinity)
  says for every rendering entry point.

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

## Links

The renderer never opens a link on its own. Only links whose scheme is in `SupportedLinkSchemes`
(HTTP and HTTPS by default) can be activated, and only while the host sets an opener. Activation runs the host's
`OpenLink` callback first, then `OpenLinkFallback`, which receives every link that `OpenLink` declined, threw on or
is not set for; a host with one opener sets `OpenLink`. A callback that returns `false`, or throws a non-fatal
exception, counts as not handled, and when no callback handles the activation the click is ignored.

The renderer never passes a link to the operating system's protocol handler. The target comes from untrusted
content, and a shell open would hand it to whichever handler is registered for its scheme, so a link opens
only through the host's callbacks.

Pass the callback in the options that `CreateContent` takes:

```csharp
var options = new MarkdownRenderOptions
{
    // OpenInHostBrowser is the host's own method; it returns true when it opened the link.
    OpenLink = uri => OpenInHostBrowser(uri),
};

FrameworkElement content = MarkdownRenderer.CreateContent(
    "[docs](https://example.com)",
    MarkdownRenderTheme.Default,
    options
);
```

The Avalonia binding's `CreateContent` returns a `ScrollViewer` instead of a `FrameworkElement`.

Link affordances follow the options. A link carries the link brush, and `UnderlineLinks` and
`UseHandCursorOverLinks` (both on by default) decide the underline and the hand cursor over an activatable link.
With the hand cursor off, the link shows the arrow instead. An activatable link takes keyboard focus when
`AllowLinkFocus` is `true`, or when it is unset and content interaction is enabled. A link the options cannot open,
or that has no opener to open it, keeps the link brush and the underline, shows the arrow cursor and stays out of
the tab order, so the default content, which sets no opener, shows its links as text.

A target without a scheme never opens. A relative link such as `docs/a.md` and an in-page anchor such as `#heading` draw
like any other link, with the link brush and the underline, and a click does nothing, because the renderer has no base
address to resolve them against. A host that wants them to open resolves them to absolute targets before it renders.

The `file` scheme depends on the platform. With `file` in `SupportedLinkSchemes`, a rooted path such as `/etc/x`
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
link-open failures are reported as warnings, and a code-block language left to built-in resolution that
finds no highlighting is reported at debug level. A failed block is reported once, with the block kind in the
message and the exception attached, so a host learns which block degraded; a failure of the whole content has an
event of its own.

A log line that repeats text from a server, such as the target of a link that failed to open, is cut at
`TextTruncator.MaxLoggedCharacters` and ends with `[cut: N characters]`, so a long target cannot grow the log.

Without a logger these failures are not reported, and a rendering failure still falls back to plain text.
Event ids follow the [log event ids](ArchitectureGuide.md#log-event-ids) registry.

## Thread affinity

Every rendering entry point creates and touches engine elements and must run on the UI thread that owns
(or will own) the created elements.
