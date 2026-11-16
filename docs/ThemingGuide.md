# Theming guide

A lookless control keeps its behavior in code and its look in a theme, so a host changes one key, one property or the
whole template without touching the control. This guide owns what a host includes, how it selects Light, Dark and
high contrast, and how it overrides a few keys. [The design note](LooklessControlsDesign.md) gives the reasons.

## The packages that hold a lookless control

| Package | Controls | Key holder |
| --- | --- | --- |
| `Nickelony.Toolkit.MessageBox.Wpf`, `Nickelony.Toolkit.MessageBox.Avalonia` | `MessageBoxContent`, `MessageBoxOverlay` | `MessageBoxResourceKeys` |
| `Nickelony.Toolkit.QuickPick.Wpf`, `Nickelony.Toolkit.QuickPick.Avalonia` | `QuickPickBox` | `QuickPickResourceKeys` |
| `Nickelony.Toolkit.ColorPicker.Wpf`, `Nickelony.Toolkit.ColorPicker.Avalonia` | `ColorSquare`, `ColorSlider`, `ColorSwatchGrid`, `ColorPicker`, `ColorPickerButton` | `ColorPickerResourceKeys` |
| `Nickelony.Toolkit.TreeList.Wpf`, `Nickelony.Toolkit.TreeList.Avalonia` | `TreeListView`, `TreeListRowElement` | `TreeListResourceKeys` |
| `Nickelony.Toolkit.DragAndDrop.Wpf`, `Nickelony.Toolkit.DragAndDrop.Avalonia` | `DropLine`, `DropHighlight`, `DropHint`, `DragPreview` | `DragAndDropResourceKeys` |
| `Nickelony.CodeKit.Editor.Wpf`, `Nickelony.CodeKit.Editor.Avalonia` | `FindBar`, `DiffPanel`, `MergePanel`, the editor surface, and the drawn surfaces: the find matches, the tints and icons of a diff, a merge and an inline review, the overview ruler, the squiggles, the indentation guides, the bracket colors and the margins | `EditorResourceKeys` |
| `Nickelony.CodeKit.Documents.Views.Wpf`, `Nickelony.CodeKit.Documents.Views.Avalonia` | `ChangeReviewPanel` | `DocumentViewsResourceKeys` |
| `Nickelony.CodeKit.LanguageFeatures.Wpf`, `Nickelony.CodeKit.LanguageFeatures.Avalonia` | `FeaturePopupChrome`, `BreadcrumbBar`, `StickyScrollStrip`, the completion popup, the completion tooltip, the code-action menu and the list of the breadcrumb siblings, and the drawn surfaces: the document highlights, the code-action light bulb, and the look of inlay hints, inline values, inline completions, code lenses, color swatches and links | `LanguageFeaturesResourceKeys` |
| `Nickelony.CodeKit.Markdown.Wpf`, `Nickelony.CodeKit.Markdown.Avalonia` | `ChatTranscriptView` and the colors of rendered Markdown, which no other control owns | `MarkdownResourceKeys` |
| `Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf` (WPF only) | The tab strip, the tabs and the menu button of a document pane | `EditorAvalonDockResourceKeys` |

Each of these packages ships its theme beside its controls and declares a static `{Package}ResourceKeys` class. Its
properties are the keys, named exactly as the key string and typed `ComponentResourceKey` in WPF and `string` in Avalonia,
and its `Uri` properties name the theme files, so a host spells no `pack://` or `avares://` address. `Keys` below stands for
the key holder of a package. A key that is the same in every variant, such as a glyph geometry, is defined once in the file
of the control, and a key that a host defines, such as the style of the message box buttons, is declared and left undefined
by the theme.

## Include a theme

A WPF assembly that declares `ThemeInfo` styles its controls from `Themes/Generic.xaml`, so a WPF host includes nothing
for Light. An Avalonia assembly loads nothing by itself, so an Avalonia host includes the theme of each package once:

```csharp
// Avalonia: one include for each package. Keys.ThemeUri is MessageBoxResourceKeys.ThemeUri for the message box.
Uri theme = Keys.ThemeUri;
Styles.Add(new StyleInclude(theme) { Source = theme });

// WPF: nothing for Light. For Dark, merge the Dark file into the application resources.
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = Keys.DarkThemeUri });
```

