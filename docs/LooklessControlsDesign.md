# Lookless controls - design rationale

A control is **lookless** when its class holds behavior and its look lives in a theme that a host can change
in part or replace whole. This note decides how every visual control of the editor bindings and the Toolkit
adapters keeps the two apart in WPF and in Avalonia, from one shared source. It covers the classification of
the controls, the base classes, the names, the theme files and their Light and Dark variants, the fate of the
theme records, the tests, the limits on what a template may cost, and the order of the work.

## 1. Why

A presenter or a panel composes its chrome in code and paints it, brush by brush, from an options record. That
shape costs:

- **A look has one door.** A host restyles a control by building a whole record and handing it over. An engine
  style, a resource or a template reaches nothing.
- **The defaults disagree.** A WPF default reads `SystemColors` and an Avalonia default is a fixed color, so
  one call looks different per engine, and only the tree list has a Dark variant.
- **A change of theme is a walk.** The host applies a record again to every live presenter, margin and
  renderer.
- **Composed chrome cannot be retemplated.** `FlatButton` parses a template from a string, and the message box
  builds its panels in a constructor from a long list of options.

## 2. What the engines do

These facts hold for the engine versions the repository pins. Each rule below rests on one of them.

| Engine | Fact | The rule that rests on it |
| --- | --- | --- |
| WPF | `Themes/Generic.xaml` of an assembly that declares `ThemeInfo` styles every control of that assembly, and the host includes nothing. | A WPF host needs no include (section 6). |
| WPF | A control that is not shown has no template. `ApplyTemplate` alone returns `false`, and `BeginInit` then `EndInit` make the control find its default style, with no window and no `Application`. | The test helper realizes a WPF control without a window (section 9). |
| WPF | A resource of a theme dictionary is found by `DynamicResource` only under a `ComponentResourceKey`. A plain string key in that dictionary resolves to nothing. | Every WPF key is a `ComponentResourceKey` (section 5). |
| WPF | A key set in `Application.Resources`, in the `Resources` of a control or in those of an ancestor wins over the theme dictionary. | A host overrides a key where it likes (section 6). |
| WPF | A dictionary with the same keys, merged into `Application.Resources`, restyles new controls at once and shown controls when the resources are invalidated. An object outside the tree never updates. | A drawn surface follows a variant through an element in the tree (section 7). |
| WPF | A relative `Source` in a dictionary that `Generic.xaml` merges fails with "Cannot locate resource", and the pack form `/{Assembly};component/Themes/Light.xaml` resolves. | `Generic.xaml` merges by the pack form (section 6). |
| WPF | AvalonEdit declares its completion list, insight window and search panel as XAML resources of its own assembly: `codecompletion/completionlist.baml`, `codecompletion/insightwindow.baml`, `search/searchpanel.baml` and `themes/generic.baml`. | An engine control keeps its template, and ours adds a style by key (section 3). |
| Avalonia | A theme is a `ControlTheme` that the type of the control selects, and the assembly of the control loads nothing by itself. `Themes/Fluent/AvaloniaEdit.xaml` declares one `ControlTheme` for each of `TextEditor`, `TextArea`, `CompletionList`, `CompletionListBox`, `CompletionTipContentControl`, `OverloadViewer` and `SearchPanel`, plus keyed icon geometries, and an editor without it never realizes its template. | Each package ships one style file, and the host includes it (section 6). |
| Avalonia | A control gets its template when it is attached to a visual root. An unattached control gets none. | The test helper shows the control in the headless window (section 9). |
| Avalonia | The child of a popup, and a control that is only a visual child of another control, gets no theme until the popup or the host is its logical parent (`ISetLogicalParent`). | A popup or a layer host sets the logical parent of what it shows (section 3). |
| Avalonia | A `Light` and a `Dark` entry of `ThemeDictionaries` follow `RequestedThemeVariant` of the application at once for shown controls, and `ThemeVariantScope` does the same for a subtree. A plain key in `Application.Resources` overrides both entries. | A variant is a dictionary entry, and an override is a plain key (section 6). |
| Avalonia | `GetResourceObservable` on an element in the tree reports the new value after a variant switch. | A drawn surface follows a variant through an element in the tree (section 7). |
| Avalonia | A pseudo-class of the control selects a part in a theme, as in `^:active /template/ Border#PART_Frame`. | A state is a pseudo-class (section 5). |
| Both | Applying a template costs tens to hundreds of microseconds per control (measured on a development machine). | A template is applied per realized slot, never per keystroke or per inline element (section 10). |

