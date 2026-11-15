# Lookless controls - design rationale

A control is **lookless** when its class holds behavior and its look lives in a theme that a host can change
in part or replace whole. This note decides how every visual control of the editor bindings and the Toolkit
adapters keeps the two apart in WPF and in Avalonia, from one shared source. It covers the classification of
the controls, the base classes, the names, the theme files and their Light, Dark and HighContrast variants, the
fate of the theme records, the content that follows a variant, drag and drop, the tests and the limits on what
a template may cost.

## 1. Why

A presenter or a panel composes its chrome in code and paints it, brush by brush, from an options record. That
shape costs:

- **A look has one door.** A host restyles a control by building a whole record and handing it over. An engine
  style, a resource or a template reaches nothing.
- **The defaults disagree.** A WPF default reads `SystemColors` and an Avalonia default is a fixed color, so
  one call looks different per engine, and only the tree list has a Dark variant.
- **A change of theme is a walk.** The host applies a record again to every live presenter, margin and
  renderer.
- **Content keeps the colors of its render.** Markdown that a host renders into a themed popup holds fixed
  brushes, so after a variant switch the frame is Dark and the text stays Light until the host renders again.
- **Composed chrome cannot be retemplated.** `FlatButton` parses a template from a string, and the message box
  builds its panels in a constructor from a long list of options.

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
| Avalonia | A control of ours whose theme is not included lays out at full size with no template, and nothing reports it. | Each lookless control reports a missing template (section 6.3). |
| Avalonia | A control gets its template when it is attached to a visual root. An unattached control gets none. | The test helper shows the control in the headless window (section 11). |
| Avalonia | The child of a popup, and a control that is only a visual child of another control, gets no theme until the popup or the host is its logical parent (`ISetLogicalParent`). A control that `TextView.InsertLayer` inserts has neither parent nor template until `SetParent` gives it the text view, and then it follows a variant switch. A margin in `TextArea.LeftMargins` has an `ItemsControl` as its logical parent, and it resolves and follows a key. | A popup or a layer host sets the logical parent of what it shows (section 3). |
| Avalonia | A `Light` and a `Dark` entry of `ThemeDictionaries` follow `RequestedThemeVariant` of the application at once for shown controls, and `ThemeVariantScope` does the same for a subtree. A plain key in `Application.Resources` overrides both entries, and the resources of an element outrank the application's. | A variant is a dictionary entry, and an override is a plain key (section 6). |
| Avalonia | A `ThemeVariant` created as `new ThemeVariant("HighContrast", ThemeVariant.Dark)` falls back to the `Dark` entry for a key it lacks. The platform reports `ContrastPreference` through `PlatformSettings.GetColorValues()`, and Fluent defines no high-contrast variant. The XAML converter of a variant reads the built-in variants only, so a custom entry is keyed `{x:Static}` of the variant object. | High contrast is a third variant that the host selects, and its entries are keyed by the variant of the theming package (section 6.2). |
| Avalonia | The resources of a `Style` are found by every control of the application, whatever its selector says, and those of a `ControlTheme` do not reach the controls that its template holds. The `Resources` of an element, with a `ThemeDictionaries` entry for each variant, reach the controls inside it. | A key of the engine that one group of controls alone may override, such as the border brush of the message box buttons, is a `HighContrast` entry in the `Resources` of the element that holds the group (section 6.2). |
| Avalonia | `GetResourceObservable` on an element in the tree reports the new value after a variant switch. Subscribed before the element is attached, it reports `UnsetValue`, then the value on attach, then the Dark value after a switch to Dark. | A drawn surface follows a variant through an element in the tree, and the source reads `UnsetValue` as unresolved (section 7). |
| Avalonia | A pseudo-class of the control selects a part in a theme, as in `^:selected:selection-active /template/ TextBlock#PART_Expander`. | A state is a pseudo-class (section 5). |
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
  completion window, list and overload viewer are styled in place. The theme sets only the properties the
  engine exposes, such as `Background` and `Foreground`. Retemplating the list would fork its selection and key
  handling.
- **The code that creates an engine control applies our style.** A WPF implicit style in our `Generic.xaml`
  never reaches an engine type, so a presenter or a panel calls `SetResourceReference(StyleProperty, key)` with
  a key of its package, and a host does the same for an engine control of its own through the key holder
  (section 5.4). An Avalonia style selects a style class that the creating code adds, and never the type,
  because a type selector in our include would restyle every instance of the engine control in the host.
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
| `MessageBoxOverlay` | The dimming layer, the caption and the frame around the content of a box that shows in the owner window. | Composite (section 10.2) |
| `MessageBoxWindow` | A `Window`. | Behavior only: it shows the content in an OS window, and owns the owner, the sound and the outcome |
| `FeaturePopupChrome` | The border, background and padding that frame hover and signature help. | Composite |
| Completion popup frame (WPF) | The `Border` of `CompletionPopup` around the list of AvalonEdit. | Composite |
| Completion row | The item of a completion list. | Composite: a data template of the theme |
| Text editor | `TextEditor` and `TextArea`, with their colors. | Hosted engine control: a keyed style of the Editor package |
| Completion list, insight window, overload viewer | Controls of AvalonEdit and AvaloniaEdit. | Hosted engine control |
| Completion list and tooltip, code-action menu, breadcrumb sibling list | A platform `ToolTip` and `ContextMenu` that presenters configure. | Hosted engine control |
| Menus and toolbars of a command catalog | The `Menu` and `ToolBar` controls that `CommandSurfaceEmitter` builds. | Hosted engine control: a host's styles reach them, and the emitter assigns no look |
| `FindBar` | A `Border` with boxes and toggles. | Composite |
| `BreadcrumbBar` | A stack of segments and separators. | Composite |
| `StickyScrollStrip` | A strip of rows inserted as a text-view layer. | Composite: its rows are plain elements |
| `FlatButton` | A button with an inline template. | Replaced by a style of the bar and the strip |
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
| `ReviewBlockGenerator`, the code-lens generator | Line-element generators whose rows are built in code above or below a line and take vertical space. | Composite: the rows are plain elements styled by one shared style, as the sticky-strip rows are, and the keys belong to a public type that is not the generator (section 7; the [inline widget note](InlineWidgetDesign.md) says why) |
| The highlights of `InlineReviewPresenter` | Renderers. | Drawn |
| Inlay-hint, inline-value and inline-completion generators, the swatch border of the document-color generator, the link decoration | Generators and a decoration whose default colors are fixed in code. | Drawn: the defaults are keys, and the `Style` property stays as the local override (section 7) |
| Semantic-token and TextMate colorizers | Colorizers that take a token theme from the host. | Unchanged: syntax data that the host passes in |
| `SpacedGrid`, `SpacedStackPanel`, `SpacedDockPanel`, `SpacedUniformGrid`, `SpacedWrapPanel` | WPF panels. | Layout panel |

