# Editor and drawn-surface keys

This page owns the keys that set the look of the text editor, the drawn surfaces and the AvalonDock tabs, and
[the theming guide](ThemingGuide.md) owns how a host includes and overrides them.

## The text editor and the drawn surfaces

The engine colors its text editor from the colors of the system, and a style of another assembly never reaches
an engine type by itself. `EditorSurface.ApplyStyle(editor)` therefore styles an editor, its text area and its
text view with the keys that start with `EditorSurface`. WPF applies three keyed styles
(`EditorResourceKeys.EditorSurfaceStyle`, `EditorSurfaceTextAreaStyle` and `EditorSurfaceTextViewStyle`), and
Avalonia adds the style class `EditorResourceKeys.EditorSurfaceStyleClass`.

A host that creates an editor of its own calls `EditorSurface.ApplyStyle(editor)` and never applies the styles
or the class by hand, because the call also starts the followers that keep the current-line outline (every
engine) and the scroll bars (Avalonia) in step with the keys. An editor that never asks keeps the look of the
engine.

The style also sets what the keys cannot hold. The selection gets no foreground and no border of its own, so
the selected text keeps its syntax colors, and the lines get the height ratio 1.35.

A style cannot build the pen of the current-line border, because a pen needs two keys that follow a variant. `ApplyStyle`
therefore keeps the `CurrentLineBorder` of the text view in step with `EditorSurfaceCurrentLineOutlineBrush` and
`EditorSurfaceCurrentLineOutlineThickness`, and leaves a border that the host assigned to the text view alone.

The scroll bars inside the editor are thin and float over the text instead of taking a column beside it. WPF puts implicit
styles of the scroll bar and the scroll viewer in the resources of the editor style. Avalonia keeps the size and the thumb
colors that its scroll bar reads by name in the resources of the editor, so a scroll bar outside the editor keeps the look
of the system. `EditorSurfaceScrollBarThickness` and the three `EditorSurfaceScrollBarThumbBackground` keys change them,
and the WPF thumb takes its corner radius from `EditorSurfaceScrollBarThumbCornerRadius`, which Avalonia has no twin for,
because the thumb of its theme shapes itself.

The completion popup is an engine control that a presenter creates, so it takes the same route. The WPF popup
applies two keyed styles with `SetResourceReference`, one for the border that frames the list and one for the
tooltip (`LanguageFeaturesResourceKeys.CompletionPresenterPopupStyle` and `CompletionPresenterTooltipStyle`).
The Avalonia popup adds the style classes `CompletionPresenterPopupStyleClass` to the completion list and
`CompletionPresenterTooltipStyleClass` to the tooltip.

The keys that start with `CompletionPresenterPopup` give the frame its colors and border, and
`CompletionPresenterTooltip` gives the tooltip its colors, border and padding. `CompletionPresenterRowBackgroundHover`
gives the row of the list under the pointer a background, which a selected row does not take. In WPF it is transparent
by default, so a row shows the hover that the platform theme draws until a host gives the key a color. In Avalonia
the theme gives it no value: the hover of the platform theme shows until a host defines the key, which the popup reads
when it opens, when its theme variant changes and when its resources change, and the key then wins over that hover. The
side and the offset of the tooltip are the options `TooltipPlacement` and `TooltipHorizontalOffset` of
`CompletionPresentationOptions`, because they decide layout.

The code-action menu does the same with the keys that start with `CodeActionPresenterMenu`, the keyed style
`CodeActionPresenterMenuStyle` in WPF and the style class `CodeActionPresenterMenuStyleClass` in Avalonia. The
items of the menu keep the styling of the platform, so the highlight of an item follows the platform menu
highlight.

`BreadcrumbBar` and `StickyScrollStrip` are lookless controls that create their segments and rows themselves
and show them in a host part of their template, so a test or a host reads the segments without a template. A
segment of the bar and the list of its siblings are platform controls that the bar creates, so the bar styles
them like the code-action menu.

WPF applies the keyed styles `BreadcrumbBarSegmentStyle` and `BreadcrumbBarMenuStyle`, and Avalonia adds the
style classes `BreadcrumbBarSegmentStyleClass` and `BreadcrumbBarMenuStyleClass`. A segment follows the
foreground of the bar. The Avalonia strip is a layer of the text view, which gives it no logical parent, so
the factory of the controller sets the text view as its parent, and the strip gets its template and follows a
switch of the variant.

Rendered Markdown is no control either. An emitter writes a resource reference to a key of `MarkdownResourceKeys` on each
element it creates while the `MarkdownRenderTheme` sets no color, so the content follows the variant of the hover, the
transcript or the preview that shows it, with no render. A color the theme sets is an explicit override.

A renderer, a colorizer, a generator or a margin is no element and so cannot refer to a resource. It reads its
brushes and pens through a `ThemeResourceSource<T>` of `Nickelony.Toolkit.Theming.Wpf` or
`Nickelony.Toolkit.Theming.Avalonia`, which resolves the key through the control it draws on and raises one
event when a switch of the variant or an override changes it.

The surface keeps the value in a field and invalidates its layer on the event, so no draw call looks a
resource up. A brush that a host assigns to the surface outranks the key, and assigning `null` returns to it.
A pen is two keys, a brush and a thickness, and a pen whose thickness the geometry fixes, such as a squiggle,
has the brush key alone.

The source holds a fallback, so a host that never included an Avalonia theme still sees the surface. The fallback repeats the
Light value of its key, and `LooklessParityGuardTests` compares each fallback in code with the Light entry of every engine.