## 3. Classification

A control is classified by how it makes its pixels, whatever its base class: `DiffPanel` derives from a grid
and is composite.

| Group | A control belongs here when | Treatment |
| --- | --- | --- |
| Composite | it composes elements into a look: a frame, text, icons, buttons, a list | A lookless templated control with a default theme. |
| Drawn | it paints in a render pass or a draw callback: an `OnRender`, a background renderer, a colorizer, a line-element generator, a margin | It keeps its code and reads brushes and pens from theme resources through a `ThemeResourceSource` (section 7). |
| Hosted engine control | an engine or a platform control that a presenter configures: a completion list, an insight window, a context menu, a tooltip | The engine template stays, and the theme adds a style keyed by type or class. |
| Content emitter | it builds an element tree from a model in one call: Markdown, a drag preview | No control of ours. The elements it builds refer to theme resources, or take them from the element that asked. |
| Layout panel | it arranges children and has no look | Unchanged. |
| Behavior only | a presenter, a seam, an automation peer, a window that shows a lookless control | Unchanged, except that it assigns no look. |

- **A popup or a layer host sets the logical parent of what it shows.** The presenters already do it for
  popups (`PopupSeam`). The sticky-scroll strip is a text-view layer, so its factory does the same.
- **An engine control keeps its template.** AvalonEdit's completion list and insight window and AvaloniaEdit's
  completion window, list and overload viewer are styled in place. The theme adds a style that targets them by
  class (Avalonia) or by a `ComponentResourceKey` style (WPF) and sets only the properties the engine exposes,
  such as `Background` and `Foreground`. Retemplating the list would fork its selection and key handling.
- **A drawn control is not a composite one.** A margin, a renderer or the overview ruler has no template,
  because a template would add elements to a surface that exists to paint pixels itself.

The table lists the controls, and its Stage column names the entry of section 11 that converts each one. A
control marked `(new)` is the lookless control that replaces the chrome a presenter or a window builds today,
and each new name is a concept noun that `VocabularyGuardTests` lists with its reason.

| Control | Today | Group | Stage |
| --- | --- | --- | --- |
| `QuickPickBox` (new) | The popup frame, input, placeholder, busy bar and list that `QuickPickPresenter` builds. | Composite | 1 |
| Quick-pick row | A dock panel that `QuickPickRowEmitter` builds for each row. | Composite: the default `ItemTemplate` of the box | 1 |
| `TreeListView` | A `Border` over a canvas, a scroll bar and the overlays. | Composite | 1 |
| `TreeListRowElement` | An internal `Border` for each realized slot. | Composite: public, so a host can retemplate a row | 1 |
| Rename box, filter box, drop indicator | Classes that add elements to the canvas. | Composite: parts of `TreeListView` | 1 |
| Tree-list drag preview | A small window for each drag, or a layer of the host window where the platform allows no window. | Content emitter: it takes its two brushes from the list when the drag starts, because a separate window inherits nothing | 1 |
| `MessageBoxContent` (new) | The panels that `MessageBoxWindow` builds in its constructor. | Composite | 1 |
| `MessageBoxWindow` | A `Window`. | Behavior only: it shows the content, owns the owner, the sound and the outcome | 1 |
| `FeaturePopupFrame` (new) | The `Border` of `FeaturePopupPresenter` that frames hover and signature help. | Composite | 2 |
| Completion popup frame (WPF) | The `Border` of `CompletionPopup` around the list of AvalonEdit. | Composite | 2 |
| Completion row | Item templates built in code. | Composite: a data template of the theme | 2 |
| Completion list, insight window, overload viewer | Controls of AvalonEdit and AvaloniaEdit. | Hosted engine control | 2 |
| Completion tooltip, code-action menu, breadcrumb sibling list | A platform `ToolTip` and `ContextMenu` that presenters configure. | Hosted engine control | 2 |
| `FindBar` | A `Border` that builds its boxes and toggles in code. | Composite | 2 |
| `BreadcrumbBar` | A `UserControl` over a stack panel. | Composite | 2 |
| `StickyScrollStrip` | A `Border` inserted as a text-view layer. | Composite: its rows are plain elements | 2 |
| `FlatButton` | A factory with an inline template. | Replaced by a style of the bar and the strip | 2 |
| `DiffPanel`, `MergePanel` | A `Grid` that holds editors and a splitter. | Composite | 4 |
| `ChangeReviewPanel` | A `Grid` of a diff panel, a list, a status text and a button. | Composite | 4 |
| `ChatTranscriptView`, `ChatMessageElement` | A `UserControl` over an items control, and a `Border` for each message. | Composite | 4 |
| Markdown renderer, emitters, code-block factory | Trees built for each render. | Content emitter | - |
| `OverviewRuler` with its minimap | An element with an `OnRender`. | Drawn | 3 |
| `FindMatchRenderer` | A background renderer. | Drawn | 2 |
| `DiagnosticsRenderer`, `IndentationGuideRenderer`, `DocumentHighlightRenderer` | Background renderers. | Drawn | 3 |
| `DiffHighlightRenderer`, `MergeRegionRenderer` | Background renderers. | Drawn | 3 |
| `BracketPairColorizer` | A colorizing transformer. | Drawn | 3 |
| `BookmarkMargin`, `ChangeMarkerMargin`, `FoldingChevronMargin`, `CodeActionMargin`, `DiffHunkMargin`, `MergeConflictMargin` | Margins of a text area. | Drawn | 3 |
| `ReviewBlockGenerator`, the highlights of `InlineReviewPresenter` | A line-element generator, and renderers. | Drawn | 3 |
| Inlay-hint, code-lens, document-color, inline-value and inline-completion generators, link, semantic-token and TextMate colorizers | Generators and colorizers that take a `TextRunStyle` or a token theme from the host. | Unchanged: text styling that the host passes in | - |
| `SpacedGrid`, `SpacedStackPanel`, `SpacedDockPanel`, `SpacedUniformGrid`, `SpacedWrapPanel` | WPF panels. | Layout panel | - |
| `CommandSurfaceEmitter` | Native menus and toolbars from a catalog. | Behavior only | - |

