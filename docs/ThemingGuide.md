# Theming guide

A lookless control keeps its behavior in code and its look in a theme, so a host changes one key, one property or the
whole template without touching the control. This guide owns what a host includes, how it selects Light, Dark and
high contrast, and how it overrides a few keys. [The design note](LooklessControlsDesign.md) gives the reasons.

## The packages that hold a lookless control

| Package | Controls | Key holder |
| --- | --- | --- |
| `Nickelony.Toolkit.MessageBox.Wpf`, `Nickelony.Toolkit.MessageBox.Avalonia` | `MessageBoxContent`, `MessageBoxOverlay` | `MessageBoxResourceKeys` |
| `Nickelony.Toolkit.QuickPick.Wpf`, `Nickelony.Toolkit.QuickPick.Avalonia` | `QuickPickBox` | `QuickPickResourceKeys` |
| `Nickelony.Toolkit.TreeList.Wpf`, `Nickelony.Toolkit.TreeList.Avalonia` | `TreeListView`, `TreeListRowElement` | `TreeListResourceKeys` |
| `Nickelony.Toolkit.DragDrop.Wpf`, `Nickelony.Toolkit.DragDrop.Avalonia` | `DropLine`, `DropHighlight`, `DropHint`, `DragPreview` | `DragDropResourceKeys` |
| `Nickelony.CodeKit.Editor.Wpf`, `Nickelony.CodeKit.Editor.Avalonia` | `FindBar`, `DiffPanel`, `MergePanel`, the editor surface, and the drawn surfaces: the find matches, the tints and icons of a diff, a merge and an inline review, the overview ruler, the squiggles, the indentation guides, the bracket colors and the margins | `EditorResourceKeys` |
| `Nickelony.CodeKit.Documents.Views.Wpf`, `Nickelony.CodeKit.Documents.Views.Avalonia` | `ChangeReviewPanel` | `DocumentViewsResourceKeys` |
| `Nickelony.CodeKit.LanguageFeatures.Wpf`, `Nickelony.CodeKit.LanguageFeatures.Avalonia` | `FeaturePopupChrome`, `BreadcrumbBar`, `StickyScrollStrip`, the completion window, the WPF completion tooltip, the code-action menu and the list of the breadcrumb siblings, and the drawn surfaces: the document highlights, the code-action light bulb, and the look of inlay hints, inline values, inline completions, code lenses, color swatches and links | `LanguageFeaturesResourceKeys` |
| `Nickelony.CodeKit.Markdown.Wpf`, `Nickelony.CodeKit.Markdown.Avalonia` | `ChatTranscriptView` and the colors of rendered Markdown, which no other control owns | `MarkdownResourceKeys` |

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
`ControlTheme` that declares its own template. A template that lacks a part leaves the behavior of that part off and
never throws.

The drag preview is the one control that shows in a window of its own, which does not inherit the resources of the
element that started the drag. `DragPreviewPresenter.Show` therefore resolves each key of `DragPreview` once, on that
element, and sets the values in the resources of the preview, so an override on an ancestor of the source reaches the
preview, and a variant switch reaches the next drag. Avalonia also gives the preview window the theme variant of the
source. A key that a host reads in its own template of the preview, and that is no key of the package, resolves through
the application resources and the theme dictionaries.

## The text editor and the drawn surfaces

The engine colors its text editor from the colors of the system, and a style of another assembly never reaches an engine type
by itself. `EditorSurface.ApplyStyle(editor)` therefore styles an editor, its text area and its text view with the keys that
start with `EditorSurface`. WPF applies three keyed styles with `SetResourceReference`, which a host does the same way for an
editor it creates (`EditorResourceKeys.EditorSurfaceStyle`, `EditorSurfaceTextAreaStyle` and `EditorSurfaceTextViewStyle`).
Avalonia adds the style class `EditorResourceKeys.EditorSurfaceStyleClass`, so an editor that never asks keeps the look of the
engine. The style also sets what the keys cannot hold: the selection gets no foreground and no border of its own, so the
selected text keeps its syntax colors, and the lines get the height ratio 1.35.

A style cannot build the pen of the current-line border, because a pen needs two keys that follow a variant. `ApplyStyle`
therefore keeps the `CurrentLineBorder` of the text view in step with `EditorSurfaceCurrentLineBorderBrush` and
`EditorSurfaceCurrentLineBorderThickness`, and leaves a border that the host assigned to the text view alone.

The completion window is an engine control that a presenter creates, so it takes the same route. The WPF popup applies two
keyed styles with `SetResourceReference`, one for the border that frames the list and one for the tooltip
(`LanguageFeaturesResourceKeys.CompletionPresenterWindowStyle` and `CompletionPresenterTooltipStyle`), and the presenter adds
the style class `CompletionPresenterWindowStyleClass` to the completion list of AvaloniaEdit. The keys that start with
`CompletionPresenterWindow` give the frame its colors and border, and `CompletionPresenterTooltip` gives the WPF tooltip its
colors, border and padding. The side and the offset of the tooltip are the options `TooltipPlacement` and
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
Light value of its key, and `LooklessParityGuardTests` compares each fallback in code with the Light entry of both engines.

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
