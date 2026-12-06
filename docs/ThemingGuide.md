# Theming guide

A lookless control keeps its behavior in code and its look in a theme, so a host changes one key, one property
or the whole template without touching the control. This guide owns what a host includes, how it selects
Light, Dark or high contrast, how it overrides a few keys, how it imports a Visual Studio Code theme, and how
a host follows the motion preference. The [lookless controls design](LooklessControlsDesign.md) gives the
reasons.

- [Editor and drawn-surface keys](ThemingEditorKeysGuide.md) owns how the text editor, the drawn surfaces and
  the AvalonDock tabs take their look from the theme, and the tables that name each key.

## The packages that hold a lookless control

| Package | Controls | Key holder |
| --- | --- | --- |
| `Nickelony.Toolkit.Modal.Wpf`, `Nickelony.Toolkit.Modal.Avalonia` | `ModalOverlay` | `ModalResourceKeys` |
| `Nickelony.Toolkit.Dialogs.Wpf`, `Nickelony.Toolkit.Dialogs.Avalonia` | `DialogFrame` | `DialogsResourceKeys` |
| `Nickelony.Toolkit.MessageBox.Wpf`, `Nickelony.Toolkit.MessageBox.Avalonia` | `MessageBoxContent` | `MessageBoxResourceKeys` |
| `Nickelony.Toolkit.QuickPick.Wpf`, `Nickelony.Toolkit.QuickPick.Avalonia` | `QuickPickBox` | `QuickPickResourceKeys` |
| `Nickelony.Toolkit.ColorPicker.Wpf`, `Nickelony.Toolkit.ColorPicker.Avalonia` | `ColorSquare`, `ColorSlider`, `ColorSwatchGrid`, `ColorPicker`, `ColorPickerButton` | `ColorPickerResourceKeys` |
| `Nickelony.Toolkit.TreeList.Wpf`, `Nickelony.Toolkit.TreeList.Avalonia` | `TreeListView`, `TreeListRowElement` | `TreeListResourceKeys` |
| `Nickelony.Toolkit.DragAndDrop.Wpf`, `Nickelony.Toolkit.DragAndDrop.Avalonia` | `DropLine`, `DropHighlight`, `DropHint`, `DragPreview` | `DragAndDropResourceKeys` |
| `Nickelony.Toolkit.NumericUpDown.Wpf` (WPF only) | `NumericUpDown` | `NumericUpDownResourceKeys` |
| `Nickelony.CodeKit.Editor.Wpf`, `Nickelony.CodeKit.Editor.Avalonia` | `FindBar`, `DiffPanel`, `MergePanel`, the editor surface and its drawn surfaces, which the [editor and drawn-surface keys](ThemingEditorKeysGuide.md) lists, plus the find matches and the tints and icons of a diff, a merge and an inline review | `EditorResourceKeys` |
| `Nickelony.CodeKit.Documents.Views.Wpf`, `Nickelony.CodeKit.Documents.Views.Avalonia` | `ChangeReviewPanel` | `DocumentViewsResourceKeys` |
| `Nickelony.CodeKit.LanguageFeatures.Wpf`, `Nickelony.CodeKit.LanguageFeatures.Avalonia` | `FeaturePopupChrome`, `BreadcrumbBar`, `StickyScrollStrip`, the completion popup, the completion tooltip, the code-action menu and the list of the breadcrumb siblings, and the drawn surfaces that the [editor and drawn-surface keys](ThemingEditorKeysGuide.md) lists | `LanguageFeaturesResourceKeys` |
| `Nickelony.CodeKit.Markdown.Wpf`, `Nickelony.CodeKit.Markdown.Avalonia` | The colors of rendered Markdown, which no other control owns | `MarkdownResourceKeys` |
| `Nickelony.CodeKit.Chat.Wpf`, `Nickelony.CodeKit.Chat.Avalonia` | `ChatTranscriptView` | `ChatResourceKeys` |
| `Nickelony.Toolkit.Docking.AvalonDock.Wpf` (WPF only) | The tab strip, the tabs and the menu button of a document pane | `EditorAvalonDockResourceKeys` |