## 4. The shape of a lookless control

### 4.1 Base classes

- **WPF derives from `Control`** and overrides `DefaultStyleKey` in its static constructor, so
  `Themes/Generic.xaml` styles it. A control that needs item semantics derives from `ItemsControl`.
- **Avalonia derives from `TemplatedControl`**, whose `ControlTheme` the type of the control selects. An items
  control derives from `ItemsControl`.
- **A window stays a `Window`.** The platform owns the title bar, the decoration and the owner and modal
  rules, and a template cannot change them. The look of a window is the lookless control it shows as its
  content.
- **A property that the base class lacks gets the same name in both engines.** Avalonia's `TemplatedControl`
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
| `X.Common.cs` | The shared home of the control, compiled into the project of each engine | The part-name constants, `AttachParts` and `DetachParts`, and the behavior, written against types that both engines name alike (`TextBox`, `ListBox`, `ScrollBar`, `Button`, `ProgressBar`) |
| `X.cs` | Each engine project | The base class, the property registration (`DependencyProperty` or `StyledProperty<T>`), the state wiring and the `OnApplyTemplate` override that finds the parts and calls `AttachParts` |

- **A part is declared once.** The constant in `X.Common.cs` is the declaration, and a `Repository` guard
  reads the constants and checks that the default template of each engine names every one. The guard replaces
  `[TemplatePart]`, whose shape differs per engine and which nothing enforces.
- **Theme files are not shared.** XAML and AXAML differ in triggers, selectors and key forms, so each engine
  writes its own, and the same guard compares their key sets.
- **Behavior touches a part only after `AttachParts`.** A presenter that opens a popup waits for the control's
  internal `TemplateAttached` event, because an Avalonia control gets its template on attach.
- **A missing part disables its behavior and never throws.** A host that retemplates in part keeps a working
  control.
- **A heavy child with a life of its own is created by the control and handed to a host part.** An editor
  exists before the template does, so a test or a host configures it without a template. The part is a
  `ContentPresenter` named `PART_{Role}Host`, and `DiffPanel` hands its three editors to such parts.

## 5. Names

### 5.1 Template parts

A part is named `PART_` followed by its role in Pascal case, with the same name in both engines: `PART_Input`,
`PART_List`, `PART_BusyBar`. The constant is `{Role}PartName`. The default template names a type for each
part, and a host's template may use any type that derives from it, so a host can swap a `TextBox` for its own.

### 5.2 States

A state is a public `bool` or enum property of the control. The property is the one declaration, and each
engine reflects it:

