# Lookless controls - design rationale

A control is **lookless** when its class holds behavior and its look lives in a theme that a host can change
in part or replace whole. This note decides how every visual control of the editor bindings and the Toolkit
adapters keeps the two apart in WPF and in Avalonia, from one shared source.

The rest of the note is in three pages:

- [Lookless controls - shape and names](LooklessControlsShapeDesign.md) owns the shape of a lookless control
  and its names, such as the template parts, the states and the resource keys.
- [Lookless controls - themes and drawn surfaces](LooklessControlsThemesDesign.md) owns the theme files and
  their Light, Dark and HighContrast variants, the drawn surfaces, the content that follows a variant, and
  drag and drop.
- [Lookless controls - records, tests and cost](LooklessControlsRecordsDesign.md) owns the fate of the theme
  records, the tests, the cost of a template, and the rejected alternatives.

The table gives the page of each section of the note.

| Sections | Page |
| --- | --- |
| 1. Why, 2. What the engines do, 3. Classification | This page |
| 4. The shape of a lookless control, 5. Names | [Shape and names](LooklessControlsShapeDesign.md) |
| 6. Themes, 7. Drawn surfaces, 8. Content that follows a variant, 9. Drag and drop | [Themes and drawn surfaces](LooklessControlsThemesDesign.md) |
| 10. The theme records, 11. Tests, 12. Cost, 13. Rejected alternatives | [Records, tests and cost](LooklessControlsRecordsDesign.md) |

## 1. Why

A control that composes its chrome in code and paints it, brush by brush, from an options record has these
costs:

- **A look has one door.** A host restyles a control by building a whole record and handing it over. An engine
  style, a resource or a template reaches nothing.
- **The defaults disagree.** A WPF default reads `SystemColors` and an Avalonia default is a fixed color, so
  one call looks different per engine.
- **A change of theme is a walk.** The host applies a record again to every live presenter, margin and
  renderer.
- **Content keeps the colors of its render.** Markdown that a host renders into a themed popup holds fixed
  brushes, so after a variant switch the frame is Dark and the text stays Light until the host renders again.
- **Composed chrome cannot be retemplated.** A template that is parsed from a string or built in code gives a
  host no part to replace.

## 2. What the engines do

These facts hold for the engine versions the repository pins. Each rule below rests on one of them.