Each of these packages ships its theme beside its controls and declares a static `{Package}ResourceKeys`
class. Its properties are the keys, named exactly as the key string and typed `ComponentResourceKey` in WPF
and `string` in Avalonia. Its `Uri` properties name the theme files, so a host spells no `pack://` or
`avares://` address. In the examples below, `Keys` stands for the key holder of a package.

A key that is the same in every variant, such as a glyph geometry, is defined once in the file of the control.
A key that a host defines, such as the style of the message box buttons, is declared and left undefined by the
theme. The change review panel is the other form of a style key: its theme defines the flat style of its buttons and the
style of its list rows under `ChangeReviewPanelButtonStyle` and `ChangeReviewPanelListRowStyle` (WPF), so the panel looks
the same without a host, and a style that a host defines under the same key replaces it, or extends it with `BasedOn` the
package style. Avalonia names the same two styles by the classes `ChangeReviewPanelButtonStyleClass` and
`ChangeReviewPanelListRowStyleClass`, which the buttons and the rows carry and a host selects; the package styles sit in the styles
of the application, so a host style on the class wins from the styles of a window, or from later in the styles of the application.
The pressed keys of the buttons and, on Avalonia, the row hover key are declared and left undefined as well: a pressed button
shows the hover keys until a host defines the pressed ones, and an Avalonia row keeps the hover of the platform theme until a
host defines the row hover key. The theme of the message box includes the theme of the modal that shows it as an overlay, and the theme of the
chat transcript includes the theme of the Markdown renderer that draws its messages (the Dark file on WPF, the whole theme
on Avalonia), so a host that includes the one needs no second include. A host that includes both does no harm.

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

A template of the host that lacks a part leaves the behavior of that part off and never throws. A part that a
package control cannot work without logs one warning for the control type and the part, through the Avalonia
logger or, in WPF, through `Trace`:

| Control | Part |
| --- | --- |
| `MessageBoxContent` | `PART_Buttons` |
| `TreeListView` | `PART_Canvas` |
| `QuickPickBox` | `PART_Input` and `PART_List` |
| `ColorPickerButton` | `PART_Swatch` |
| `ColorSlider` | `PART_Track` |
| `ColorSquare` | `PART_Surface` |
| `ColorSwatchGrid` | `PART_Items` |
| `NumericUpDown` | `PART_Input` |

A control of the host's own calls `MissingTemplateReporter.ReportMissingPart(this, partName)` for a part of
its own, and any other part logs nothing.

## Select Light, Dark or high contrast

| Variant | WPF | Avalonia |
| --- | --- | --- |
| Light | The default; `Themes/Light.xaml` is merged by `Generic.xaml`. | `RequestedThemeVariant` is `Light`. |
| Dark | Merge `Themes/Dark.xaml` into the application resources; replace it with `Light.xaml`, or remove it, to go back. | `RequestedThemeVariant` is `Dark`. |
| High contrast | WPF loads `Themes/Classic.xaml`, which reads every key from `SystemColors`. The host merges no variant while `SystemParameters.HighContrast` is set. | `ThemeVariantResolver.Follow(application, requested)` assigns the `HighContrast` variant while the platform asks for high contrast, and the requested variant otherwise. |

- **A merged `Dark.xaml` outranks the themed dictionary.** A WPF host merges no variant while
  `SystemParameters.HighContrast` is set, so the system colors reach the controls.
- **The `HighContrast` variant inherits Dark.** An entry of an Avalonia theme dictionary that lacks a key falls back to
  the `Dark` entry.
- **Fluent has no high-contrast variant, so the toolkit ships a `HighContrast` entry of its own.**
  `ThemeVariantResolver.Follow` assigns the resolved variant to `RequestedThemeVariant` now, and assigns it
  again when `PlatformSettings.ColorValuesChanged` is raised, until its subscription is disposed. A host that
  wants one assignment calls `ThemeVariantResolver.Resolve`.