| Property | WPF template | Avalonia theme |
| --- | --- | --- |
| `IsBusy` | `Trigger Property="IsBusy"` | pseudo-class `:busy` |
| `HasRows` | `Trigger Property="HasRows"` | pseudo-class `:has-rows` |
| An enum `Kind` with `Error` and `Warning` | One trigger for each value | `:error`, `:warning` |
| `IsMouseOver`, `IsEnabled` (false), `IsSelected` | The same properties | `:pointerover`, `:disabled`, `:selected` |
| `IsKeyboardFocusWithin` | The same property | `:focus-within` |

- **The pseudo-class is the property name in lower case with hyphens, without an `Is` prefix.** `IsBusy`
  becomes `:busy`, and `HasRows` keeps its prefix as `:has-rows`.
- **The engine's own states keep the engine's own names.** The table maps the ones the controls use.
- **Triggers carry WPF states.** `VisualStateManager` needs `GoToState` calls in code and a state group in
  every template, and it buys transitions that no control here uses.

### 5.3 Resource keys

One key is one string in both engines, built as `{Owner}{Element}{Property}{State}` in Pascal case with no
separator:

- `{Owner}` is the name of the public type that owns the value. It is the control whose template or render
  pass reads the value, or, for a value several types read, the one type that holds the value's home, such as
  `DiffPanel` for the tints of the diff. An internal control names the public control that creates it, so the
  message elements of the chat transcript use `ChatTranscriptView`.
- `{Element}` is an optional name for the part, item or mark that the value styles, such as `Input`, `Row` or
  `Error`.
- `{Property}` is the property the value sets: `Background`, `Foreground`, `BorderBrush`, `BorderThickness`,
  `CornerRadius`, `Padding`, `Brush`, `Thickness` or `Geometry`.
- `{State}` is an optional state name in Pascal case.

Examples: `QuickPickBoxBackground`, `QuickPickBoxRowBackgroundActive`, `TreeListRowElementBackgroundSelected`,
`OverviewRulerErrorBrush`, `DiffPanelAddedLineBrush`.

- **WPF wraps the string in `ComponentResourceKey(typeof({Owner}), id)`.** A plain string is not reachable,
  and the type tells WPF which assembly's theme dictionary holds the key. One key has one owner type, because
  the type is part of its identity.
- **Avalonia uses the string itself.** The type name in front keeps keys of different packages apart in the
  one namespace that application resources share.
- **Every key lives in the variant dictionaries of its owner's package, and each variant defines it.** The
  guard fails a key that one variant lacks, a key that one engine lacks, and a key defined twice.
- **A pen is two keys.** `...Brush` and `...Thickness` build the pen on the drawn surface, which keeps a dash
  pattern that the look does not change in code.
- **A value the control reads for layout or behavior is a property, and a value only the template reads is a
  key.** `RowHeight` of the tree list and `MaxVisibleRows` of the quick pick are properties whose defaults the
  theme sets.

### 5.4 Properties that replace a record

A member of a theme record becomes the standard property of the same name when the base class has one, and
otherwise a property named for what it sets. Section 8 maps each record.

## 6. Themes

### 6.1 Files

Each package that holds a lookless control ships its theme in its own `Themes` folder:

```text
Nickelony.Toolkit.QuickPick.Wpf/Themes/
    Generic.xaml          merges the files below by pack URI; ThemeInfo points WPF at it
    Light.xaml            every key of the package with its Light value, as ComponentResourceKey entries
    Dark.xaml             the same keys with their Dark values
    QuickPickBox.xaml     the default Style and ControlTemplate of one control

Nickelony.Toolkit.QuickPick.Avalonia/Themes/
    Generic.axaml         a Styles file that merges the control files as resource includes
    QuickPickBox.axaml    the Light and Dark entries of one control's keys, and its ControlTheme keyed by its type
```

- **`ThemeInfo` is declared once per WPF package**, with `ResourceDictionaryLocation.None` for the themes of
  the system and `SourceAssembly` for the generic dictionary.
- **`Light.xaml` and `Dark.xaml` list a package's keys in sections headed by the control**, so a change to one
  control edits one section.
- **A package ships no file for a control that it does not hold.** A key has one home, the package of its
  owner type.

### 6.2 Variants