| Engine | Fact | The rule that rests on it |
| --- | --- | --- |
| WPF | `Themes/Generic.xaml` of an assembly that declares `ThemeInfo` styles every control of that assembly, and the host includes nothing. | A WPF host needs no include (section 6). |
| WPF | An implicit style in `Themes/Generic.xaml` reaches only the types of that assembly, so it never styles an engine type such as `TextBox`. | The code that creates an engine control applies our style by key (section 3). |
| WPF | A control that is not shown has no template. `ApplyTemplate` alone returns `false`, and `BeginInit` then `EndInit` make the control find its default style, with no window and no `Application`. | The test helper realizes a WPF control without a window (section 11). |
| WPF | A resource of a theme dictionary is found by `DynamicResource` only under a `ComponentResourceKey`. A plain string key in that dictionary resolves to nothing. | Every WPF key is a `ComponentResourceKey` (section 5). |
| WPF | A theme dictionary cannot alias a key with `StaticResource`, and a brush there cannot take its color from a `DynamicResource`: the XAML reader fails on the alias, and the brush cannot freeze. `x:Static` of a `SystemColors` member loads. | Each variant gives every key a value of its own, and the high-contrast dictionary reads system colors through `x:Static` (sections 5.3 and 6.2). |
| WPF | A key set in `Application.Resources`, in the `Resources` of a control or in those of an ancestor wins over the theme dictionary. | A host overrides a key where it likes (section 6). |
| WPF | A dictionary with the same keys, merged into `Application.Resources`, restyles the controls of a window or a popup at once, and so does an override in the `Resources` of the window. A realized control that is in neither keeps its old value, and an object outside the tree never updates. | A drawn surface follows a variant through an element in the tree (section 7). |
| WPF | A popup that a presenter builds in code, with only its placement target set, resolves resources through that target, so a swap or an override reaches its content while it is open and after it reopens. A separate window gets the keys of the theme dictionary and the overrides of `Application.Resources`, and loses an override that sits on an ancestor element only. | A popup needs no wiring beyond its placement target, and a window that shows a drag preview resolves the keys of its owner when the drag starts (section 9). |
| WPF | An element that holds a resource reference follows a swap: a `Run` of an emitted `FlowDocument`, an element with an attached property that holds the reference, and a templated control inside an adorner. | Emitted content refers to resources (section 8), a drawn surface binds to an element (section 7), and a drop indicator is a templated adorner (section 9). |
| WPF | A relative `Source` in a dictionary that `Generic.xaml` merges fails with "Cannot locate resource", and the pack form `/{Assembly};component/Themes/Light.xaml` resolves. | `Generic.xaml` merges by the pack form (section 6). |
| WPF | AvalonEdit declares its completion list, insight window and search panel as XAML resources of its own assembly: `codecompletion/completionlist.baml`, `codecompletion/insightwindow.baml`, `search/searchpanel.baml` and `themes/generic.baml`. Its editor, completion list and insight window take their default colors from `SystemColors`. | An engine control keeps its template, and ours adds a style by key (section 3). The editor needs that style too, or a Dark variant paints dark chrome around a white editor. |
| WPF | `SystemParameters.HighContrast` makes WPF select the `classic` theme. With `ThemeInfo(SourceAssembly, SourceAssembly)`, a `Themes/Classic.xaml` of the assembly then overrides the generic keys. Without an `Aero2.NormalColor.xaml`, WPF falls back to `Classic.xaml` on a normal desktop too, and an empty `Aero2.NormalColor.xaml`, `Aero.NormalColor.xaml` and `AeroLite.NormalColor.xaml` stop that. A change of the system theme drops the themed dictionaries and keeps the generic one. | High contrast is a third variant that needs no host code in WPF, and its system colors are read again at each change (section 6.2). |
| Avalonia | A theme is a `ControlTheme` that the type of the control selects, and the assembly of the control loads nothing by itself. `Themes/Fluent/AvaloniaEdit.xaml` declares one `ControlTheme` for each of `TextEditor`, `TextArea`, `CompletionList`, `CompletionListBox`, `CompletionTipContentControl`, `OverloadViewer` and `SearchPanel`, plus keyed icon geometries, and an editor without it never realizes its template. | Each package ships one style file, and the host includes it (section 6). |
| Avalonia | A control of ours whose theme is not included lays out at full size with no template. | Each lookless control reports a missing template (section 6.3). |
| Avalonia | A control gets its template when it is attached to a visual root. An unattached control gets none. | The test helper shows the control in the headless window (section 11). |
| Avalonia | The child of a popup, and a control that is only a visual child of another control, gets no theme until the popup or the host is its logical parent (`ISetLogicalParent`). A control that `TextView.InsertLayer` inserts has neither parent nor template until `SetParent` gives it the text view, and then it follows a variant switch. A margin in `TextArea.LeftMargins` has an `ItemsControl` as its logical parent, and it resolves and follows a key. | A popup or a layer host sets the logical parent of what it shows (section 3). |
| Avalonia | A `Light` and a `Dark` entry of `ThemeDictionaries` follow `RequestedThemeVariant` of the application at once for shown controls, and `ThemeVariantScope` does the same for a subtree. A plain key in `Application.Resources` overrides both entries, and the resources of an element outrank the application's. | A variant is a dictionary entry, and an override is a plain key (section 6). |
| Avalonia | A `ThemeVariant` created as `new ThemeVariant("HighContrast", ThemeVariant.Dark)` falls back to the `Dark` entry for a key it lacks. The platform reports `ContrastPreference` through `PlatformSettings.GetColorValues()`, and Fluent defines no high-contrast variant. The XAML converter of a variant reads the built-in variants only, so a custom entry is keyed `{x:Static}` of the variant object. | High contrast is a third variant that the host selects, and its entries are keyed by `ThemeVariantResolver.HighContrast` (section 6.2). |
| Avalonia | The resources of a `Style` are found by every control of the application, whatever its selector says, and those of a `ControlTheme` do not reach the controls that its template holds. The `Resources` of an element, with a `ThemeDictionaries` entry for each variant, reach the controls inside it. | A key of the engine that one group of controls alone may override, such as the border brush of the message box buttons, is a `HighContrast` entry in the `Resources` of the element that holds the group (section 6.2). |
| Avalonia | `GetResourceObservable` on an element in the tree reports the new value after a variant switch. Subscribed before the element is attached, it reports `UnsetValue`, then the value on attach, then the Dark value after a switch to Dark. | A drawn surface follows a variant through an element in the tree, and the source reads `UnsetValue` as unresolved (section 7). |
| Avalonia | A pseudo-class of the control selects a part in a theme, as in `^:selected:selection-active /template/ Path#PART_ExpanderGlyph`. | A state is a pseudo-class (section 5). |
| Both | Applying a template costs tens to hundreds of microseconds per control (measured on a development machine). | A template is applied per realized slot, never per keystroke or per inline element (section 12). |

## 3. Classification

A control is classified by how it makes its pixels, whatever its base class: `DiffPanel` derives from a grid
and is composite.