- **A host writes the HighContrast entry of its own keys with `x:Static`.** The XAML converter of a theme variant reads
  the built-in variants only, so the key is `{x:Static theming:ThemeVariantResolver.HighContrast}`.

## Change a few keys

| Level | WPF | Avalonia | Reaches |
| --- | --- | --- | --- |
| One key, every variant | `Application.Current.Resources[Keys.Key] = brush` | `Application.Current.Resources[Keys.Key] = brush` | Every control of the application |
| One key, one variant | The key in a dictionary of the host's own, merged after every package theme file, including a file that includes another package's | The key in the host's `Dark` entry of `ThemeDictionaries` | That variant |
| One subtree | The key in the `Resources` of an ancestor | The key in the `Resources` of an ancestor, or a `ThemeVariantScope` | The controls below it |
| One property | A `Style` for the control type | A `Style` that selects the control type | The controls the selector matches |
| One control | A local value, or a `Template` | A local value, or `Theme` | That control |

A host retemplates only when it needs another structure: WPF sets `Template` and Avalonia sets `Theme` to a
`ControlTheme` that declares its own template. What a template that lacks a part does is described under
[Include a theme](#include-a-theme).

The drag preview is the one control that shows in a window of its own, which does not inherit the resources of
the element that started the drag. `DragPreviewPresenter.Show` therefore resolves each key of `DragPreview`
once, on that element, and sets the values in the resources of the preview. An override on an ancestor of the
source reaches the preview, and a variant switch reaches the next drag. Avalonia also gives the preview window
the theme variant of the source.

A key that a host reads in its own template of the preview, and that is no key of the package, resolves
through the application resources and the theme dictionaries.

## Import a Visual Studio Code theme

`ColorThemeReader` of `Nickelony.CodeKit.ColorThemes` reads the color theme file of Visual Studio Code and returns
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
TokenStyle style = theme.SemanticTokenStyles.Resolve(token.Type, token.Modifiers);
```

A host that colors semantic tokens with `SemanticTokensColorizer` passes it a
`ThemeSemanticTokenStyleResolver` over `theme.SemanticTokenStyles` instead of resolving each token itself, as the
[semantic tokens](EditorLanguageFeaturesDecorationsGuide.md#semantic-tokens) section of the language-features
guide describes.

- **The syntax is the one Visual Studio Code reads.** Comments and trailing commas are allowed.
- **An `include` names another theme file.** Its path is relative to the folder of the file that names it. The
  including file wins a color, and its rules come after the included rules. A chain that leads back to a file,
  or nests too deeply, is an issue.
- **`ReadFileAsync` reads the files without blocking the caller.** It takes the arguments of `ReadFile` and a
  `CancellationToken`, reads the file and its includes with asynchronous file reads, and returns the same result.
  A canceled token throws `OperationCanceledException`. The parsing itself is synchronous.
- **The kind comes from the host, then the file, then the background.** The `kind` argument of `ReadFile`
  wins. Without it, the reader takes the `type` of the file, which is `dark`, `light`, `hc` or `hcLight`.
- **Without a `type`, the background decides.** The kind is Light when the luma of `editor.background` is
  in the upper half of the range, Dark otherwise, and Dark when the file sets no background.
- **The `uiTheme` of the extension names the kind.** Visual Studio Code names a theme's kind in the `uiTheme`
  of the extension that contributes the file, and the light themes it ships have no `type`.
- **A host maps `uiTheme` to the `kind` argument.** A host that reads `package.json` maps `vs` to Light,
  `vs-dark` to Dark, `hc-black` to HighContrast, and `hc-light` to HighContrastLight, and passes the result as
  `kind`.
- **A high-contrast theme needs the argument or the `type`.** The background gives only Light or Dark, so it
  cannot name a high-contrast kind.
- **A fault is a result, not an exception.** The `ColorThemeIssue` holds the file, which is the included file
  when the fault lies there, and the one-based line and column. Text that is not JSON, a member of the wrong
  shape, and an unreadable include each produce one. The issue of a file or an include that cannot be read keeps
  the caught exception in `ColorThemeIssue.Exception`, for a host that logs it.
- **`ColorTheme.WorkbenchColors` holds the raw `colors` of the file.** `Colors` holds the keys of the editor that
  the reader maps, resolved and composed. `WorkbenchColors` holds every entry of the file that parses as a color, keyed by
  the key of Visual Studio Code exactly as written (for example `list.hoverBackground`), after the `include` chain is
  merged, with the alpha of a `#RRGGBBAA` value kept and nothing composed over anything. A host that themes its own
  shell from the same file reads it; an entry that is no color is left out, and a theme built by hand has an empty map.
- **The editor keys are always present.** A key of the editor itself that the file leaves out takes the Dark or
  the Light color of its package, chosen by the kind of the theme, so a theme that sets a few colors still looks whole.
- **The keys beside the editor are present only when the file describes them.** The 39 keys of the
  breadcrumb bar, the sticky scroll strip, the popups, the inline decorations and the Markdown renderer
  (the rows of the table below from `breadcrumb.background` on) are left out of `ColorTheme.Colors` when the file
  does not describe them, so `EditorThemeColorApplier.Apply` leaves the host's own mapping of those surfaces
  alone. A key that stands alone, such as `editorInlayHint.foreground`, is described by its own source.
- **A bar, a menu or a popup is written whole or not at all.** Its text is drawn over its background, so the
  colors of one surface come from one theme. A surface is described by a key of the file that belongs to it alone,
  and a key that several surfaces share (`editor.foreground`, `editorWidget.background`,
  `editorWidget.foreground`, `editorWidget.border`, `textLink.foreground`) describes none of them. The exception is
  `editor.background`, which describes the breadcrumb bar and the sticky scroll strip: they sit on the editor surface and
  take its colors, as they do in VS Code, unless the file gives them colors of their own. A described surface
  writes every one of its keys, from the file where it sets one and from the Dark or the Light colors of the
  package otherwise, so a Light theme on a Dark host never leaves light text over a dark popup or the reverse.

  | Surface | The file keys that describe it |
  | --- | --- |
  | Breadcrumb bar | `breadcrumb.background`, `breadcrumb.foreground`, `editor.background` |
  | Breadcrumb menu | `breadcrumbPicker.background` |
  | Sticky scroll strip | `editorStickyScroll.background`, `editor.background` |
  | Hover and its Markdown | `editorHoverWidget.background`, `editorHoverWidget.foreground`, `editorHoverWidget.border`, `textBlockQuote.border`, `textCodeBlock.background` |
  | Completion popup, its tooltip and the Markdown in the tooltip | `editorSuggestWidget.background`, `editorSuggestWidget.foreground`, `editorSuggestWidget.border` |
  | Code action menu | `editorActionList.background`, `editorActionList.foreground` |
- **High-contrast kinds take the Dark colors, and `HighContrastLight` takes the Light colors.** They do so
  because the contrast of a theme follows the operating system.
- **Alpha follows the surface.** A color that a surface draws over the text keeps its alpha, so a selection or
  a find match shows the text through it. A text or stroke color is composed over the editor background, so it
  looks the same everywhere. The last column of the table says which.
- **What the reader cannot use is logged.** A key that no surface reads is logged once for the read, at
  information level, with the number of keys and the first of them.
- **A color or a selector that is invalid is left out.** A color that is no hexadecimal color, and a selector
  that is no semantic token selector, is logged as a warning and left out.
- **A semantic token takes the most specific rule per property.** Rules rank in this order: an exact type
  before `*`, more modifiers before fewer, a rule that names a language before one that does not, and a later
  rule before an earlier one.
- **Each property comes from the first rule that sets it.** The foreground and each font trait are taken
  separately, and a token that no rule styles resolves to a style without formatting, so the TextMate colors
  show through.

`EditorThemeColorApplier.Apply` writes each color as a solid brush under its key, as the override of [a few
keys](#change-a-few-keys) does, so it outranks the Light and Dark entries. The drawn surfaces and the styles
follow the write without a redraw by the host. The handle that `Apply` returns puts back what the write
replaced, so disposing it returns the editors to the theme variant. Only a key that the dictionary holds itself counts as
replaced: a brush that a merged dictionary supplies stays with that dictionary, so a later swap of the merged palette still shows. A host disposes the handle of the previous theme
before it applies the next one, so a key that the next theme does not name shows its own value again, which is the
mapping of the host for a key beside the editor. Handles can be disposed in any order: a handle puts a key back only
while the key still holds its brush, so a value that the host writes under a key after the write stays. The map also colors the breadcrumb bar, the sticky
scroll strip, the hover and signature popup, the completion popup, the code-action menu, the inline decorations and
the rendered Markdown, so one `Apply` themes every surface beside the editor. The Markdown that the completion tooltip shows reads the keys of the tooltip, which the tooltip gives the renderer through `EditorThemeColorApplier.AliasKeys`, so a theme that describes the hover and not the completion popup (or the reverse) leaves the documentation readable in both. A name that no key of
`EditorResourceKeys`, of `LanguageFeaturesResourceKeys` or of `MarkdownResourceKeys` carries is skipped, and so is a
name of a package that the application does not ship. The holders of the language features and of the Markdown renderer are found by
name. The `DynamicDependency` attributes of the applier keep them and the keys of the editor in a trimmed Avalonia application, and a
host that ships neither package publishes trimmed without a trim warning. A holder whose assembly is present but cannot load is left
out once with a trace warning, not rethrown by every later `Apply`.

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
| `diffEditor.insertedTextBackground` | `DiffPanelAddedInlineBrush` | Keeps the alpha |
| `diffEditor.removedLineBackground` | `DiffPanelRemovedLineBrush` | Keeps the alpha |
| `diffEditor.removedTextBackground` | `DiffPanelRemovedInlineBrush` | Keeps the alpha |
| `breadcrumb.background`, then `editor.background` | `BreadcrumbBarBackground` | Composes over the background |
| `breadcrumb.foreground`, then `editor.foreground` | `BreadcrumbBarForeground` | Composes over the background |
| `toolbar.hoverBackground` | `BreadcrumbBarSegmentBackgroundHover` | Keeps the alpha |
| `toolbar.activeBackground` | `BreadcrumbBarSegmentBackgroundPressed` | Keeps the alpha |
| `breadcrumbPicker.background`, then `editorWidget.background` | `BreadcrumbBarMenuBackground` | Composes over the background |
| `editorWidget.foreground` | `BreadcrumbBarMenuForeground` | Composes over the background |
| `editorWidget.border` | `BreadcrumbBarMenuBorderBrush` | Composes over the background |
| `editorStickyScroll.background`, then `editor.background` | `StickyScrollStripBackground` | Composes over the background |
| `editor.foreground` | `StickyScrollStripForeground` | Composes over the background |
| `editorHoverWidget.background` | `FeaturePopupChromeBackground` | Composes over the background |
| `editorHoverWidget.foreground` | `FeaturePopupChromeForeground` | Composes over the background |
| `textLink.foreground` | `FeaturePopupChromeLinkForeground` | Composes over the background |
| `editorHoverWidget.border` | `FeaturePopupChromeBorderBrush` | Composes over the background |
| `editorSuggestWidget.background` | `CompletionPresenterPopupBackground` | Composes over the background |
| `editorSuggestWidget.foreground` | `CompletionPresenterPopupForeground` | Composes over the background |
| `editorSuggestWidget.border` | `CompletionPresenterPopupBorderBrush` | Composes over the background |
| `editorSuggestWidget.background` | `CompletionPresenterTooltipBackground` | Composes over the background |
| `editorSuggestWidget.foreground` | `CompletionPresenterTooltipForeground` | Composes over the background |
| `editorSuggestWidget.border` | `CompletionPresenterTooltipBorderBrush` | Composes over the background |
| `textLink.foreground` | `CompletionPresenterTooltipLinkForeground` | Composes over the background |
| `textBlockQuote.border` | `CompletionPresenterTooltipMarkdownBorderBrush` | Composes over the background |
| `textCodeBlock.background` | `CompletionPresenterTooltipCodeBackground` | Composes over the background |
| `descriptionForeground` | `CompletionPresenterTooltipMutedForeground` | Composes over the background |
| `editorActionList.background`, then `editorWidget.background` | `CodeActionPresenterMenuBackground` | Composes over the background |
| `editorActionList.foreground`, then `editorWidget.foreground` | `CodeActionPresenterMenuForeground` | Composes over the background |
| `editorWidget.border` | `CodeActionPresenterMenuBorderBrush` | Composes over the background |
| `editor.wordHighlightTextBackground` | `DocumentHighlightRendererTextBrush` | Keeps the alpha |
| `editor.wordHighlightBackground` | `DocumentHighlightRendererReadBrush` | Keeps the alpha |
| `editor.wordHighlightStrongBackground` | `DocumentHighlightRendererWriteBrush` | Keeps the alpha |
| `editorInlayHint.foreground` | `InlayHintGeneratorForeground` | Composes over the background |
| `editor.inlineValuesForeground` | `InlineValueGeneratorForeground` | Composes over the background |
| `editorGhostText.foreground` | `InlineCompletionGeneratorForeground` | Composes over the background |
| `editorCodeLens.foreground` | `CodeLensControllerFactoryLensForeground` | Composes over the background |
| `editorLink.activeForeground`, then `textLink.foreground` | `DocumentLinkColorizerForeground` | Composes over the background |
| `editorHoverWidget.foreground` | `MarkdownRendererForeground` | Composes over the background |
| `textLink.foreground` | `MarkdownRendererLinkForeground` | Composes over the background |
| `textBlockQuote.border` | `MarkdownRendererBorderBrush` | Composes over the background |
| `textCodeBlock.background` | `MarkdownRendererCodeBackground` | Composes over the background |
| `descriptionForeground` | `MarkdownRendererMutedForeground` | Composes over the background |

The colors of the workbench, such as the tree list, the tabs, the quick pick and the message box, are not
read, and neither are the fonts of a theme or a `tokenColors` that names a TextMate theme file instead of
listing rules.

## Follow the motion preference

An animation that a package or a host runs reads `MotionPreference.AreAnimationsEnabled` when it starts, and
jumps to its end value while the property is `false`. Each of `Nickelony.Toolkit.Theming.Wpf` and
`Nickelony.Toolkit.Theming.Avalonia` holds a `MotionPreference` class.

- **WPF reads `SystemParameters.ClientAreaAnimation`.** `MotionPreference.Changed` is raised when the system reports a
  change.
- **Avalonia has no system setting to subscribe to.** `AreAnimationsEnabled` reads the Windows setting each
  time it is read. Every other platform answers `true` until the host sets
  `MotionPreference.AreAnimationsEnabledOverride` from a source of its own.
- **A change of the Windows setting raises no event.** It reaches the next read. Setting the override raises
  `Changed` when the answer changes.
- **`Changed` is a static event.** A subscriber that outlives its owner keeps the owner alive, so it unsubscribes when the
  owner goes away.

## What stays out

- A package ships no fallback theme for a missing Avalonia include, because a theme loaded into a control's own
  resources would outrank the overrides of the host.
- The theme files are not shared between engines. Triggers, selectors and key forms differ, so each engine writes its
  own, and `LooklessParityGuardTests` compares the keys, the template parts and the states of the two.