- **Light and Dark are the variants.** Light carries the fixed colors of today's Avalonia defaults. Dark
  carries the dark values of the tree-list record and values chosen to match for the other controls. A WPF
  default that read `SystemColors` becomes the same fixed color, so one pair of variants means one look in
  both engines.
- **Avalonia selects a variant natively.** The `Light` and `Dark` entries of `ThemeDictionaries` follow
  `RequestedThemeVariant`. A host's own variant inherits from one of them.
- **WPF selects a variant by dictionary.** `Generic.xaml` merges `Light.xaml` as the default. A host merges
  `Dark.xaml` into `Application.Resources` for Dark and replaces it with `Light.xaml`, or removes it, to go
  back.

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

An Avalonia host that includes nothing gets a control without a template, as an AvaloniaEdit host without its
theme does. Each package readme states its include next to its install line.

### 6.4 How a host changes a few keys

| Level | WPF | Avalonia | Reaches |
| --- | --- | --- | --- |
| One key, all variants | `Application.Resources[new ComponentResourceKey(typeof(QuickPickBox), "QuickPickBoxRowBackgroundActive")] = brush` | `Application.Resources["QuickPickBoxRowBackgroundActive"] = brush` | Every control of the application |
| One key, one variant | The key in the `Dark.xaml` the host merges | The key in the `Dark` entry of `ThemeDictionaries` | The variant |
| One subtree | The key in the `Resources` of an ancestor | The key in the `Resources` of an ancestor, or a `ThemeVariantScope` | The controls below it |
| One property | A `Style` for the type in the host's resources | A `Style` that selects the type | The controls the selector matches |
| One control | A local value, or a `Template` | A local value, or `Theme` | That control |

A host retemplates only when it needs another structure: WPF sets `Template`, and Avalonia sets `Theme` to a
`ControlTheme` that declares its own template. The key and property levels need no template.

## 7. Drawn surfaces

A drawn surface paints with fields, and it learns the theme once instead of at every pass.
`ThemeResourceSource` is the one mechanism for an element that draws (the overview ruler, a margin) and for a
drawn object that is not an element (a renderer, a colorizer, a generator).

- **A source is bound to an element in the tree.** A control uses itself, a margin uses the text area it sits
  in, and a renderer or a generator uses the text view it draws on. WPF calls `SetResourceReference` on the
  owner through an attached property that the source registers for each key, and Avalonia subscribes to
  `GetResourceObservable`. Both report a new value after a variant switch or an override.
- **The source caches the resolved brush and raises one change event.** The surface reads the cached value in
  its render pass, its colorizer call or its generator call, and invalidates its layer when the event fires.
  No render pass calls a resource lookup.
- **A public brush or pen property of a drawn type stays as a local override.** A value set by the host wins,
  and an unset value falls back to the resolved resource.
- **A key that resolves to nothing falls back to the built-in sample color.** A host that forgot an Avalonia
  include still sees squiggles and guides.
- **The source is public API of the base binding.** The language-feature and document-view bindings read it
  from `Nickelony.CodeKit.Editor.Wpf` and `Nickelony.CodeKit.Editor.Avalonia`, as they read `ToBrush`.

## 8. The theme records

The records go, because a record is a second place that a look lives in, and two places drift. A member that
is look becomes a key and a standard property. A member that decides layout or behavior stays as a property or
an option.

| Record | The look moves to | The other members go to |
| --- | --- | --- |
| `QuickPickTheme` | Keys and standard properties of `QuickPickBox`. The row template is the `ItemTemplate` of the box | `MaxVisibleRows`, `RowHeight` and `TopOffset` become properties of the box, and `Width` is its standard `Width`, which the presenter still clamps to the host |
| `TreeListTheme` | Keys of `TreeListView` and `TreeListRowElement` for selection, focus, drop, edit and preview | Nothing |
| `FeaturePopupTheme` | Keys and standard properties of `FeaturePopupFrame` | `MaxWidth` is the standard property |
| `CompletionWindowTheme` | Keys of the completion frame and a style for the engine's completion list | Nothing |
| `CompletionTooltipTheme` | Keys on the tooltip style (WPF) | `Placement` and `HorizontalOffset` stay options of the completion presentation |
| `CodeActionMenuTheme` | Keys on the menu style | Nothing |
| `DiffTheme` | Keys of the diff and merge panels and of the highlight renderers | Nothing |
| `EditorVisualPalette` | The keys of each drawn surface it names | Nothing |
| `MessageBoxWindowOptions`, its look members | Properties and keys of `MessageBoxContent` | The content and behavior members stay |