An Avalonia control whose theme is missing draws nothing. It logs one warning for its type through the Avalonia
logger, under the control area, and the message names the address to include. A lookless control of the host's own
does the same by calling `MissingTemplateReporter.ReportIfMissing(this, includeUri)` in `OnAttachedToVisualTree`, after
the base call.

A template of the host that lacks a part leaves the behavior of that part off and never throws. A part the control
cannot work without also logs one warning for the control type and the part, through the Avalonia logger or, in
WPF, through `Trace`: `PART_Buttons` of the message box, `PART_Canvas` of the tree list, and `PART_Input` and
`PART_List` of the quick pick. A control of the host's own calls
`MissingTemplateReporter.ReportMissingPart(this, partName)` for a part of its own, and any other part logs nothing.

## Select Light, Dark or high contrast

| Variant | WPF | Avalonia |
| --- | --- | --- |
| Light | The default; `Themes/Light.xaml` is merged by `Generic.xaml`. | `RequestedThemeVariant` is `Light`. |
| Dark | Merge `Themes/Dark.xaml` into the application resources; replace it with `Light.xaml`, or remove it, to go back. | `RequestedThemeVariant` is `Dark`. |
| High contrast | WPF loads `Themes/Classic.xaml`, which reads every key from `SystemColors`. The host writes no code. | `ThemeVariantResolver.Follow(application, requested)` assigns the `HighContrast` variant while the platform asks for high contrast, and the requested variant otherwise. |

- **A merged `Dark.xaml` outranks the themed dictionary.** A WPF host merges no variant while
  `SystemParameters.HighContrast` is set, so the system colors reach the controls.
- **The `HighContrast` variant inherits Dark.** An entry of an Avalonia theme dictionary that lacks a key falls back to
  the `Dark` entry.
- **Fluent has no high-contrast variant.** `ThemeVariantResolver.Follow` assigns the resolved variant to
  `RequestedThemeVariant` and assigns it again when `PlatformSettings.ColorValuesChanged` is raised, until its
  subscription is disposed. A host that wants one assignment calls `ThemeVariantResolver.Resolve`.
- **A host writes the HighContrast entry of its own keys with `x:Static`.** The XAML converter of a theme variant reads
  the built-in variants only, so the key is `{x:Static theming:ThemeVariantResolver.HighContrast}`.

## Change a few keys

| Level | WPF | Avalonia | Reaches |
| --- | --- | --- | --- |
| One key, every variant | `Application.Current.Resources[Keys.Key] = brush` | `Application.Current.Resources[Keys.Key] = brush` | Every control of the application |
| One key, one variant | The key in a dictionary of the host's own, merged after ours | The key in the host's `Dark` entry of `ThemeDictionaries` | That variant |
| One subtree | The key in the `Resources` of an ancestor | The key in the `Resources` of an ancestor, or a `ThemeVariantScope` | The controls below it |
| One property | A `Style` for the control type | A `Style` that selects the control type | The controls the selector matches |
| One control | A local value, or a `Template` | A local value, or `Theme` | That control |

