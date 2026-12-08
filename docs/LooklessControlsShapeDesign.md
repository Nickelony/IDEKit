# Lookless controls - shape and names

This page owns the shape of a lookless control and its names, such as the template parts, the states and the
resource keys.

This page is part of [Lookless controls - design rationale](LooklessControlsDesign.md), whose table names the
page of each section.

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
  fails any other key or part that one engine lacks, unless a row of its host-defined list names the engine that leaves
  a key to a host (section 5.3).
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
  `QuickPickRowModel` with the kind (`QuickPickRowKind`: item, separator or message), the text, the icon, the
  highlight runs, and the deprecated and disabled states.
- **The default theme picks a template for each kind.** Avalonia's default `ItemTemplate` picks the template
  of a row's kind. WPF binds the list's `ItemTemplate` to the box's, which is unset by default, and gives the
  list a template selector, so a row is templated once and a host's `ItemTemplate` still wins.
- **The presenter resolves the icon.** `ResolveIcon` is a host hook, and a data template cannot call a hook, so the
  model carries the resolved image. The model calls the hook when a template first reads `Icon`, so a long list pays for
  the rows it realizes.
- **An attached property writes the highlight runs.** WPF's `TextBlock.Inlines` cannot be bound, so a template
  sets an attached property of the box that builds the inlines from the runs of the model. Avalonia uses the
  same property, so the template reads alike.
- **A row reads `MinRowHeight` from itself in WPF.** The property inherits, so the rows take their least height at once, and a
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

The role never ends in a type word such as `Button` or `Box`, because that word names the default type and not
the role. The find-next button of the find bar is `PART_Next`, and `LooklessParityGuardTests` rejects
a role with a type suffix.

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

- **The pseudo-class is the property name in lower case with hyphens, without an `Is` prefix.** `IsBusy`
  becomes `:busy`, and `HasRows` keeps its prefix as `:has-rows`. A WPF trigger of a state tests for `True`, and the
  default value of the part is the one the state leaves.
- **The engine's own states keep the engine's own names.** The table maps the ones the controls use. The parity guard
  reads a WPF trigger on `IsMouseOver` as the pseudo-class `:pointerover`, which Avalonia sets on every control itself, so
  the Avalonia control sets no pseudo-class for it and its theme only selects it.
- **WPF uses triggers and no visual states.** `VisualStateManager` needs `GoToState` calls in code and a state
  group in every template, and it buys transitions that no control here uses.
- **A look that needs two states is a multi-trigger in WPF and a compound selector in Avalonia.** A selected
  tree-list row looks one way while the list has keyboard focus and another while it has none. WPF reads
  `IsSelected` and `IsSelectionActive` as the conditions of one `MultiTrigger`, and Avalonia selects
  `^:selected:selection-active`. The parity guard reads each property of a condition as a state of its own,
  and a state may stand alone or in a compound selector that starts at the control.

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
  `Foreground`, `BorderBrush`, `BorderThickness`, `CornerRadius`, `Padding`, `Margin`, `Opacity`, `Brush`, `Thickness`,
  `Radius`, `Geometry`, `MinWidth`, `MaxWidth`, `Height`, `Size` or `Style`.
- `{State}` is an optional condition that a part is in at one time, and it is always the last word: `Hover`,
  `Pressed`, `Focused`, `Selected`, `Checked`, `Active`, `Inactive`, `Current`, `Disabled`, `Dimmed`, `Problem`, `Scrubbing`,
  `Error` or `Warning`. A key may carry two, as `TreeListRowElementBackgroundSelectedInactive` does. `Error` and `Warning`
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

- **`Current` and `Active` name two different rows, and `Focused` names keyboard focus.** `Current` is the
  keyboard cursor item of a multi-select list whose selection differs from it, as
  `ICollectionView.CurrentItem` and `DataGrid.CurrentItem` are, so the tree list names its cursor row
  `CurrentRowIndex` and `IsCurrent`. A single-select quick pick whose cursor row is its selection keeps
  `Active`, as VS Code's `QuickPick.activeItems` does (`ActiveRowIndex`, `ActiveItem`, `SetActiveRow`,
  `MoveActiveRow`), and its row keys keep `Selected`, because they style the `ListBoxItem.IsSelected`
  trigger. Both stay as they are, so a later pass reverses neither.