- **Every `with`-based customization becomes a key or a property.**
  `FeaturePopupTheme.Default with { MaxWidth = 480 }` becomes a style that sets `MaxWidth`, or a key when the
  value varies by variant.
- **The properties of a presenter or a panel that took a record go with it.** `QuickPickPresenter.Theme`,
  `TreeListView.ViewTheme`, `DiffPanel.DiffTheme` and the theme members of the presentation options are
  deleted from the surface, and the baselines list the removals.
- **`TextMateTokenTheme` and `ThemeCatalog<TTheme>` stay.** They hold syntax token data and a generic catalog,
  and no control look.
- **`MarkdownRenderTheme` stays.** It is the explicit input of a content emitter, which is a static call with
  no owner element, and it carries typography and metrics that the engine-free planner reads.
  `ChatTranscriptView` builds the theme it passes from its own keys, so the transcript restyles through
  resources while a direct caller of the renderer keeps the explicit argument.
- **The vocabulary rows of `...Theme` and `...Palette` change with the records.** Only the TextMate term
  remains.
- **The samples map each sample theme to a set of keys.** The sample host sets the keys on its application
  resources, so the sample exercises the override path that a host uses.

### 8.1 The message box

The options record keeps what a box says and does. The look moves to the content control.

| Stays in `MessageBoxWindowOptions` | Moves to `MessageBoxContent` as properties and keys |
| --- | --- |
| `Labels`, `CustomIcon`, the four icon overrides | The path-icon geometries and brushes, as `MessageBoxContent...IconGeometry` and `...IconBrush` keys |
| `UsePathIcons`, `PlaysSound`, `SoundOverride`, `OwnerHandle` (WPF) | `MaxIconWidth`, `MaxIconHeight`, `MinButtonWidth`, `MinButtonHeight`, `MaxTextWidth` |
| `WindowStartupLocation`, `ShowInTaskbar`, `Topmost`, `ShowTitleBarIcon` | The spacings, the paddings, the orientations and the alignments |
| A `ConfigureContent` hook that receives the content before the window shows | `ButtonsPanelBackground`, which exists in both engines once the look is a template |

- **The settings that exist in one engine only disappear.** Each content has the same properties and keys in
  its engine, and the defaults differ in the theme of each.
- **A style cannot be passed for one call.** An Avalonia style has one parent and a message box opens many
  times, so a change for one box goes through `ConfigureContent`, which sets properties of the content or its
  template.
- **`DefaultButtonStyleKey`, `WindowStyleOverrideKey`, `ButtonStyleOverrideKey` and the two style-key statics
  of the window are deleted.** The button that answers Enter takes the `IsDefault` state that the platform
  button already styles, and the theme or a style of the content replaces the rest.
  `MessageBoxButton<TOutcome>.StyleKey` stays, because it names a style that the host owns.

## 9. Tests

### 9.1 Applying a template without a desktop

A helper pair in `tests/TestSupport` gives a shared test one call shape, as the sharing guide asks of helpers:

| Engine | `Realize(control)` | A host window |
| --- | --- | --- |
| WPF | `BeginInit`, `EndInit`, then `ApplyTemplate`. No window | Needed only by a test of a live variant switch, which carries the interactive-window category |
| Avalonia | `ShowInHostWindow` on the headless platform, which attaches the control to a visual root | Always, and always available |

- **An Avalonia test application includes the theme of the package under test.** `AvaloniaTestApp` of a family
  adds the `StyleInclude` for its packages, as the editor family already does for AvaloniaEdit.
- **A key helper builds the key of an engine.** It returns a `ComponentResourceKey` in WPF and the string in
  Avalonia, so a shared test overrides a key in one call and restores it.
- **A control that must exist before its template does** (an editor in `DiffPanel`) is tested without
  `Realize`.

### 9.2 What the tests pin

- **A realize test for every composite control**, in each engine, asserts that the default template finds
  every part.
- **A default test** reads one Light and one Dark value from the realized template.
- **An override test** sets one key and asserts that the part changed, without touching the template.
- **The parity guard** compares the part constants with the templates of each engine, the state properties
  with the triggers and the pseudo-classes, and the key sets of each engine and each variant.
- **Behavior tests keep their bodies.** They reach the elements through the control's part accessors instead
  of through the presenter's `Frame`, `Input` and `List`.