| Group | A control belongs here when | Treatment |
| --- | --- | --- |
| Composite | it composes elements into a look: a frame, text, icons, buttons, a list | A lookless templated control with a default theme. |
| Drawn | it paints in a render pass or a draw callback: an `OnRender`, a background renderer, a colorizer, a line-element generator, a margin | It keeps its code and reads brushes and pens from theme resources through a `ThemeResourceSource` (section 7). |
| Hosted engine control | an engine or a platform control that a presenter or a host creates and configures: a text editor, a completion list, an insight window, a context menu, a tooltip, a menu, a toolbar | The engine template stays, and the theme adds a style under a key (WPF) or a style class (Avalonia) that the code creating the control applies. |
| Content emitter | it builds an element tree from a model in one call: Markdown | No control of ours. The elements it builds refer to theme resources, so they follow the variant of the frame that shows them (section 8). |
| Layout panel | it arranges children and has no look | Unchanged. |
| Behavior only | a presenter, a seam, an automation peer, a window that shows a lookless control | Unchanged, except that it assigns no look. |

- **A popup or a layer host sets the logical parent of what it shows.** The presenters already do it for
  popups (`PopupSeam`). The sticky-scroll strip is a text-view layer, so its factory does the same.
- **An engine control keeps its template.** AvalonEdit's completion list and insight window and AvaloniaEdit's
  completion popup, list and overload viewer are styled in place. The theme sets only the properties the
  engine exposes, such as `Background` and `Foreground`. Retemplating the list would fork its selection and key
  handling.
- **The code that creates an engine control applies our style.** A WPF implicit style in our `Generic.xaml`
  never reaches an engine type, so a presenter or a panel calls `SetResourceReference(StyleProperty, key)` with
  a key of its package, and a host does the same for an engine control of its own through the key holder
  (section 5.4). An Avalonia style selects a style class that the creating code adds, and never the type,
  because a type selector in our include would restyle every instance of the engine control in the host.
- **A text block of a template binds its foreground.** A text block that inherits its foreground takes the one
  that an implicit `TextBlock` style of the host sets, because a style setter beats an inherited value. A text
  block of a template or of a row therefore binds the foreground of the control or the row that holds it, so
  the states of that control, such as a selected row, reach the text. The exception is the text blocks of a
  completion row in WPF, the row element of an item and the label of a plain item. A list caches the row element
  and moves it between its item containers, and a `FindAncestor` binding stays on the container that held the
  element first, which the list has discarded by then, so the text draws the default black. These text blocks set
  their style to `null`, which keeps every setter of an implicit style of the host off them, the foreground and
  the font alike. They take the foreground from the list item and the font from the list, which is the system
  message font. A host that wants another font sets it on the list in the window hook, for example
  `popup.CompletionList.FontSize = editor.FontSize` in `CompletionPresenterHooks.ConfigurePopup`. In Avalonia the
  binding follows the element, so the text blocks of a row, the plain label included, bind the foreground of the
  list item, and a host style keeps its font setters.
- **The text editor is a hosted engine control.** Its colors are look: the background, the foreground, the
  selection, the line numbers, the current line, the link text and AvalonEdit's static folding placeholder
  brush. The Editor package owns their keys, which start with `EditorSurface`, the name of the public type that
  owns them, and ships the keyed style that sets them. WPF ships one style for each of the editor, its text area
  and its text view, because a style cannot set a property of a nested element, and Avalonia adds one style class
  to the same three. `EditorSurface.ApplyStyle` applies them, and every place that creates an editor calls it,
  including the editors inside the diff and merge panels. The folding presenter reads the placeholder key through
  a source (section 7), because the engine holds that brush statically and a style cannot reach it.
- **A drawn control is not a composite one.** A margin, a renderer or the overview ruler has no template,
  because a template would add elements to a surface that exists to paint pixels itself.

The table lists the controls and what makes each look. Each new control name is a concept noun that
`VocabularyGuardTests` lists with its reason (section 5.5).