### The keys of the editor look and the drawn surfaces

Each key is declared in `EditorResourceKeys` or `LanguageFeaturesResourceKeys`, and every variant of each engine defines
every color key below, so a host overrides one by name as [Change a few keys](ThemingGuide.md#change-a-few-keys) shows.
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
| `EditorSurface` | `EditorSurfaceScrollBarThumbCornerRadius` | The corner radius of the thumb of a scroll bar of the editor, a `CornerRadius` that defaults to `3` (WPF only) |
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
| `CodeActionMargin` | `CodeActionMarginIconBrush` | The fill of the code-action light bulb in the gutter, amber in the Dark variant, a deeper amber in the Light one and the gray of the system in Classic |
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

A tab draws no accent stripe and no inset by default. A host opts in by setting the thickness of the stripe, for example
to `2`, and the two brushes: the selected tab takes `EditorAvalonDockPresenterTabAccentBrush` while its group holds the
active document and `EditorAvalonDockPresenterTabAccentBrushInactive` while the focus is elsewhere. Only one document
is active in a manager, so the selected tab of every other group and of every floating window takes the inactive brush,
and so does every group while a tool window has the focus. To make the
selected tab take the editor background, the host sets `EditorAvalonDockPresenterTabBackgroundSelected` to the brush
of `EditorSurfaceBackground`.

A tab has the same size and padding in every state, so its title stays at one pixel whether the tab is selected,
under the pointer, unsaved or pinned. `EditorAvalonDockPresenterTabPadding` (default `12,0,8,0`) and
`EditorAvalonDockPresenterTabMargin` (default `0`) size every tab, and a change of either reaches the open tabs. The
header ends in a slot of 16 by 16 device-independent pixels, which is always reserved. A tab with unsaved text shows
a dot in the slot in every state, and the dot turns into the close button, or into the pin of a pinned tab, only
while the pointer is over the slot. A tab with no unsaved text shows the close button while the pointer is over the
tab or the tab is selected, and the pin of a pinned tab always. The dot takes the color of the title in the state of
the tab, which the `...TabForeground`, `...TabForegroundHover` and `...TabForegroundSelected` keys give, so a theme
that gives each of them contrast against the matching `...TabBackground` key gives the dot that contrast. The
close button is the adapter's, drawn from `EditorAvalonDockPresenterTabCloseGeometry` and stroked in the color
of the title, so the theme of AvalonDock gives the tabs of the editor area no close glyph. The close button and the
pin take their hover and pressed backgrounds from the two `...TabCloseBackground` keys. The theme of the library
also sets no padding or size of the header item there.

The menu of a panel draws no icons unless the host asks. A host that sets `ShowDefaultPanelMenuIcons` in the
options of the presenter gets a line glyph before each item whose icon the `GetPanelMenuIcon` hook leaves out,
drawn from the `...PanelMenu...Geometry` keys in a 16 by 16 box and stroked in the color of the text of the
item, so the color follows the theme and a disabled item dims its glyph. A host that wants other shapes defines
a key as the geometry it wants, and a change reaches the open menu.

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
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabStripPadding` | The inset of the tabs from the left edge of the strip; the default is no inset |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabPadding` | The padding inside a tab, around its icon, title and the slot at its end, a `Thickness`; the default is `12,0,8,0` |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabMargin` | The margin around a tab, a `Thickness`; the default is zero |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabCloseBackgroundHover` | The background of the close button and of the pin of a tab while the pointer is over the button, drawn with a corner radius of 3; the default is a subtle translucent tint |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabCloseBackgroundPressed` | The background of the close button and of the pin of a tab while the button is pressed; the default is a stronger tint |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabCloseGeometry` | The glyph of the close button of a tab, a `Geometry` drawn in the 16 by 16 slot at the end of the tab; the default is an X |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabAccentBrush` | The brush of the accent stripe along the top edge of the selected tab while its group holds the active document; the default draws none |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabAccentBrushInactive` | The brush of the accent stripe of the selected tab while its group does not hold the active document |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterTabAccentThickness` | The height of the accent stripe, in device-independent pixels; the default is zero |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterMenuButtonBackground` | The background behind the arrow of the button that lists the tabs of a pane |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterMenuButtonForeground` | The color of the arrow of the button that lists the tabs of a pane |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterMenuButtonStyle` | The style of the button that lists the tabs of a pane, a `Style` for a toggle button; the default is the style of the toggle button of a tool bar |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterPanelMenuFloatGeometry` | The glyph before the Float item of the menu of a panel, a `Geometry` drawn in a 16 by 16 box and stroked in the color of the text of the item; the default is a window that lifts off another one |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterPanelMenuDetachToWindowGeometry` | The glyph before the Window item of the menu of a panel; the default is a window with an arrow that leaves it |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterPanelMenuDockGeometry` | The glyph before the Dock item of the menu of a panel; the default is a frame with a pane in its left part |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterPanelMenuDockAsDocumentGeometry` | The glyph before the Dock as Tabbed Document item of the menu of a panel; the default is a window with two tabs |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterPanelMenuAutoHideGeometry` | The glyph before the Auto Hide item of the menu of a panel; the default is a pin on its side |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterPanelMenuCloseGeometry` | The glyph before the Close item of the menu of a panel; the default is an X |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterPanelMenuHideGeometry` | The glyph before the Hide item of the menu of a panel; the default is an eye with a slash |
| `EditorAvalonDockPresenter` | `EditorAvalonDockPresenterForegroundDisabled` | The color of the text of a disabled pane and of a disabled tab |
