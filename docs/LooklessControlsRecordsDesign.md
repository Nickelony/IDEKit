# Lookless controls - records, tests and cost

This page owns the fate of the theme records, the tests, the cost of a template, and the rejected
alternatives.

This page is part of [Lookless controls - design rationale](LooklessControlsDesign.md), whose table names the
page of each section.

## 10. The theme records

A theme record is a second place that a look lives in, and two places drift, so a control has no record of its
look. A member that is look becomes a key and a standard property. A member that decides layout or behavior
stays as a property or an option.

| Record | Where its look lives | Where its other members are |
| --- | --- | --- |
| `QuickPickTheme` | Keys and standard properties of `QuickPickBox`. The row template is the `ItemTemplate` of the box | `MaxVisibleRows`, `RowHeight` and `TopOffset` are properties of the box, and `Width` is its standard `Width`, which the presenter still clamps to the host through the `MaxWidth` of the box |
| `TreeListTheme` | Keys of `TreeListView` and `TreeListRowElement` for rows, selection, focus and edit, and the keys of the drag-and-drop packages for the drop line, the drop highlight and the preview | Nothing |
| `FeaturePopupTheme` | Keys and standard properties of `FeaturePopupChrome` | `MaxWidth` is the standard property |
| `CompletionWindowTheme` | Keys of the completion frame and a style for the engine's completion list | Nothing |
| `CompletionTooltipTheme` | Keys on the tooltip style (WPF) | `TooltipPlacement` and `TooltipHorizontalOffset` are options of the completion presentation |
| `CodeActionMenuTheme` | Keys on the menu style | Nothing |
| `DiffTheme` | Keys of the diff and merge panels and of the highlights, margins and review blocks that read it | Nothing |
| `EditorVisualPalette` | The keys of each drawn surface it names | Nothing |
| `MessageBoxWindowOptions`, its look members | Properties and keys of `MessageBoxContent` | The content and behavior members stay |

- **A record and its consumers change together.** A record is removed in the change that makes its last
  consumer read keys, so no record is left without a job, and no look has two homes.
- **A `with` on a record becomes a style or a key.** A host that set one member with `with` sets the standard
  property in a style, or a key when the value varies by variant.
- **The properties of a presenter or a panel that took a record go with it.** `QuickPickPresenter.Theme`,
  `TreeListView.ViewTheme`, `DiffPanel.DiffTheme`, `MergePanel.DiffTheme`, `InlineReviewPresenter.Theme` and
  the theme members of the presentation options are not members of the public surface, and the baselines list
  their removal.
- **`TextMateTokenTheme` and `ThemeCatalog<TTheme>` stay.** They hold syntax token data and a generic catalog,
  and no control look.
- **`MarkdownRenderTheme` stays for typography and metrics**, with optional colors (section 8).
- **The vocabulary rows follow the records.** The `...Theme` row names the records that stay,
  `MarkdownRenderTheme` and `TextMateTokenTheme` among them, and no `...Palette` row is left, because
  `EditorVisualPalette` is gone.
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

- **A setting that one engine had alone is a property of the content in WPF and in Avalonia.** The settings
  `MessagePanelPadding`, `ButtonsPanelPadding`, `ButtonsPanelBackground`, `MessagePanelToButtonsPanelSpacing`,
  `HorizontalButtonContentAlignment` and `VerticalButtonContentAlignment` are properties of the content in
  every engine, and their defaults differ by engine. `UsePathIcons`, `PlaysSound`, `SoundOverride` and
  `OwnerHandle` describe the WPF window and stay in the record.
- **The padding of the window is the standard `Padding` of the content.** A window with a padding of its own
  would show its background around the bar of the buttons. By default the content has no padding and the
  message panel has 20 on every side, so the engines differ only in the sizes of the buttons, the icon gap and
  the button gap.
- **`WindowStyleOverrideKey` stays**, beside `MessageBoxWindowStyle` (WPF) and `MessageBoxWindowStyleClass`
  (Avalonia). The window stays a `Window`, and a WPF implicit style matches the exact type, so a host's app-wide
  `Window` style never reaches `MessageBoxWindow` without it. It names a style the host owns, as
  `MessageBoxButton<TOutcome>.StyleKey` does for one button.
- **The buttons take their style from a key of the content.** The options have no `DefaultButtonStyleKey` or
  `ButtonStyleOverrideKey`. `MessageBoxContentButtonStyle` (WPF) is declared by `MessageBoxResourceKeys` and
  defined by the host, so a host styles the buttons of a message box apart from its other buttons, as the
  original libraries allowed.
- **A missing key leaves the button's own style in place.** WPF looks the key up and sets the button's style
  only once a key resolves, so the style of the button type stays while no resource has it. Avalonia adds the
  style class `MessageBoxContentButtonStyleClass`, like every other style class of the families. The
  `StyleKey` of one `MessageBoxButton<TOutcome>` still wins for that button, and the button that answers Enter
  takes the `IsDefault` state that the platform button already styles.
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
  `ShowAsync` only. Where the box has no owner or no overlay layer, it shows in a window instead.
- **`Automatic` is the default.** It resolves to `Window` in WPF and on an Avalonia desktop lifetime. In
  Avalonia it resolves to `Overlay` where the owner is a top level that is no window, or where the lifetime is
  single-view, such as on mobile or in the browser. There an explicit `Window` also shows an overlay, because
  a message box must be able to ask its question wherever the host runs.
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
  into one outcome through the roles of the button factory and raises it once.
- **Both modes answer the same way.** The window and the overlay only display the content and close on that
  outcome, and `ShowAsync` returns it. The table of what a close answers therefore holds for both, the options
  validate once, and a test of the answers runs against the content with no window.

## 11. Tests

### 11.1 Applying a template without a desktop

A helper pair in `tests/TestSupport` gives a shared test one call shape, as the sharing guide asks of helpers:

| Engine | `Realize(control)` | A host window |
| --- | --- | --- |
| WPF | `BeginInit`, `EndInit`, then `ApplyTemplate`. No window | Needed only by a test of a live variant switch, which carries the interactive-window category |
| Avalonia | `ShowInHostWindow` of `AvaloniaToolkitTestHost`, on the headless platform, which attaches the control to a visual root | Always, and always available |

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
| A sticky-scroll row, a breadcrumb separator | Never | They are plain elements rebuilt on scroll and caret moves, and their colors come from the strip, the bar or a key. |
| A text run or an inline element (inlay hint, code lens, color swatch, review row) | Never | The editor rebuilds them for each visual line, and the rows of a code lens or a review block are plain elements that take their colors from keys or from the editor. |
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