| Control | Look | Group |
| --- | --- | --- |
| `QuickPickBox` | A popup frame, an input, a placeholder, a busy bar and a list. | Composite |
| `ColorSquare`, `ColorSlider` | A surface that the control paints with the hue or the gradient of a channel, and a thumb that it moves. | Composite: the template holds the frame, the fixed overlays and the thumb, and names the surface and the thumb as parts ([the color picker note](ColorPickerDesign.md)) |
| `ColorSwatchGrid` | An items control of the swatches of a palette. | Composite: one item template draws a swatch from its model |
| `ColorPicker` | A square, sliders, fields, swatch grids and buttons. | Composite: the template composes the parts and shows the compact or the expanded layout by the state |
| `ColorPickerButton` | A frame around the swatch of a color. | Composite: a `Button` whose template names the swatch as a part |
| `ColorPickerPopup` | The popup that shows a picker. | Behavior only: it places a picker and assigns no look |
| Quick-pick row | An item, a separator or a message. | Composite: one template for each kind, which the default theme picks for the box (section 4.3) |
| `TreeListView` | A `Border` over a canvas, a scroll bar and the overlays. | Composite |
| `TreeListRowElement` | One realized slot of the list. | Composite: public, so a host can retemplate a row |
| Rename box, filter box, frame of the tree list | Elements that the list adds to its canvas, and a filter box in a band above it. | Composite: parts of `TreeListView` |
| Drop line, drop highlight, drop hint and drag preview | The insertion line, the highlight of the target, the text beside the pointer and the preview of the dragged items. | Composite elements of the drag-and-drop packages, which the tree list uses too (section 9) |
| `MessageBoxContent` | The icon, the message and the buttons of a message box. | Composite |
| `ModalOverlay` | The dimming layer, the caption and the frame around the content of a modal that shows in the owner window. | Composite (section 10.2) |
| `MessageBoxPresenter` | The static calls that show a message box. | Behavior only: it builds the content and hands it to the modal that shows it in a window or an overlay |
| `FeaturePopupChrome` | The border, background and padding that frame hover and signature help. | Composite |
| Completion popup frame (WPF) | The `Border` of `CompletionPopup` around the list of AvalonEdit. | Composite |
| Completion row | The item of a completion list. | Composite: a data template of the theme |
| Text editor | `TextEditor` and `TextArea`, with their colors. | Hosted engine control: a keyed style of the Editor package |
| Completion list, insight window, overload viewer | Controls of AvalonEdit and AvaloniaEdit. | Hosted engine control |
| Completion list and tooltip, code-action menu, breadcrumb sibling list | A platform `ToolTip` and `ContextMenu` that presenters configure. | Hosted engine control |
| Menus and toolbars of a command catalog | The `Menu` and `ToolBar` controls that `CommandSurfaceEmitter` builds. | Hosted engine control: a host's styles reach them, and the emitter assigns no look |
| `FindBar` | A `Border` with boxes, switches, a split button and a list of scopes. | Composite |
| `BreadcrumbBar` | A stack of segments and separators. | Composite |
| `StickyScrollStrip` | A strip of rows inserted as a text-view layer. | Composite: its rows are plain elements |
| Primitives of `FindBar` (WPF) | The buttons, the switches, the boxes and the list of scopes, flat and square. | Style keys of the find bar (`FindBarButtonStyle`, `FindBarToggleButtonStyle`, `FindBarInputStyle`, `FindBarComboBoxStyle` and `FindBarSplitButtonStyle`), with no control of their own |
| `DiffPanel`, `MergePanel` | A `Grid` that holds editors and a splitter. | Composite |
| `ChangeReviewPanel` | A diff panel, a list, a status text and a button. | Composite |
| `ChatTranscriptView`, `ChatMessageElement` | An items control, and a `Border` for each message. | Composite |
| Markdown renderer, emitters, code-block factory | Trees built for each render. | Content emitter |
| `OverviewRuler` with its minimap | An element with an `OnRender`. | Drawn |
| `FindMatchRenderer` | A background renderer. | Drawn |
| `DiagnosticsRenderer`, `IndentationGuideRenderer`, `DocumentHighlightRenderer` | Background renderers. | Drawn |
| `DiffHighlightRenderer`, `MergeRegionRenderer` | Background renderers. | Drawn |
| `BracketPairColorizer` | A colorizing transformer that cycles its colors by depth. | Drawn |
| `CharacterMarkRenderer` | An element generator that replaces a character with a label, and a background renderer that draws the box around it. | Drawn |
| `BookmarkMargin`, `ChangeMarkerMargin`, `FoldingChevronMargin`, `CodeActionMargin`, `DiffHunkMargin`, `MergeConflictMargin` | Margins of a text area, with the gray default of the line-status icon and of the code-action icon. | Drawn |
| `ReviewBlockGenerator`, the code-lens generator | Line-element generators whose rows are built in code above or below a line and take vertical space. | Composite: the rows are plain elements that take their colors from keys or from the editor, and the keys belong to a public type that is not the generator (section 7; the [inline widget note](InlineWidgetDesign.md) says why) |
| The highlights of `InlineReviewPresenter` | Renderers. | Drawn |
| Inlay-hint, inline-value and inline-completion generators, the swatch border of the document-color generator, the link decoration | Generators and a decoration whose default colors are fixed in code. | Drawn: the defaults are keys, and the `Style` property stays as the local override (section 7) |
| Semantic-token and TextMate colorizers | Colorizers that take a token theme from the host. | Unchanged: syntax data that the host passes in |
| `SpacedGrid`, `SpacedStackPanel`, `SpacedDockPanel`, `SpacedUniformGrid`, `SpacedWrapPanel` | WPF panels. | Layout panel |