- **WPF wraps the string in `ComponentResourceKey(typeof({Owner}), id)`.** A plain string is not reachable,
  and the type tells WPF which assembly's theme dictionary holds the key. One key has one owner type, because
  the type is part of its identity.
- **Avalonia uses the string itself.** The type name in front keeps keys of different packages apart in the
  one namespace that application resources share.
- **Every key lives in the variant dictionaries of its owner's package, and each variant defines it.** The
  guard fails a key that one variant lacks, a key that one engine lacks unless a row names the engine that leaves it to
  a host (see below), and a key defined twice. A WPF dictionary gives every key a value of its own and aliases none
  (section 2).
- **A key whose value is the same in every variant is defined once, in the file of its control.** A glyph
  geometry is shape and no color, so repeating its path data in three variants and two engines would give one
  value six homes. The guard accepts a key in all the variants of an engine or once in the file of a control,
  and wants every engine to choose the same form.
- **A key that a host defines is declared and left undefined.** The style of the message box buttons
  (`MessageBoxContentButtonStyle`) is the case: the theme leaves the buttons to the style of the button type,
  and the guard lists the key with its reason in its list of undefined keys, which holds only keys that no theme file
  of either engine defines. Avalonia names the same hook as a style class, `{Key}Class`. A listed key that an engine
  starts to define fails, because its row then matches nothing.
- **A key that one engine defines and the other leaves to a host is a row of its own list, which names the engine that
  leaves it.** The hover of a completion row (`CompletionPresenterRowBackgroundHover`) and of a row of the change review
  panel (`ChangeReviewPanelListRowBackgroundHover`) are transparent in WPF, because the row templates draw no hover, and
  have no value in Avalonia. The [theming guide](ThemingGuide.md#the-packages-that-hold-a-lookless-control) tells a host
  which keys it defines.
- **An Avalonia style never reads a key without a value unconditionally.** A setter that reads such a key writes a null
  brush over the hover or pressed look that Fluent and Simple draw, so the theme gives the key no value, and never
  `Transparent` to be safe.
- **The control sets a pseudo-class while the key resolves, and the style that reads the key selects it.** The change
  review panel sets `:row-hover` for a row and `:pressed-background` and `:pressed-foreground` for a pressed button on
  itself, and the completion popup sets `:row-hover` on its list. The key resolves for the actual theme variant. The
  look of the platform theme stays until a host defines the key, and the key then wins over it.
- **The pseudo-classes refresh when the control enters the visual tree, when its theme variant changes and when its
  resources change.** A host that defines or removes the key while the control shows is followed, also when it swaps
  resource dictionaries and changes no variant.
- **WPF needs no gate.** A `DynamicResource` setter whose key does not resolve sets nothing, so a second trigger placed
  after the hover trigger, such as the `IsPressed` trigger that reads the pressed pair, leaves the hover pair showing
  until a host defines the pressed keys.
- **The guard reads the rows as `{engine that leaves the key}: {package}: {key}`.** A key that the other engine starts
  to define, a row that names the wrong engine and a row that matches nothing all fail.
- **The pressed pair of the review panel buttons is no such key.** Neither engine defines it, so it stays in the list
  of undefined keys.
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
- **A shared test reaches a key through the holder.** Section 11.1 shows the call.
- **The holder also exposes the `Uri` of the package's theme files**, so a host's include spells no pack or
  `avares://` string (section 6.3).

### 5.5 New type names

A type name whose last word the vocabulary table lacks is added to the table in the change that adds the type.

- **`QuickPickBox` and `MessageBoxContent`** name the lookless control that shows a quick pick and the lookless
  control that fills a message box window. `Box` is listed only as a framework word and `Content` only as a
  specification noun, so each takes a row with its own reason.
- **`ModalOverlay` and `ModalPresentationMode`** name the lookless layer that shows a modal inside its
  owner window and the enum that selects it. `Overlay` is listed for the parts of a tree list view and
  `Presentation` for a modal, so the reasons widen to cover them, and the enum ends in `Mode` as N7 asks.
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
otherwise a property named for what it sets. Section 10 names the home of each member.