A host retemplates only when it needs another structure: WPF sets `Template` and Avalonia sets `Theme` to a
`ControlTheme` that declares its own template. What a template that lacks a part does is described under
[Include a theme](#include-a-theme).

The drag preview is the one control that shows in a window of its own, which does not inherit the resources of the
element that started the drag. `DragPreviewPresenter.Show` therefore resolves each key of `DragPreview` once, on that
element, and sets the values in the resources of the preview, so an override on an ancestor of the source reaches the
preview, and a variant switch reaches the next drag. Avalonia also gives the preview window the theme variant of the
source. A key that a host reads in its own template of the preview, and that is no key of the package, resolves through
the application resources and the theme dictionaries.

## The text editor and the drawn surfaces

The engine colors its text editor from the colors of the system, and a style of another assembly never reaches an engine type
by itself. `EditorSurface.ApplyStyle(editor)` therefore styles an editor, its text area and its text view with the keys that
start with `EditorSurface`. WPF applies three keyed styles (`EditorResourceKeys.EditorSurfaceStyle`,
`EditorSurfaceTextAreaStyle` and `EditorSurfaceTextViewStyle`), and Avalonia adds the style class
`EditorResourceKeys.EditorSurfaceStyleClass`. A host that creates an editor of its own calls `EditorSurface.ApplyStyle(editor)`
and never applies the styles or the class by hand, because the call also starts the followers that keep the current-line outline
(every engine) and the scroll bars (Avalonia) in step with the keys. An editor that never asks keeps the look of the engine. The style also sets what the keys cannot hold: the selection gets no foreground and no border of its own, so the
selected text keeps its syntax colors, and the lines get the height ratio 1.35.

A style cannot build the pen of the current-line border, because a pen needs two keys that follow a variant. `ApplyStyle`
therefore keeps the `CurrentLineBorder` of the text view in step with `EditorSurfaceCurrentLineOutlineBrush` and
`EditorSurfaceCurrentLineOutlineThickness`, and leaves a border that the host assigned to the text view alone.

The scroll bars inside the editor are thin and float over the text instead of taking a column beside it. WPF puts implicit
styles of the scroll bar and the scroll viewer in the resources of the editor style. Avalonia keeps the size and the thumb
colors that its scroll bar reads by name in the resources of the editor, so a scroll bar outside the editor keeps the look
of the system. `EditorSurfaceScrollBarThickness` and the three `EditorSurfaceScrollBarThumbBackground` keys change them.

The completion popup is an engine control that a presenter creates, so it takes the same route. The WPF popup applies two
keyed styles with `SetResourceReference`, one for the border that frames the list and one for the tooltip
(`LanguageFeaturesResourceKeys.CompletionPresenterPopupStyle` and `CompletionPresenterTooltipStyle`), and the Avalonia popup
adds the style classes `CompletionPresenterPopupStyleClass` to the completion list and `CompletionPresenterTooltipStyleClass`
to the tooltip. The keys that start with `CompletionPresenterPopup` give the frame its colors and border, and
`CompletionPresenterTooltip` gives the tooltip its colors, border and padding. The side and the offset of the tooltip are the options `TooltipPlacement` and
`TooltipHorizontalOffset` of `CompletionPresentationOptions`, because they decide layout. The code-action menu does the same
with the keys that start with `CodeActionPresenterMenu`, the keyed style `CodeActionPresenterMenuStyle` in WPF and the style
class `CodeActionPresenterMenuStyleClass` in Avalonia. The items of the menu keep the styling of the platform, so the highlight
of an item follows the platform menu highlight.

`BreadcrumbBar` and `StickyScrollStrip` are lookless controls that create their segments and rows themselves and show them in a
host part of their template, so a test or a host reads the segments without a template. A segment of the bar and the list of
its siblings are platform controls that the bar creates, so the bar styles them like the code-action menu: WPF applies the keyed
styles `BreadcrumbBarSegmentStyle` and `BreadcrumbBarMenuStyle`, and Avalonia adds the style classes
`BreadcrumbBarSegmentStyleClass` and `BreadcrumbBarMenuStyleClass`. A segment follows the foreground of the bar. The Avalonia
strip is a layer of the text view, which gives it no logical parent, so the factory of the controller sets the text view as its
parent and the strip gets its template and follows a switch of the variant.

Rendered Markdown is no control either. An emitter writes a resource reference to a key of `MarkdownResourceKeys` on each
element it creates while the `MarkdownRenderTheme` sets no color, so the content follows the variant of the hover, the
transcript or the preview that shows it, with no render. A color the theme sets is an explicit override.

A renderer, a colorizer, a generator or a margin is no element and so cannot refer to a resource. It reads its brushes and
pens through a `ThemeResourceSource<T>` of `Nickelony.Toolkit.Theming.Wpf` or `Nickelony.Toolkit.Theming.Avalonia`, which
resolves the key through the control it draws on and raises one event when a switch of the variant or an override changes it.
The surface keeps the value in a field and invalidates its layer on the event, so no draw call looks a resource up. A brush
that a host assigns to the surface outranks the key, and assigning `null` returns to it. A pen is two keys, a brush and a
thickness, and a pen whose thickness the geometry fixes, such as a squiggle, has the brush key alone.

The source holds a fallback, so a host that never included an Avalonia theme still sees the surface. The fallback repeats the
Light value of its key, and `LooklessParityGuardTests` compares each fallback in code with the Light entry of every engine.

### The keys of the editor look and the drawn surfaces

Each key is declared in `EditorResourceKeys` or `LanguageFeaturesResourceKeys`, and every variant of each engine defines
every color key below, so a host overrides one by name as [Change a few keys](#change-a-few-keys) shows.
`LooklessParityGuardTests` fails when a key of a listed surface has no row, or a row names a key that no holder declares.

| Surface | Key | Sets |
| --- | --- | --- |
| `EditorSurface` | `EditorSurfaceBackground` | The background of the text editor |
| `EditorSurface` | `EditorSurfaceForeground` | The color of the text of the text editor that no colorizer styles |
| `EditorSurface` | `EditorSurfaceLineNumbersForeground` | The color of the line numbers |
| `EditorSurface` | `EditorSurfaceLineNumbersForegroundActive` | The color of the number of the line with the caret, which stands out from the other line numbers |
| `EditorSurface` | `EditorSurfaceScrollBarThumbBackground` | The fill of the thumb of a scroll bar of the editor |
| `EditorSurface` | `EditorSurfaceScrollBarThumbBackgroundHover` | The fill of the thumb of a scroll bar of the editor while the pointer is over it |
| `EditorSurface` | `EditorSurfaceScrollBarThumbBackgroundPressed` | The fill of the thumb of a scroll bar of the editor while it is dragged |
| `EditorSurface` | `EditorSurfaceScrollBarThickness` | The width of the vertical scroll bar of the editor and the height of the horizontal one, a `double` in device-independent pixels |
| `EditorSurface` | `EditorSurfaceSelectionBrush` | The fill of the selected text |
| `EditorSurface` | `EditorSurfaceSelectionForeground` | The color of the selected text while Windows runs a high-contrast theme; outside it the text keeps the syntax colors (WPF only) |
| `EditorSurface` | `EditorSurfaceCurrentLineBackground` | The background of the line with the caret, which the editor shows while its option to highlight the current line is on |
| `EditorSurface` | `EditorSurfaceSelectionRadius` | The corner radius of the selection, a `double` in device-independent pixels |
| `EditorSurface` | `EditorSurfaceCurrentLineOutlineBrush` | The outline brush of the line with the caret, which the editor shows while its option to highlight the current line is on |
| `EditorSurface` | `EditorSurfaceCurrentLineOutlineThickness` | The thickness of the outline of the line with the caret, a `double` in device-independent pixels; `0` draws no outline |
| `EditorSurface` | `EditorSurfaceLinkForeground` | The color of the text of a link that the pointer can follow |
| `EditorSurface` | `EditorSurfaceFoldingPlaceholderForeground` | The color of the text that stands for a folded block, which the engine holds in one static brush that a style cannot reach |
| `EditorSurface` | `EditorSurfaceStyle` | The style of the text editor, which `EditorSurface.ApplyStyle` applies; a host calls that method for an editor of its own |
| `EditorSurface` | `EditorSurfaceTextAreaStyle` | The style of the text area of the editor |
| `EditorSurface` | `EditorSurfaceTextViewStyle` | The style of the text view of the editor |
| `OverviewRuler` | `OverviewRulerBackground` | The background of the overview ruler and its minimap, which shows behind the marks |
| `OverviewRuler` | `OverviewRulerViewportBrush` | The band that shows the viewport of the editor, in the strip and over the minimap |
| `OverviewRuler` | `OverviewRulerErrorBrush` | The mark of a line with an error diagnostic on the overview ruler |
| `OverviewRuler` | `OverviewRulerWarningBrush` | The mark of a line with a warning diagnostic on the overview ruler |
| `OverviewRuler` | `OverviewRulerInformationBrush` | The mark of a line with an information diagnostic on the overview ruler |
| `OverviewRuler` | `OverviewRulerHintBrush` | The mark of a line with a hint diagnostic on the overview ruler |
| `OverviewRuler` | `OverviewRulerFindMatchBrush` | The mark of a line with a find match on the overview ruler |
| `OverviewRuler` | `OverviewRulerCaretBrush` | The mark of the caret line on the overview ruler |
| `DiagnosticsRenderer` | `DiagnosticsRendererErrorBrush` | The color of the squiggle under an error diagnostic |
| `DiagnosticsRenderer` | `DiagnosticsRendererWarningBrush` | The color of the squiggle under a warning diagnostic |
| `DiagnosticsRenderer` | `DiagnosticsRendererInformationBrush` | The color of the squiggle under an information diagnostic |
| `DiagnosticsRenderer` | `DiagnosticsRendererHintBrush` | The color of the dotted line under a hint diagnostic |
| `IndentationGuideRenderer` | `IndentationGuideRendererBrush` | The color of an indentation guide |
| `IndentationGuideRenderer` | `IndentationGuideRendererBrushActive` | The color of the indentation guide of the scope that holds the caret |
| `IndentationGuideRenderer` | `IndentationGuideRendererThickness` | The thickness of an indentation guide, in device-independent pixels |
| `IndentationGuideRenderer` | `IndentationGuideRendererThicknessActive` | The thickness of the indentation guide of the scope that holds the caret, in device-independent pixels |
| `BracketPairColorizer` | `BracketPairColorizerDepth1Brush` | The color of a matched bracket at the outermost nesting depth, which the deeper depths follow in turn |
| `BracketPairColorizer` | `BracketPairColorizerDepth2Brush` | The color of a matched bracket at the second nesting depth |
| `BracketPairColorizer` | `BracketPairColorizerDepth3Brush` | The color of a matched bracket at the third nesting depth, after which the colors repeat from the first |
| `BracketPairColorizer` | `BracketPairColorizerUnmatchedBrush` | The color of a bracket that has no partner |
| `BracketPairColorizer` | `BracketPairColorizerMatchBrush` | The background of the bracket at the caret and its partner |
| `CharacterMarkRenderer` | `CharacterMarkRendererForeground` | The color of the label inside the box of a marked character |
| `CharacterMarkRenderer` | `CharacterMarkRendererBackground` | The fill of the box of a marked character |
| `CharacterMarkRenderer` | `CharacterMarkRendererBorderBrush` | The color of the border of the box of a marked character |
| `BookmarkMargin` | `BookmarkMarginIconBrush` | The fill of the bookmark icon |
| `ChangeMarkerMargin` | `ChangeMarkerMarginMarkerBrush` | The fill of the bar that marks a changed line |
| `LineStatusIconMarginBase` | `LineStatusIconMarginIconBrush` | The fill of the icon of a line-status margin that has no key of its own |
| `FoldingChevronMargin` | `FoldingChevronMarginBrush` | The color of the fold chevrons |
| `FoldingChevronMargin` | `FoldingChevronMarginThickness` | The thickness of the stroke of the fold chevrons, in device-independent pixels |
| `DocumentHighlightRenderer` | `DocumentHighlightRendererTextBrush` | The fill of an occurrence of the symbol at the caret that is plain text, or whose use is not known |
| `DocumentHighlightRenderer` | `DocumentHighlightRendererReadBrush` | The fill of an occurrence of the symbol at the caret that reads it |
| `DocumentHighlightRenderer` | `DocumentHighlightRendererWriteBrush` | The fill of an occurrence of the symbol at the caret that writes it |
| `CodeActionMargin` | `CodeActionMarginIconBrush` | The fill of the code-action light bulb in the gutter |
| `InlayHintGenerator` | `InlayHintGeneratorForeground` | The color of the text of an inlay hint |
| `InlineValueGenerator` | `InlineValueGeneratorForeground` | The color of the text of an inline value |
| `InlineCompletionGenerator` | `InlineCompletionGeneratorForeground` | The color of the faded text of an inline completion |
| `CodeLensControllerFactory` | `CodeLensControllerFactoryLensForeground` | The color of the text of a code lens, which the factory that creates the lens row owns because the row is built by an internal generator |
| `DocumentColorGenerator` | `DocumentColorGeneratorSwatchBorderBrush` | The border brush of the swatch that stands in front of a piece of text that names a color |
| `DocumentLinkColorizer` | `DocumentLinkColorizerForeground` | The color of the text and of the underline of a document link |
| `FeaturePopupChrome` | `FeaturePopupChromeBackground` | The background of the frame around the content of a hover or signature-help popup |
| `FeaturePopupChrome` | `FeaturePopupChromeForeground` | The color of the text in the frame of a hover or signature-help popup that the content does not color itself |
| `FeaturePopupChrome` | `FeaturePopupChromeLinkForeground` | The color of a link row in the frame of a hover or signature-help popup, such as the row that opens the quick fixes |
| `FeaturePopupChrome` | `FeaturePopupChromeBorderBrush` | The border brush of the frame of a hover or signature-help popup |
| `FeaturePopupChrome` | `FeaturePopupChromeBorderThickness` | The thickness of the border of the frame of a hover or signature-help popup |
| `FeaturePopupChrome` | `FeaturePopupChromeCornerRadius` | The corner radius of the frame of a hover or signature-help popup |
| `FeaturePopupChrome` | `FeaturePopupChromePadding` | The space between the border of the frame of a hover or signature-help popup and its content |
| `FeaturePopupChrome` | `FeaturePopupChromeMaxWidth` | The widest the frame of a hover or signature-help popup grows before its content wraps, in device-independent pixels |

### The keys of the AvalonDock tabs

`EditorAvalonDockResourceKeys` declares the keys of the parts that the AvalonDock adapter ships: the template
of the document pane, the template of its tabs and the header of a tab. The package has no Avalonia half,
because AvalonDock is a WPF library, so each key is a WPF key and the Classic dictionary reads the system
colors. The title bars of the panels, the drop overlays, the frames of the floating windows and the menus are
AvalonDock's own, and the [docking guide](DockingGuide.md#the-theme-of-the-manager) says how a host themes
them.

| Surface | Key | Sets |
| --- | --- | --- |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabStripBackground` | The background of the strip that holds the tabs of a document pane, which also shows behind the menu button |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabBackground` | The background of a tab that is neither selected nor under the pointer |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabBackgroundHover` | The background of an unselected tab while the pointer is over it |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabBackgroundSelected` | The background of the selected tab, which joins the content below it |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabForeground` | The color of the title of a tab that is neither selected nor under the pointer |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabForegroundHover` | The color of the title of an unselected tab while the pointer is over it |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabForegroundSelected` | The color of the title of the selected tab |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabBorderBrush` | The border brush of a tab that is neither selected nor under the pointer |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabBorderBrushHover` | The border brush of an unselected tab while the pointer is over it |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabBorderBrushSelected` | The border brush of the selected tab |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterMenuButtonBackground` | The background behind the arrow of the button that lists the tabs of a pane |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterMenuButtonForeground` | The color of the arrow of the button that lists the tabs of a pane |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterForegroundDisabled` | The color of the text of a disabled pane and of a disabled tab |

## Import a Visual Studio Code theme

`ColorThemeReader` of `Nickelony.CodeKit.Themes` reads the color theme file of Visual Studio Code and returns
plain values: the colors of the editor surfaces keyed by theme resource key, the TextMate rules of the tokens,
and the styles of the semantic tokens. A host builds its own theme type from the result and lists it in a
`ThemeCatalog<TTheme>` beside the themes it ships.

```csharp
ColorThemeReadResult result = new ColorThemeReader(logger).ReadFile(path);

if (!result.Succeeded)
    return Report(result.Issue);                // the file, line and column of the fault

ColorTheme theme = result.Theme;

_colors?.Dispose();                             // puts back the values that the previous import replaced
_colors = EditorThemeColorApplier.Apply(Application.Current.Resources, theme.Colors);

highlighting.Theme = theme.TokenTheme;          // the TextMate rules
TextMateTokenStyle style = theme.SemanticStyles.Resolve(token.Type, token.Modifiers);
```

- **The syntax is the one Visual Studio Code reads.** Comments and trailing commas are allowed, and `include`
  names another theme file relative to the folder of the file that names it. The including file wins a color,
  and its rules come after the included rules. A chain of includes that leads back to a file, or nests too
  deeply, is an issue.
- **The kind comes from the host, then the file, then the background.** Visual Studio Code takes the kind of
  a theme from the `uiTheme` of the extension that contributes the file, and the light themes it ships have no
  `type`. A host that reads `package.json` passes that value as the `kind` argument (`vs` is Light, `vs-dark`
  is Dark, `hc-black` is HighContrast, and `hc-light` is HighContrastLight). Without it the reader takes the
  `type` of the file, and without that the kind of `editor.background`: Light when its luma is in the upper half
  of the range, Dark otherwise, and Dark when the file sets no background. The background shows no high-contrast
  kind, so a high-contrast theme needs the argument or the `type`.
- **A fault is a result, not an exception.** The `ColorThemeIssue` holds the file, which is the included file
  when the fault lies there, and the one-based line and column. Text that is not JSON, a member of the wrong
  shape and an include that cannot be read each give one.
- **The color map is complete.** A key that the file leaves out takes the color of the Dark or the Light theme
  of its package, chosen by the kind of the theme, so an imported theme that sets a few colors still looks
  whole. A high-contrast kind takes the Dark colors, or the Light colors for `hcLight`, because the contrast of
  the window follows the operating system.
- **Alpha follows the surface.** A color that a surface draws over the text keeps its alpha, so a selection or
  a find match shows the text through it. A color that is text or a stroke is composed over the editor
  background, so it keeps one look wherever it is drawn. The last column of the table says which.
- **What the reader cannot use is logged.** A key of the file that no surface reads is logged once for the
  read, at information level, with the number of keys and the first of them. A color that is no hexadecimal
  color, and a selector that is no semantic token selector, is logged and left out.
- **A semantic token takes the most specific rule per property.** An exact type outranks `*`, then more
  modifiers outrank fewer, then a rule with a language, and a later rule outranks an earlier one. The
  foreground and each font trait come from the first rule in that order that sets them. A token that no rule
  styles resolves to a style without formatting, so the TextMate colors show through.

`EditorThemeColorApplier.Apply` writes each color as a solid brush under its key, as the override of [a few
keys](#change-a-few-keys) does, so it outranks the Light and Dark entries. The drawn surfaces and the styles
follow the write without a redraw by the host. The handle that `Apply` returns puts back what the write
replaced, so disposing it returns the editors to the theme variant. A name in the map that no key of
`EditorResourceKeys` carries is skipped.

### The keys that an import writes

`LooklessParityGuardTests` keeps the first two columns in step with the reader and with the theme files, and
compares the Dark and Light colors of each key that the reader uses with the entries of every engine.

| Key of the file | Theme resource key | Alpha |
| --- | --- | --- |
| `editor.background` | `EditorSurfaceBackground` | Composes over the background of the kind |
| `editor.foreground` | `EditorSurfaceForeground` | Composes over the background |
| `editorLineNumber.foreground` | `EditorSurfaceLineNumbersForeground` | Composes over the background |
| `editorLineNumber.activeForeground` | `EditorSurfaceLineNumbersForegroundActive` | Composes over the background |
| `scrollbarSlider.background` | `EditorSurfaceScrollBarThumbBackground` | Keeps the alpha |
| `scrollbarSlider.hoverBackground` | `EditorSurfaceScrollBarThumbBackgroundHover` | Keeps the alpha |
| `scrollbarSlider.activeBackground` | `EditorSurfaceScrollBarThumbBackgroundPressed` | Keeps the alpha |
| `editor.selectionBackground` | `EditorSurfaceSelectionBrush` | Keeps the alpha |
| `editor.lineHighlightBackground` | `EditorSurfaceCurrentLineBackground` | Keeps the alpha |
| `editor.lineHighlightBorder` | `EditorSurfaceCurrentLineOutlineBrush` | Composes over the background |
| `editorLink.activeForeground`, then `textLink.foreground` | `EditorSurfaceLinkForeground` | Composes over the background |
| `editor.foldPlaceholderForeground` | `EditorSurfaceFoldingPlaceholderForeground` | Composes over the background |
| `editor.findMatchHighlightBackground` | `FindMatchRendererMatchBrush` | Keeps the alpha |
| `editor.findMatchBackground` | `FindMatchRendererMatchBrushCurrent` | Keeps the alpha |
| `editorOverviewRuler.background` | `OverviewRulerBackground` | Keeps the alpha |
| `minimapSlider.background` | `OverviewRulerViewportBrush` | Keeps the alpha |
| `editorOverviewRuler.errorForeground` | `OverviewRulerErrorBrush` | Composes over the background |
| `editorOverviewRuler.warningForeground` | `OverviewRulerWarningBrush` | Composes over the background |
| `editorOverviewRuler.infoForeground` | `OverviewRulerInformationBrush` | Composes over the background |
| `editorOverviewRuler.findMatchForeground` | `OverviewRulerFindMatchBrush` | Composes over the background |
| `editorError.foreground` | `DiagnosticsRendererErrorBrush` | Composes over the background |
| `editorWarning.foreground` | `DiagnosticsRendererWarningBrush` | Composes over the background |
| `editorInfo.foreground` | `DiagnosticsRendererInformationBrush` | Composes over the background |
| `editorHint.foreground` | `DiagnosticsRendererHintBrush` | Composes over the background |
| `editorIndentGuide.background1`, then `editorIndentGuide.background` | `IndentationGuideRendererBrush` | Keeps the alpha |
| `editorIndentGuide.activeBackground1`, then `editorIndentGuide.activeBackground` | `IndentationGuideRendererBrushActive` | Keeps the alpha |
| `editorBracketHighlight.foreground1` | `BracketPairColorizerDepth1Brush` | Composes over the background |
| `editorBracketHighlight.foreground2` | `BracketPairColorizerDepth2Brush` | Composes over the background |
| `editorBracketHighlight.foreground3` | `BracketPairColorizerDepth3Brush` | Composes over the background |
| `editorBracketHighlight.unexpectedBracket.foreground` | `BracketPairColorizerUnmatchedBrush` | Composes over the background |
| `editorBracketMatch.background` | `BracketPairColorizerMatchBrush` | Keeps the alpha |
| `editorGutter.modifiedBackground` | `ChangeMarkerMarginMarkerBrush` | Composes over the background |
| `editorGutter.foldingControlForeground` | `FoldingChevronMarginBrush` | Composes over the background |
| `diffEditor.insertedLineBackground` | `DiffPanelAddedLineBrush` | Keeps the alpha |
| `diffEditor.insertedTextBackground` | `DiffPanelAddedWordBrush` | Keeps the alpha |
| `diffEditor.removedLineBackground` | `DiffPanelRemovedLineBrush` | Keeps the alpha |
| `diffEditor.removedTextBackground` | `DiffPanelRemovedWordBrush` | Keeps the alpha |

The colors of the workbench, such as the tree list, the tabs, the quick pick and the message box, are not
read, and neither are the fonts of a theme or a `tokenColors` that names a TextMate theme file instead of
listing rules.

## Follow the motion preference

An animation that a package or a host runs reads `MotionPreference.AreAnimationsEnabled` when it starts, and jumps to
its end value while the property is `false`. The type is in `Nickelony.Toolkit.Theming.Wpf` and
`Nickelony.Toolkit.Theming.Avalonia`.

- **WPF reads `SystemParameters.ClientAreaAnimation`.** `MotionPreference.Changed` is raised when the system reports a
  change.
- **Avalonia exposes no such setting.** Windows reads the system setting each time the property is read, and every other
  platform answers `true` until the host sets `MotionPreference.AreAnimationsEnabledOverride` from a source of its own.
  Setting the override raises `Changed`; a change of the Windows setting while the program runs reaches the next read.
- **`Changed` is a static event.** A subscriber that outlives its owner keeps the owner alive, so it unsubscribes when the
  owner goes away.

## What stays out

- A package ships no fallback theme for a missing Avalonia include, because a theme loaded into a control's own
  resources would outrank the overrides of the host.
- The theme files are not shared between engines. Triggers, selectors and key forms differ, so each engine writes its
  own, and `LooklessParityGuardTests` compares the keys, the template parts and the states of the two.
