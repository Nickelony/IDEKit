# Lookless controls - themes and drawn surfaces

This page owns the theme files and their Light, Dark and HighContrast variants, the drawn surfaces, the
content that follows a variant, and drag and drop.

This page is part of [Lookless controls - design rationale](LooklessControlsDesign.md), whose table names the
page of each section.

## 6. Themes

### 6.1 Files

Each package that holds a lookless control ships its theme in its own `Themes` folder:

```text
Nickelony.Toolkit.QuickPick.Wpf/Themes/
    Generic.xaml          merges Light.xaml and the control styles by pack URI; ThemeInfo points WPF at it
    Light.xaml            the keys that differ by variant, with Light values, as ComponentResourceKey entries
    Dark.xaml             the same keys with their Dark values
    Classic.xaml          the color keys, each read from SystemColors through x:Static
    Aero2.NormalColor.xaml, Aero.NormalColor.xaml, AeroLite.NormalColor.xaml
                          empty, so that WPF does not fall back to Classic.xaml on a normal desktop
    QuickPickBox.xaml     the default Style and ControlTemplate of one control, and the keys that are the
                          same in every variant

Nickelony.Toolkit.QuickPick.Avalonia/Themes/
    Generic.axaml         a Styles file that merges the control files as resource includes
    QuickPickBox.axaml    the Light, Dark and HighContrast entries of one control's keys, its ControlTheme
                          keyed by its type, and the keys that are the same in every variant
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

- **Light and Dark are fixed palettes, the same in every engine.** Dark carries the dark values of the tree
  list and values chosen to match for the other controls, so one pair of variants means one look.
- **The system selects HighContrast in every engine.** WPF reads the system colors in its high-contrast
  dictionary, because a fixed palette alone would take those colors away from the users who need them.
  Avalonia gives it a fixed palette, as the next bullet shows.
- **WPF selects Light and Dark by dictionary.** `Generic.xaml` merges `Light.xaml` as the default. A host
  merges `Dark.xaml` into `Application.Resources` for Dark and replaces it with `Light.xaml`, or removes it, to
  go back.
- **WPF selects HighContrast by theme.** Under high contrast WPF loads `Classic.xaml`, so the host merges
  nothing and writes no code. A host's merged `Dark.xaml` outranks the themed dictionary, so the readme tells
  a host to merge no variant while `SystemParameters.HighContrast` is set. No test switches the system's
  contrast, so a live switch is checked by hand in the sample.
- **Avalonia selects Light and Dark natively.** The `Light` and `Dark` entries of `ThemeDictionaries` follow
  `RequestedThemeVariant`. A host's own variant inherits from one of them.
- **Avalonia selects HighContrast by variant.** Each theme dictionary gains a `HighContrast` entry with a
  fixed high-contrast palette, under `ThemeVariantResolver.HighContrast`, a `ThemeVariant` that inherits
  `Dark`, so a key an entry lacks falls back to Dark. Because Fluent has no such variant to inherit, the host sets
  `RequestedThemeVariant` to it when `PlatformSettings.GetColorValues().ContrastPreference` is `High`, and
  `ThemeVariantResolver.Resolve` and `Follow` do that for the host.
- **The buttons of a message box keep their outline in the panel.** They get it from `HighContrast` entries
  for the `ButtonBorderBrush` keys of Fluent, in the resources of the panel that holds them.
- **The parity guard treats HighContrast as a third variant.** `QuickPickBoxBorderBrush` is a key in every
  variant.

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
| One key, one variant | The key in a dictionary of the host's own, merged after every package theme file, including a file that includes another package's | The key in the host's `Dark` entry of `ThemeDictionaries` | The variant |
| One subtree | The key in the `Resources` of an ancestor | The key in the `Resources` of an ancestor, or a `ThemeVariantScope` | The controls below it |
| One property | A `Style` for the type in the host's resources | A `Style` that selects the type | The controls the selector matches |
| One control | A local value, or a `Template` | A local value, or `Theme` | That control |

A host retemplates only when it needs another structure: WPF sets `Template`, and Avalonia sets `Theme` to a
`ControlTheme` that declares its own template. The key and property levels need no template.

## 7. Drawn surfaces

A drawn surface paints from cached fields, so it learns the theme once instead of at every pass.
`ThemeResourceSource` is the one mechanism for an element that draws (the overview ruler, a margin) and for a
drawn object that is not an element (a renderer, a colorizer, a generator). `ThemedTextRunStyle` and
`ThemePenSource` are built on it.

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
  inline-completion generators, the swatch border of the document-color generator and the link decoration are
  keys owned by each type, read through a source bound to the text view. The `Style` property stays as the
  local override, like a drawn surface's public brush. A gray fixed in code is look too, so every part of the
  look takes the same mechanism.
- **A generator that builds rows reads its colors from keys or from the editor.** The review block and the
  code lens create plain elements in code. The code lens reads its foreground through a `ThemedTextRunStyle`,
  and the review block binds its text and background to the editor and reads its tints through a
  `ThemeResourceSource`.
- **The keys belong to the public type that creates the generator.** Both generators are internal, and a WPF
  key needs a public owner type, as section 5.3 gives for an internal control. A host's override of the lens
  style is `CodeLensPresentationOptions.Style`, a member of the options record that the controller factory
  takes.
- **Syntax styles stay host input.** Semantic-token and TextMate styles are syntax data from a token theme, as
  `TextMateTokenTheme` is, and no control look.

### 7.1 Where the source lives

`ThemeResourceSource` is public API of a Toolkit leaf per engine, `Nickelony.Toolkit.Theming.Wpf` and
`Nickelony.Toolkit.Theming.Avalonia`. The two form a group that the neutral `Nickelony.Toolkit.Theming`
package does not join, because every member names an engine type.

- **Consumers in more than one family need it.** The editor bindings read the source for their drawn surfaces. The
  Toolkit controls need the check for a missing Avalonia template and the one `HighContrast` variant. A `Toolkit`
  package references no `CodeKit` package, so a home in `Nickelony.CodeKit.Editor.{Engine}` would serve the
  editor only. The Avalonia drag-and-drop package takes the leaf for that check and the variant, and neither
  drag-and-drop package takes `ThemeResourceSource`: they read a key once, on the source element, when a drag starts
  (section 9).
- **A rule that two families need lives in a Toolkit leaf.** The
  [namespaces page](ArchitectureNamespacesGuide.md#one-home-for-a-rule) gives the reason. A public type is also not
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
  (`TryFindResource`, which takes the theme variant in Avalonia), and sets it in the `Resources` of the
  preview control, so an ancestor override still applies and the template still refers to keys.
- **A drag needs no live subscription.** A drag is too short for a variant to change, so the read needs no
  live subscription from the theming leaf, and the preview needs no `Application`, which a WPF control in a
  WinForms host does not have. Avalonia copies the theme variant of the source to the preview root, because a
  variant scope above the source does not reach a separate window.