### 9.3 What changes in the existing tests

- A test that applies a theme record and reads a brush asserts the default or the effect of an override.
- A test of a record's validation is deleted with the record. A property that keeps a rule, such as a positive
  `RowHeight`, keeps its test on the control.
- The message-box theming and settings tests move to the content control. Its behavior tests stay.
- The sample tests run with the themes included and assert the override path through the sample's theme
  picker.

## 10. Cost

| Thing | Templated for each instance | Why |
| --- | --- | --- |
| A realized slot of a virtualized list (tree-list row, quick-pick row, completion row) | Once for the slot, then reused while the list recycles it | The slots are bounded by the viewport, so the cost does not grow with the items. |
| A row bound again on scroll or on a keystroke | Never | A rebind sets properties and text. It sets no `Template`, `Theme` or `Style`. |
| A streamed chat message | Once for the message | A token updates a part and does not apply the template again. |
| A sticky-scroll row, a breadcrumb separator | Never | They are plain elements rebuilt on scroll and caret moves, styled by a shared style. |
| A text run or an inline element (inlay hint, code lens, color swatch, review row) | Never | The editor rebuilds them for each visual line. |
| A render pass, a colorizer call, a generator call | Never | They read cached fields from `ThemeResourceSource`. |

- **A template is applied once for each control instance.** A recycled slot keeps its template.
- **The per-keystroke and per-scroll paths create no templated control.** They update parts and properties,
  may create plain elements, and may instantiate the data template of the visible rows of a list.
- **A test counts template applications.** After the first screen, scrolling a list of any length applies
  none, and the count of realized slots is independent of the number of items.
- **The `Performance` tests stay green, and each control records a before and after measurement.** The
  tree-list refresh, the quick-pick keystroke and the chat-message stream are measured, because their rebind
  paths change from assigning a brush to setting a state.

## 11. The order of the work

The controls convert in groups, and the dependencies set the order.

| Order | Group | Why it comes here |
| --- | --- | --- |
| 1 | The Toolkit controls: the quick pick, the tree list and its rows, the message box | They reference no editor, and the quick pick is the smallest composite with a popup, an input, a virtualized list and a keystroke path, so it proves the foundation. The group also adds the helpers, the guard, the vocabulary rows and the naming rows of section 5 to [CONVENTIONS.md](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md). |
| 2 | The editor surfaces: the popup frame, the completion styles, the find bar, the breadcrumb bar, the sticky-scroll strip | They add `ThemeResourceSource` and `ThemeInfo` to the editor packages. The find bar and its match renderer are the first consumers of the source. |
| 3 | The drawn surfaces: the overview ruler and minimap, squiggles, indent guides, bracket colors, margins, the diff and review highlights, the review blocks | They use the source from group 2. The diff and review highlights must read keys before `DiffTheme` can be deleted. |
| 4 | The panels: the diff, merge and change-review panels and the chat transcript | They read the diff keys and the highlight renderers of group 3, then delete `DiffTheme`. |

A group is done when all of these hold:

- Every control of the group is a lookless control or a drawn surface by this note, with parts, states and
  keys named by section 5.
- Each engine ships its theme with Light and Dark, and the parity guard passes.
- The records of the group are deleted, the `PublicAPI.Unshipped.txt` baselines list the removals and
  additions, and no presenter assigns a brush, a pen or a look metric.
- The tests of section 9 exist and pass in each engine, the `Performance` tests pass, and the measurements of
  section 10 are recorded in the commit.
- The guides that name a deleted record are rewritten, each package readme has its theme section, and the
  samples show the group in Light and Dark in each engine through the agent bridge.

## 12. Rejected alternatives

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
- **Loading the Avalonia theme from a control's static constructor.** Rejected: it changes the application's
  styles as a side effect, in an order that depends on which control a host builds first.
- **A `Style` or `ControlTheme` passed to a message box call.** Rejected: an Avalonia style has one parent.
- **Dependency or styled properties plus a default style for every drawn surface.** Rejected: a renderer is
  not an element, so a style never reaches it, and one mechanism for elements and objects is smaller than two.
- **An items control for the tree list.** Rejected: the list already virtualizes on a canvas that places its
  slots by offset and drives the drag, the drop and the overlays, so an items control would add a second
  virtualization.
- **A lookless sticky strip row.** Rejected: rows are rebuilt on scroll, and a template for each costs more
  than the look is worth.