## 4. The shape of a lookless control

### 4.1 Base classes

- **WPF derives from `Control`** and overrides `DefaultStyleKey` in its static constructor, so
  `Themes/Generic.xaml` styles it. A control that needs item semantics derives from `ItemsControl`.
- **Avalonia derives from `TemplatedControl`**, whose `ControlTheme` the type of the control selects. An items
  control derives from `ItemsControl`.
- **A window stays a `Window`.** The platform owns the title bar, the decoration and the owner and modal
  rules, and a template cannot change them. The look of a window is the lookless control it shows as its
  content.
- **A property that the base class lacks gets the same name in every engine.** Avalonia's `TemplatedControl`
  has `CornerRadius` and WPF's `Control` has not, so the WPF control adds it with
  `Border.CornerRadiusProperty.AddOwner`.
- **Standard properties carry the look.** The default theme sets `Background`, `Foreground`, `BorderBrush`,
  `BorderThickness`, `Padding`, `CornerRadius` and the font properties from the keys of section 5, and the
  template binds them with `TemplateBinding`. Assigning one in code or in a style still works, because a local
  value outranks a theme.

A user control is the wrong base, because it composes its look in code or in its own XAML, which a host cannot
retemplate.

### 4.2 One source for two engines

A control is a partial class in two halves, as the [editor sharing
guide](EditorSharingGuide.md#2-the-shared-source-shape-lever-b) describes for a type whose other members
diverge.

| Half | Where | Holds |
| --- | --- | --- |
| `X.Common.cs` | The shared home of the control, compiled into the project of each engine | The part-name constants, `AttachParts` and `DetachParts`, and the behavior, written against types that the engines name alike (`TextBox`, `ListBox`, `ScrollBar`, `Button`, `ProgressBar`) |
| `X.cs` | Each engine project | The base class, the property registration (`DependencyProperty` or `StyledProperty<T>`), the state wiring and the `OnApplyTemplate` override that finds the parts and calls `AttachParts` |

- **A part is declared once.** The constant in `X.Common.cs` is the declaration, and a `Repository` guard
  reads the constants and checks that the default template of each engine names every one. The guard replaces
  `[TemplatePart]`, whose shape differs per engine and which nothing enforces.
- **Theme files are not shared.** XAML and AXAML differ in triggers, selectors and key forms, so each engine
  writes its own, and the same guard compares their key sets.
- **An engine-only key stands in the branch of its engine.** The key holder declares a key that one engine alone
  reads in the branch of that engine, such as the keyed styles of WPF and the style classes of Avalonia. The guard
  fails any other key or part that one engine lacks.
- **Behavior touches a part only after `AttachParts`.** A presenter that opens a popup calls `ApplyTemplate` on its
  control once the popup shows it, because an Avalonia control gets its template on attach, and it skips the behavior of a
  part that the template lacks.
- **A missing part disables its behavior and never throws.** A host that retemplates in part keeps a working
  control, and [the theming guide](ThemingGuide.md#include-a-theme) says which missing parts log a warning.
- **A heavy child with a life of its own is created by the control and handed to a host part.** An editor
  exists before the template does, so a test or a host configures it without a template. The part is a
  `ContentPresenter` named `PART_{Role}Host`, and `DiffPanel` hands its three editors to such parts.

### 4.3 The row of a list

A list shows data through a template, so a row is a model and one template for each kind of row. The quick pick
is the worked case:

- **The row model holds what the template needs.** The presenter maps each `QuickPickRow` to a
  `QuickPickRowModel` with the kind (`QuickPickRowKind`: item, separator or message), the text, the resolved icon, the
  highlight runs, and the deprecated and disabled states. The default theme draws one template for each kind: the default
  `ItemTemplate` picks it in Avalonia, and WPF leaves `ItemTemplate` unset and gives the list a template selector, so a row
  is templated once and the host's `ItemTemplate` still wins.
- **The presenter resolves the icon.** `ResolveIcon` is a host hook, and a data template cannot call a hook, so the
  model carries the resolved image. The model calls the hook when a template first reads `Icon`, so a long list pays for
  the rows it realizes.
- **An attached property writes the highlight runs.** WPF's `TextBlock.Inlines` cannot be bound, so a template
  sets an attached property of the box that builds the inlines from the runs of the model. Avalonia uses the
  same property, so the template reads alike.
- **A row reads `RowHeight` from itself in WPF.** The property inherits, so the rows take their least height at once, and a
  binding to the box would resolve after the list measured the row and make the list realize more containers than fit.
  Avalonia binds to the box.
- **The opacities are keys.** The dimmed and the disabled opacity of a row and the opacity of the placeholder
  are `double` keys (`QuickPickBoxRowOpacityDimmed`, `QuickPickBoxRowOpacityDisabled`,
  `QuickPickBoxPlaceholderOpacity`), not constants of the emitter.

## 5. Names

### 5.1 Template parts

A part is named `PART_` followed by its role in Pascal case, with the same name in every engine: `PART_Input`,
`PART_List`, `PART_BusyBar`. The constant is `{Role}PartName`. The default template names a type for each
part, and a host's template may use any type that derives from it, so a host can swap a `TextBox` for its own.
The role never ends in a type word such as `Button` or `Box`, because that word names the default type and not the
role: the previous-match button of every control is `PART_Previous`, and a guard rejects a role with a type suffix.

### 5.2 States

A state is a public `bool` or enum property of the control. The property is the one declaration, and each
engine reflects it:

| Property | WPF template | Avalonia theme |
| --- | --- | --- |
| `IsBusy` | `Trigger Property="IsBusy"` | pseudo-class `:busy` |
| `HasRows` | `Trigger Property="HasRows"` | pseudo-class `:has-rows` |
| `HasText` | `Trigger Property="HasText"` | pseudo-class `:has-text` |
| An enum `Kind` with `Error` and `Warning` | One trigger for each value | `:error`, `:warning` |
| `IsMouseOver`, `IsEnabled` (false), `IsSelected` | The same properties | `:pointerover`, `:disabled`, `:selected` |
| `IsKeyboardFocusWithin` | The same property | `:focus-within` |

- **The pseudo-class is the property name in lower case with hyphens, without an `Is` prefix.** `IsBusy`
  becomes `:busy`, and `HasRows` keeps its prefix as `:has-rows`. A WPF trigger of a state tests for `True`, and the
  default value of the part is the one the state leaves.
- **The engine's own states keep the engine's own names.** The table maps the ones the controls use.
- **Triggers carry WPF states.** `VisualStateManager` needs `GoToState` calls in code and a state group in
  every template, and it buys transitions that no control here uses.
- **A look that needs two states is a multi-trigger in WPF and a compound selector in Avalonia.** A selected row of
  the tree list looks one way while the list has the keyboard focus and another while it has none, so WPF reads
  `IsSelected` and `IsSelectionActive` as the conditions of one `MultiTrigger`, and Avalonia selects `^:selected:selection-active`. The
  parity guard reads each property of a condition as a state of its own, and a state may stand alone or in a compound
  selector that starts at the control.

### 5.3 Resource keys

One key is one string in every engine, built as `{Owner}{Element}{Property}{State}` in Pascal case with no
separator:

- `{Owner}` is the name of the public type that owns the value, without a trailing `Base`, so the keys of
  `LineStatusIconMarginBase` start with `LineStatusIconMargin`. It is the control whose template or render
  pass reads the value, or, for a value several types read, the one type that holds the value's home, such as
  `DiffPanel` for the tints of the diff. An internal control names the public control that creates it, so the
  message elements of the chat transcript use `ChatTranscriptView`.
- `{Element}` is an optional name for the part, item or mark that the value styles, such as `Input`, `Row` or
  `Error`. A kind that a control draws side by side, such as a severity, an icon kind or a message role, is
  part of the element and stands before the property, as in `OverviewRulerErrorBrush` and
  `ChatTranscriptViewUserMessageBackground`.
- `{Property}` is the property the value sets, named as the engine names it, and one of `Background`,
  `Foreground`, `BorderBrush`, `BorderThickness`, `CornerRadius`, `Padding`, `Opacity`, `Brush`, `Thickness`,
  `Radius`, `Geometry`, `MaxWidth`, `Size` or `Style`.
- `{State}` is an optional condition that a part is in at one time, and it is always the last word: `Hover`,
  `Pressed`, `Selected`, `Checked`, `Active`, `Inactive`, `Current`, `Disabled`, `Dimmed`, `Problem`, `Error` or
  `Warning`. A key may carry two, as `TreeListRowElementBackgroundSelectedInactive` does. `Error` and `Warning`
  are a state after the property, as in `TreeListViewEditBorderBrushError`, and a kind before it, and the
  element `CurrentLine` is no state.

Examples: `QuickPickBoxBackground`, `QuickPickBoxRowBackgroundSelected`, `TreeListRowElementBackgroundSelected`,
`OverviewRulerErrorBrush`, `DiffPanelAddedLineBrush`, `FindMatchRendererMatchBrushCurrent`.

One word names one concept in every key. A type name is no key word, so `FeaturePopupChrome` still owns keys
that start with it. `LooklessParityGuardTests` reads the property words, the state words and this table from
this section.

| Use | Instead of |
| --- | --- |
| `Muted` | `Secondary` |
| `Row` | `ListItem` |
| `Frame` | `Chrome` |
| `Caption` | `Title` |

- **WPF wraps the string in `ComponentResourceKey(typeof({Owner}), id)`.** A plain string is not reachable,
  and the type tells WPF which assembly's theme dictionary holds the key. One key has one owner type, because
  the type is part of its identity.
- **Avalonia uses the string itself.** The type name in front keeps keys of different packages apart in the
  one namespace that application resources share.
- **Every key lives in the variant dictionaries of its owner's package, and each variant defines it.** The
  guard fails a key that one variant lacks, a key that one engine lacks, and a key defined twice. A WPF
  dictionary gives every key a value of its own and aliases none (section 2).
- **A key whose value is the same in every variant is defined once, in the file of its control.** A glyph
  geometry is shape and no color, so repeating its path data in three variants and two engines would give one
  value six homes. The guard accepts a key in all the variants of an engine or once in the file of a control,
  and wants every engine to choose the same form.
- **A key that a host defines is declared and left undefined.** The style of the message box buttons
  (`MessageBoxContentButtonStyle`) is the case: the theme leaves the buttons to the style of the button type,
  and the guard lists the key with its reason. Avalonia names the same hook as a style class, `{Key}Class`.
- **A pen is two keys.** `...Brush` and `...Thickness` build the pen on the drawn surface, which keeps a dash
  pattern that the look does not change in code. The current-line pen of the editor is
  `EditorSurfaceCurrentLineOutlineBrush` and `EditorSurfaceCurrentLineOutlineThickness`.
- **The last word of a key fixes its type.** `BorderThickness`, `Padding` and `Margin` are a `Thickness`,
  `CornerRadius` is a `CornerRadius`, and a bare `Thickness`, `Radius` or `Size` is a `double`, such as the
  thickness of a pen, the radius of the selection or the edge of a checkerboard cell. A host that writes another
  type gets the fallback with no message, so a guard checks the type of every key in every theme file, and a
  summary of a key that is no brush states its type.
- **An indexed look is a fixed set of keys.** The bracket-pair colorizer cycles its colors by depth, so it
  reads `BracketPairColorizerDepth1Brush` to `BracketPairColorizerDepth{N}Brush`, with N stated once on the
  colorizer. Its `PairBrushes` property stays as the local override for another count.
- **A value the control reads for layout or behavior is a property, and a value only the template reads is a
  key.** `RowHeight` of the tree list and `MaxVisibleRows` of the quick pick are properties whose defaults the
  theme sets.

### 5.4 Key holders

Each package that holds a lookless control declares one static class, `{Package}ResourceKeys`, such as
`QuickPickResourceKeys`, from one shared source that every engine compiles.

- **Its static read-only properties are the keys** (C20 of
  [CONVENTIONS.md](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md)). Each is named exactly as
  its key string and typed `ComponentResourceKey` in WPF and `string` in Avalonia.
- **XAML refers to a key with `x:Static`**, so a theme file and the code share one declaration, and a WPF host
  never builds a `ComponentResourceKey` by hand.
- **The parity guard reads the holder as the one declaration of the key set**, as it reads the part constants.
  A key that only one engine defines, such as the WPF styles of the text editor, stands in the WPF branch of the
  holder (the `#else` of its `#if AVALONIA` block), so the Avalonia holder never declares a key that nothing
  defines, and the guard fails a key of that branch that an Avalonia theme file defines.
- **The namespace-cycle guard does not count the imports of a holder.** The holder names the owner type of each
  key and each owner reads its keys through the holder, so in a package with a namespace for each feature it is a
  registry and no dependency.
- **A shared test reaches a key through the holder.**
- **The holder also exposes the `Uri` of the package's theme files**, so a host's include spells no pack or
  `avares://` string (section 6.3).

### 5.5 New type names

A type name whose last word the vocabulary table lacks is added to the table in the change that adds the type.

- **`QuickPickBox` and `MessageBoxContent`** name the lookless control that shows a quick pick and the lookless
  control that fills a message box window. `Box` is listed only as a framework word and `Content` only as a
  specification noun, so each takes a row with its own reason.
- **`MessageBoxOverlay` and `MessageBoxPresentationMode`** name the lookless layer that shows a box inside its
  owner window and the enum that selects it. `Overlay` is listed for the parts of a tree list view and
  `Presentation` for a message box, so the reasons widen to cover them, and the enum ends in `Mode` as N7 asks.
- **`FeaturePopupChrome`** names the border, background and padding around the host content of a popup, as
  `WindowChrome` names the frame of a window. The name avoids `Frame`, because WPF's
  `System.Windows.Controls.Frame` is a navigation host and the vocabulary gives `Frame` to the render frame of
  the minimap.
- **`TreeListRowElement`** is public so a style can target it. Its constructor is internal, and a `scenario:`
  row in `PublicSurfaceGuardTests` names the host that restyles a row.
- **`ThemeResourceSource`** follows the `...Source` row: it produces a resolved value and a change event
  without a request.
- **`{Package}ResourceKeys`** takes a row of its own as the holder of the keys of one package (section 5.4).

### 5.6 Properties that replace a record

A member of a theme record becomes the standard property of the same name when the base class has one, and
otherwise a property named for what it sets. Section 10 maps each record.

## 6. Themes

### 6.1 Files

Each package that holds a lookless control ships its theme in its own `Themes` folder:

```text
Nickelony.Toolkit.QuickPick.Wpf/Themes/
    Generic.xaml          merges the files below by pack URI; ThemeInfo points WPF at it
    Light.xaml            every key of the package with its Light value, as ComponentResourceKey entries
    Dark.xaml             the same keys with their Dark values
    Classic.xaml          the same keys, each read from SystemColors through x:Static
    Aero2.NormalColor.xaml, Aero.NormalColor.xaml, AeroLite.NormalColor.xaml
                          empty, so that WPF does not fall back to Classic.xaml on a normal desktop
    QuickPickBox.xaml     the default Style and ControlTemplate of one control

Nickelony.Toolkit.QuickPick.Avalonia/Themes/
    Generic.axaml         a Styles file that merges the control files as resource includes
    QuickPickBox.axaml    the Light, Dark and HighContrast entries of one control's keys, and its ControlTheme
                          keyed by its type
```

- **`ThemeInfo` is declared once per WPF package**, as `ThemeInfo(SourceAssembly, SourceAssembly)`: the first
  argument points WPF at the themed dictionaries (`Classic.xaml` and the empty ones) and the second at the
  generic dictionary.
- **`Light.xaml`, `Dark.xaml` and `Classic.xaml` list a package's keys in sections headed by the control**, so
  a change to one control edits one section.
- **A package ships no file for a control that it does not hold.** A key has one home, the package of its
  owner type.
- **A package over a library that exists for one engine ships that engine's half only.** The AvalonDock
  adapter has no Avalonia twin, so its key holder stands in the project, every key is a WPF key, and the
  parity guard lists the package with its reason instead of asking for a twin.

### 6.2 Variants

- **Light and Dark are fixed palettes, the same in every engine.** Dark carries the dark values of the
  tree-list record and values chosen to match for the other controls, so one pair of variants means one look.
- **HighContrast follows the system in every engine.** A fixed palette alone would take the system's colors
  away from the users who need them.
- **WPF selects Light and Dark by dictionary.** `Generic.xaml` merges `Light.xaml` as the default. A host
  merges `Dark.xaml` into `Application.Resources` for Dark and replaces it with `Light.xaml`, or removes it, to
  go back.
- **WPF selects HighContrast by theme.** Under high contrast WPF loads `Classic.xaml`, so the host merges
  nothing and writes no code. A host's merged `Dark.xaml` outranks the themed dictionary, so the readme tells a
  host to merge no variant while `SystemParameters.HighContrast` is set. No test switches the system's
  contrast, so a person checks a live switch in the sample.
- **Avalonia selects Light and Dark natively.** The `Light` and `Dark` entries of `ThemeDictionaries` follow
  `RequestedThemeVariant`. A host's own variant inherits from one of them.
- **Avalonia selects HighContrast by variant.** Each theme dictionary gains a `HighContrast` entry with a fixed
  high-contrast palette, under a `ThemeVariant` that inherits `Dark`, so a key an entry lacks falls back to
  Dark. The host sets `RequestedThemeVariant` to it when `PlatformSettings.GetColorValues().ContrastPreference`
  is `High`, because Fluent has no such variant to inherit. The buttons of a message box get their outline from
  `HighContrast` entries for the `ButtonBorderBrush` keys of Fluent, in the resources of the panel that holds them.
- **The parity guard treats HighContrast as a third variant.** The focus border is a key in every variant.

### 6.3 How a host includes a theme

```csharp
// Avalonia: one include for each package that holds a lookless control.
var uri = new Uri("avares://Nickelony.Toolkit.QuickPick.Avalonia/Themes/Generic.axaml");
Styles.Add(new StyleInclude(uri) { Source = uri });

// WPF: nothing for Light. For Dark:
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary
{
    Source = new Uri("pack://application:,,,/Nickelony.Toolkit.QuickPick.Wpf;component/Themes/Dark.xaml"),
});
```

- **A host finds the packages to include in one list.** The [consumer integration guide](ConsumerIntegration.md)
  names the packages that hold a lookless control once, each package readme states its own include beside its
  install line, and the key holder of the package exposes the URIs (section 5.4).
- **An Avalonia host that includes nothing gets a warning.** Each lookless control checks, when it is attached,
  that a template was applied. If none was, it writes one warning for each control type through Avalonia's
  logger (`Logger.TryGet(LogEventLevel.Warning, LogArea.Control)`) that names the `avares://` URI to include.
  The realize tests pin the warning.
- **There is no fallback theme.** A fallback must load the theme into the control's own resources, which would
  outrank the host's application-level overrides, or into the application, which is the side effect that
  section 13 rejects. A drawn surface keeps its color fallback (section 7).

### 6.4 How a host changes a few keys

| Level | WPF | Avalonia | Reaches |
| --- | --- | --- | --- |
| One key, all variants | `Application.Resources[QuickPickResourceKeys.QuickPickBoxRowBackgroundSelected] = brush` | `Application.Resources[QuickPickResourceKeys.QuickPickBoxRowBackgroundSelected] = brush` | Every control of the application |
| One key, one variant | The key in a dictionary of the host's own, merged after ours | The key in the host's `Dark` entry of `ThemeDictionaries` | The variant |
| One subtree | The key in the `Resources` of an ancestor | The key in the `Resources` of an ancestor, or a `ThemeVariantScope` | The controls below it |
| One property | A `Style` for the type in the host's resources | A `Style` that selects the type | The controls the selector matches |
| One control | A local value, or a `Template` | A local value, or `Theme` | That control |

A host retemplates only when it needs another structure: WPF sets `Template`, and Avalonia sets `Theme` to a
`ControlTheme` that declares its own template. The key and property levels need no template.

## 7. Drawn surfaces

A drawn surface paints with fields, and it learns the theme once instead of at every pass.
`ThemeResourceSource` is the one mechanism for an element that draws (the overview ruler, a margin) and for a
drawn object that is not an element (a renderer, a colorizer, a generator).

- **A source is bound to an element in the tree.** A control or a margin uses itself, and a renderer or a
  generator uses the text view it draws on. WPF calls `SetResourceReference` on the
  owner through an attached property that the source registers for each key, and Avalonia subscribes to
  `GetResourceObservable`. Both report a new value after a variant switch or an override.
- **The source treats `UnsetValue` as unresolved.** Avalonia reports it before the element is attached and the
  value on attach, so the source keeps the fallback until a value arrives.
- **The source caches the resolved brush and raises one change event.** The surface reads the cached value in
  its render pass, its colorizer call or its generator call, and invalidates its layer when the event fires.
  No render pass calls a resource lookup.
- **The source is generic over the type of its value and has no `Dispose`.** The element holds it weakly, so a
  source that nothing references is collected with the surface that owned it, and no drawn type has to become
  disposable to release a subscription.
- **A public brush or pen property of a drawn type stays as a local override.** A value set by the host wins,
  and an unset value falls back to the resolved resource.
- **A key that resolves to nothing falls back to the built-in sample color.** A host that forgot an Avalonia
  include still sees squiggles and guides. A fallback repeats the Light value of its key, so the parity guard
  compares each fallback in code with the Light entry and a value has one home.
- **The look defaults of a generator are keys.** The default foreground of the inlay-hint, inline-value and
  inline-completion generators, the swatch border of the color generator and the link decoration are keys owned
  by each type, read through a source bound to the text view. The `Style` property stays as the local override,
  like a drawn surface's public brush. A gray fixed in code is look, and the owner wants one mechanism for every
  part of the look.
- **A generator that builds rows takes its look from one shared style.** The review block and the code lens
  create plain elements and style them with one shared style, as the sticky strip does. The keys are owned by
  the public type that creates the generator, as the key rule says for an internal control, because both
  generators are internal and a WPF key needs a public owner type. A host's override of the lens style is a
  member of the options record of the controller factory.
- **Syntax styles stay host input.** Semantic-token and TextMate styles are syntax data from a token theme, as
  `TextMateTokenTheme` is, and no control look.

### 7.1 Where the source lives

`ThemeResourceSource` is public API of a Toolkit leaf per engine, `Nickelony.Toolkit.Theming.Wpf` and
`Nickelony.Toolkit.Theming.Avalonia`. They are a group of two packages with no neutral package, because every
member names an engine type.

- **Consumers in more than one family need it.** The editor bindings read the source for their drawn surfaces. The
  Toolkit controls need the check for a missing Avalonia template and the one `HighContrast` variant. A `Toolkit`
  package references no `CodeKit` package, so a home in `Nickelony.CodeKit.Editor.{Engine}` would serve the
  editor only. The Avalonia drag-and-drop package takes the leaf for that check and the variant, and neither
  drag-and-drop package takes `ThemeResourceSource`: they read a key once, on the source element, when a drag starts
  (section 9).
- **A rule that two families need lives in a Toolkit leaf.** The
  [architecture guide](ArchitectureGuide.md#one-home-for-a-rule) gives the reason. A public type is also not
  linked into two assemblies, because each would declare its own type of that name.
- **The leaf holds only what several packages share.** It ships no key and no theme file, because a key has
  one home, the package of its owner type (section 6.1).
- **The editor bindings reference the leaf.** The language-feature, document-view and Markdown bindings reach
  the source through that reference.
- **The leaf is a new type's first home and no split.** No existing type moves, and consumers in more than one family
  exist already.

## 8. Content that follows a variant

Hover and signature help show content that a host builds, in practice Markdown, inside a themed frame. The
content follows a variant switch with no render, because the frame follows it at once.

- **Emitters write resource references and not brushes.** WPF emitters call `SetResourceReference` on the
  element or the run, and Avalonia emitters set a dynamic resource binding. A reference resolves through the
  tree, so the content follows the variant of whatever frame shows it (a hover, the transcript, a preview) with
  no owner element at emit time and no re-render.
- **`MarkdownRenderTheme` stays the explicit input for typography and metrics.** The engine-free planner reads
  the metrics, and a static call keeps its explicit argument.
- **The colors of `MarkdownRenderTheme` are optional.** An unset color makes the emitters write a reference to
  a Markdown key. A set color stays an explicit override, which a host that renders into a tooltip of its own
  passes.
- **The derived colors are keys of their own.** The code background, the border and the muted text have a
  value in each variant.
- **The transcript passes unset colors.** `ChatTranscriptView` renders a closed block once, and a variant
  switch restyles every block through resources. A re-render of each closed block on a switch is the walk that
  section 1 sets out to remove.

## 9. Drag and drop

Drag and drop for any control shares one look between the tree list and every control that takes a drop. The
insertion line, the drop highlight and the drag preview are elements and never drawn surfaces, so they need
nothing from the editor packages. The [drag and drop note](DragAndDropDesign.md) owns the model, the controls and
their keys.

- **The insertion line and the drop highlight are a templated control in an adorner.** A templated control
  inside an adorner follows a variant switch (section 2).
- **The drag preview is a lookless control with a content template.** A host templates the preview for each
  kind of dragged item, and no brush is assigned to an element of the preview.
- **The keys belong to a public type of the drag-and-drop packages.** The tree list uses the same keys and
  elements, so a drag from a tree list to a list box shows one look behind one key set.
- **A preview window resolves the keys of its source at drag start.** A separate window gets the application's
  overrides and the theme keys, and loses an override that sits on an ancestor of the source only. The drag
  start therefore reads the value of each preview key once, with a resource lookup on the source element
  (`TryFindResource`, which takes the theme variant in Avalonia), and sets it in the `Resources` of the preview
  control, so an ancestor override still applies and the template still refers to keys. A drag is too short for a
  variant to change, so the read needs no live subscription from the theming leaf, and the preview needs no
  `Application`, which a WPF control in a WinForms host does not have. Avalonia copies the theme variant of the
  source to the preview root, because a variant scope above the source does not reach a separate window.

## 10. The theme records

The records go, because a record is a second place that a look lives in, and two places drift. A member that
is look becomes a key and a standard property. A member that decides layout or behavior stays as a property or
an option.

| Record | The look moves to | The other members go to |
| --- | --- | --- |
| `QuickPickTheme` | Keys and standard properties of `QuickPickBox`. The row template is the `ItemTemplate` of the box | `MaxVisibleRows`, `RowHeight` and `TopOffset` become properties of the box, and `Width` is its standard `Width`, which the presenter still clamps to the host through the `MaxWidth` of the box |
| `TreeListTheme` | Keys of `TreeListView` and `TreeListRowElement` for rows, selection, focus and edit, and the keys of the drag-and-drop packages for the drop line, the drop highlight and the preview | Nothing |
| `FeaturePopupTheme` | Keys and standard properties of `FeaturePopupChrome` | `MaxWidth` is the standard property |
| `CompletionWindowTheme` | Keys of the completion frame and a style for the engine's completion list | Nothing |
| `CompletionTooltipTheme` | Keys on the tooltip style (WPF) | `Placement` and `HorizontalOffset` stay options of the completion presentation |
| `CodeActionMenuTheme` | Keys on the menu style | Nothing |
| `DiffTheme` | Keys of the diff and merge panels and of the highlights, margins and review blocks that read it | Nothing |
| `EditorVisualPalette` | The keys of each drawn surface it names | Nothing |
| `MessageBoxWindowOptions`, its look members | Properties and keys of `MessageBoxContent` | The content and behavior members stay |

- **A record goes in the change that makes its last consumer read keys.** No change then leaves a record with
  no job or a look with two homes. The consumers of `DiffTheme` are the highlight renderers, the diff and merge
  margins, the review block generator, the highlights and action margins of the inline review presenter, and
  the panels that push the record into them, so the change that converts the panels converts all of them.
- **Every `with`-based customization becomes a key or a property.**
  `FeaturePopupTheme.Default with { MaxWidth = 480 }` becomes a style that sets `MaxWidth`, or a key when the
  value varies by variant.
- **The properties of a presenter or a panel that took a record go with it.** `QuickPickPresenter.Theme`,
  `TreeListView.ViewTheme`, `DiffPanel.DiffTheme`, `MergePanel.DiffTheme`, `InlineReviewPresenter.Theme` and the
  theme members of the presentation options are deleted from the surface, and the baselines list the removals.
- **`TextMateTokenTheme` and `ThemeCatalog<TTheme>` stay.** They hold syntax token data and a generic catalog,
  and no control look.
- **`MarkdownRenderTheme` stays for typography and metrics**, with optional colors (section 8).
- **The vocabulary rows follow the records.** The `...Theme` row narrows to the records that stay
  (`MarkdownRenderTheme` and `TextMateTokenTheme`), and the `...Palette` row goes with `EditorVisualPalette`.
- **The samples map each sample theme to a set of keys.** The sample host sets the keys on its application
  resources, so the sample exercises the override path that a host uses.

### 10.1 The message box

The options record keeps what a box says and does. The look moves to the content control.

| Stays in `MessageBoxWindowOptions` | Moves to `MessageBoxContent` as properties and keys |
| --- | --- |
| `Labels`, `CustomIcon`, the four icon overrides | The path-icon geometries and brushes, as `MessageBoxContent...IconGeometry` and `...IconBrush` keys |
| `UsePathIcons`, `PlaysSound`, `SoundOverride`, `OwnerHandle` (WPF) | `MaxIconWidth`, `MaxIconHeight`, `MinButtonWidth`, `MinButtonHeight`, `MaxTextWidth` |
| `WindowStartupLocation`, `ShowInTaskbar`, `Topmost`, `ShowTitleBarIcon`, `Presentation` | The spacings, the paddings, the orientations and the alignments |
| `WindowStyleOverrideKey` | `ButtonsPanelBackground`, which exists in every engine once the look is a template |
| A `ConfigureContent` hook that receives the content before the box shows | |

- **A setting that one engine's record had alone becomes a property or key of the content in every engine.**
  The WPF-only `MessagePanelPadding`, `ButtonsPanelPadding` and `ButtonsPanelBackground`, and the
  Avalonia-only `MessagePanelToButtonsPanelSpacing`, `HorizontalButtonContentAlignment` and
  `VerticalButtonContentAlignment`, move to the content, and the defaults differ in the theme of each engine.
  `UsePathIcons`, `PlaysSound`, `SoundOverride` and `OwnerHandle` describe the WPF window and stay in the
  record.
- **The padding of the window is the standard `Padding` of the content.** A window with a padding of its own would
  show its background around the bar of the buttons. Both themes give the content no padding and the message
  panel 20, so the engines differ only in the sizes of the buttons, the icon gap and the button gap.
- **`WindowStyleOverrideKey` stays**, beside `MessageBoxWindowStyle` (WPF) and `MessageBoxWindowStyleClass`
  (Avalonia). The window stays a `Window`, and a WPF implicit style matches the exact type, so a host's app-wide
  `Window` style never reaches `MessageBoxWindow` without it. It names a style the host owns, as
  `MessageBoxButton<TOutcome>.StyleKey` does for one button.
- **`DefaultButtonStyleKey` and `ButtonStyleOverrideKey` go, and the buttons take their style from a key of the
  content.** `MessageBoxContentButtonStyle` (WPF) is declared by `MessageBoxResourceKeys` and defined by the host, so a
  host styles the buttons of a message box apart from its other buttons, as the original libraries allowed. WPF sets
  it as a resource reference that keeps the style of the button type while no resource has it, and Avalonia adds
  the style class `MessageBoxContentButtonStyleClass`, like every other style class of the families. The `StyleKey` of one `MessageBoxButton<TOutcome>` still wins for that button. The button that
  answers Enter takes the `IsDefault` state that the platform button already styles.
- **The message box guide maps every original setting.** Its table of the original libraries names, for each
  setting, the key, the property of the content or the `ConfigureContent` call that replaces it, in the same
  change that removes the setting.
- **`ConfigureContent` is one optional `Action<MessageBoxContent>`.** It runs on the UI thread before the box
  shows (C18), in both presentations, and sets properties of the content or its template. An options record
  already holds an optional delegate where one is enough (`MarkdownRenderOptions.OpenHyperlink`,
  `AutoClosingOptions.GetScopeAt`), and a `...Hooks` bundle needs at least one required delegate, which a
  message box has not.
- **A style or a theme cannot be passed for one call.** A per-call style or theme replaces the whole look and
  needs an engine-specific type, while the hook sets one property.
- **The control of a host is an argument of the call and no option.** A control has one parent and the options
  record is shared by every box that reads it, so a `MessageBoxInput` is passed to `ShowAsync`, and the content shows
  it in `PART_Input` and reflects it as the state `HasInput`. `ConfigureContent` still holds no content of the host.

### 10.2 Presentation

A box has one content and two ways to show it. `MessageBoxPresentationMode` has the members `Automatic`,
`Window` and `Overlay`, and the `Presentation` member of `MessageBoxWindowOptions` selects one.

- **`Window` shows the content in an OS window**, `MessageBoxWindow`. It is the only mode with the synchronous
  WPF `Show`, because a window can run a modal loop on the thread of its caller and an overlay cannot, so `Show`
  throws `InvalidOperationException` for options that select `Overlay`. A WPF box with a native owner handle shows in
  a window, because the overlay lives in a WPF window.
- **`Overlay` shows the same content in the overlay layer of the owner window**: the adorner layer in WPF and
  the `OverlayLayer` in Avalonia. A lookless `MessageBoxOverlay` hosts the content and draws the caption and the
  frame that the platform draws around a window. It dims the window behind it, keeps keyboard focus inside the
  box, closes on Escape, exposes itself to automation as a dialog named by the caption, and is shown with
  `ShowAsync` only.
- **`Automatic` is the default.** It resolves to `Window` in WPF and on an Avalonia desktop lifetime, and to
  `Overlay` where the lifetime has no windows, such as Avalonia's single-view lifetime on mobile or in the
  browser. An explicit `Window` where no window can open shows an overlay, because a message box must be able
  to ask its question wherever the host runs.
- **The option lives in the options record.** It is behavior and not look, a call chooses it for one box, and
  the record already holds the members that say how a box shows (`WindowStartupLocation`, `ShowInTaskbar`,
  `Topmost`). The enum names no engine type, so it sits in the neutral `Nickelony.Toolkit.MessageBox` package
  beside the outcomes.
- **The settings that name a window apply to `Window` only.** They are `WindowStartupLocation`,
  `ShowInTaskbar`, `Topmost`, `ShowTitleBarIcon`, `OwnerHandle` and `WindowStyleOverrideKey`, and their docs say
  so. The overlay centers itself in the owner and uses the owner rule of the window: the given owner, the
  active window, then the main window or the single view.
- **The overlay has keys of its own.** `MessageBoxOverlayBackground` is the dimming brush, the standard
  `Background` of the overlay, and `MessageBoxOverlayFrameBackground`, `MessageBoxOverlayFrameBorderBrush` and
  `MessageBoxOverlayCaptionForeground` style the frame and the caption. Every variant defines them,
  HighContrast included, and the dimming brush is translucent so the owner stays readable behind the box.
- **Focus stays inside the box.** The overlay swallows pointer input over the owner, cycles Tab within the
  content, and returns focus to the element that had it when the box closes.
- **Both modes share one result path.** The call builds the `MessageBoxContent` from the options, runs
  `ConfigureContent`, and presents the content in the chosen host. The content turns a button, Enter or Escape
  into one outcome through the roles of the button factory and raises it once. The window and the overlay only
  display the content and close on that outcome, and `ShowAsync` returns it. The table of what a close answers
  therefore holds for both, the options validate once, and a test of the answers runs against the content with
  no window.

## 11. Tests

### 11.1 Applying a template without a desktop

A helper pair in `tests/TestSupport` gives a shared test one call shape, as the sharing guide asks of helpers:

| Engine | `Realize(control)` | A host window |
| --- | --- | --- |
| WPF | `BeginInit`, `EndInit`, then `ApplyTemplate`. No window | Needed only by a test of a live variant switch, which carries the interactive-window category |
| Avalonia | `ShowInHostWindow` on the headless platform, which attaches the control to a visual root | Always, and always available |

- **An Avalonia test application includes the theme of the package under test.** `AvaloniaTestApp` of a family
  adds the `StyleInclude` for its packages, as the editor family already does for AvaloniaEdit.
- **A shared test reaches a key through the key holder** (section 5.4), so it overrides a key in one call and
  restores it.
- **A control that must exist before its template does** (an editor in `DiffPanel`) is tested without
  `Realize`.

### 11.2 What the tests pin

- **A realize test for every composite control**, in each engine, asserts that the default template finds
  every part.
- **A default test** reads one Light and one Dark value from the realized template.
- **An override test** sets one key and asserts that the part changed, without touching the template.
- **The parity guard** compares the part constants with the templates of each engine, the state properties
  with the triggers and the pseudo-classes, and the key sets of each engine and each variant, with the WPF
  branch of the key holder (section 4.2) for the keys that one engine lacks. It also compares each color
  fallback in code with its Light entry.
- **A missing include warns once.** A realize test of an Avalonia control without its include asserts one
  warning for each control type.
- **Behavior tests keep their bodies.** They reach the elements through the control's part accessors instead
  of through the presenter's `Frame`, `Input` and `List`.
- **A message box test runs in both presentations.** It asserts the same outcome for the same key, and a
  headless single-view Avalonia test asserts that `Automatic` shows the overlay.
- **A property that keeps a rule keeps its test on the control**, such as a positive `RowHeight`.
- **The sample tests run with the themes included** and assert the override path through the sample's theme
  picker.

## 12. Cost

| Thing | Templated for each instance | Why |
| --- | --- | --- |
| A realized slot of a virtualized list (tree-list row, completion row) | Once for the slot, then reused while the list recycles it | The slots are bounded by the viewport, so the cost does not grow with the items. |
| The visible containers of the quick-pick list | At most `MaxVisibleRows` for each keystroke | The presenter replaces the rows of the list for each state, and WPF's default virtualization does not recycle containers, so a keystroke templates the visible ones again. |
| A row bound again on scroll | Never | A rebind sets properties and text. It sets no `Template`, `Theme` or `Style`. |
| A streamed chat message | Once for the message | A token updates a part and does not apply the template again. |
| A drag preview | Once for each drag | The drag start creates it, and the pointer moving does not. |
| A sticky-scroll row, a breadcrumb separator | Never | They are plain elements rebuilt on scroll and caret moves, styled by a shared style. |
| A text run or an inline element (inlay hint, code lens, color swatch, review row) | Never | The editor rebuilds them for each visual line, and the rows of a code lens or a review block are plain elements styled by one shared style. |
| A render pass, a colorizer call, a generator call | Never | They read cached fields from `ThemeResourceSource`. |

- **A template is applied once for each control instance.** A recycled slot keeps its template.
- **A scroll path creates no templated control.** It updates parts and properties, and may create plain
  elements. A keystroke in the quick pick creates the visible containers of its list, which `MaxVisibleRows`
  bounds, and nothing else.
- **A test counts template applications.** After the first screen, scrolling a list of any length applies
  none, and the count of realized slots is independent of the number of items.
- **The `Performance` tests stay green.** The tree-list refresh, the quick-pick keystroke and the chat-message
  stream are measured, because their rebind paths set a state where they assigned a brush.

## 13. Rejected alternatives

- **Keep the records and add templates.** Rejected: two places hold a look, and the one a host sets last wins
  by an order that nothing states.
- **Generate XAML and AXAML from one source.** Rejected: the dialects differ in triggers against selectors,
  key forms and variant handling, so the generator would be a third language. The shared constants and the
  parity guard cost less.
- **`VisualStateManager` in WPF.** Rejected in section 5.2.
- **`[TemplatePart]` and `[PseudoClasses]` attributes as the declaration.** Rejected: their shapes differ per
  engine and nothing enforces them.
- **Plain string keys in WPF.** Rejected: the theme dictionary does not resolve them (section 2).
- **One theme assembly for each variant**, as AvalonDock does. Rejected: it adds packages for what a
  dictionary does, and the repository keeps no package split until a consumer asks for one.
- **One WPF variant file for each control.** Rejected: a host would merge a dictionary for each control and
  package, which is a second aggregation layer. `Light.xaml` and `Dark.xaml` list keys in sections headed by
  the control, so a change to one control edits one section.
- **Loading the Avalonia theme from a control's static constructor.** Rejected: it changes the application's
  styles as a side effect, in an order that depends on which control a host builds first.
- **A fallback theme for a missing Avalonia include.** Rejected: it either outranks the host's
  application-level overrides, because the resources of an element win, or changes the application's styles
  as the static constructor does (section 6.3).
- **A `Style` or `ControlTheme` passed to a message box call.** Rejected in section 10.1.
- **A second answer path for the overlay.** Rejected: the overlay would answer Enter and Escape by rules of its
  own, and the two presentations would drift (section 10.2).
- **Dependency or styled properties plus a default style for every drawn surface.** Rejected: a renderer is
  not an element, so a style never reaches it, and one mechanism for elements and objects is smaller than two.
- **`ThemeResourceSource` in the editor binding.** Rejected: a Toolkit package cannot reference it
  (section 7.1).
- **A drawn drop line and a preview built from copied brushes.** Rejected: a drawn line needs a source and an
  engine-specific render pass, and a copied brush gives a host nothing to template for each item (section 9).
- **A Markdown re-render on each variant switch.** Rejected: it walks every closed block, and a host that
  rendered the content would have to learn of the switch (section 8).
- **An items control for the tree list.** Rejected: the list already virtualizes on a canvas that places its
  slots by offset and drives the drag, the drop and the overlays, so an items control would add a second
  virtualization.
- **A lookless sticky strip row.** Rejected: rows are rebuilt on scroll, and a template for each costs more
  than the look is worth.
