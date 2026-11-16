# Inline widgets - host rationale

This page holds sections 3 and 4 of the [inline widget design note](InlineWidgetDesign.md): the engine-free
model of a slot, and the engine host that reserves the slot's height, hosts its widget and handles its focus.

## 3. The model

The model sits in `Nickelony.CodeKit.Editor`, slice `InlineWidgets`, and names no engine type, so a controller
that decides where a widget goes compiles once and a test needs no window.

### 3.1 The types

| Type | Role |
| --- | --- |
| `InlineWidgetSlot` | The description of one widget's place: its key, its `InlineWidgetAnchor`, its `InlineWidgetHeight` and its order. The key is an opaque string a host chooses and uses to find, replace or resize the slot. |
| `InlineWidgetAnchor` | A document offset and an `InlineWidgetPlacementKind`. The offset names the line at the moment the slot is added, and the engine turns the pair into a text anchor (section 3.3), so the offset is never read again. |
| `InlineWidgetPlacementKind` | `Above` or `Below` the line the anchor lies on. A slot above line 1 and a slot below the last line are ordinary slots. |
| `InlineWidgetHeight` | How tall the slot is: `Pixels(n)`, `Lines(n)` or `Content(minimum, maximum)` (section 3.2). |
| `InlineWidgetPlanner`, `InlineWidgetPlan` | The engine-free arithmetic (section 3.4). |

The vocabulary table has no row for `Slot`, `Anchor` or `Height`, and the build adds one for each in the
change that adds the type, as the conventions ask.

### 3.2 Heights

A slot's height is a policy and never a stored pixel count, so a change of the editor's font changes it:

- **`Pixels(n)`** is a fixed height, for a widget that has one, such as a peek frame that the user resizes by
  hand.
- **`Lines(n)`** is `n` times the text view's default line height.
- **`Content(minimum, maximum)`** is the content's desired height measured at the view's width with no height
  limit, then clamped. The layer measures the content, and a change of its desired height invalidates the
  slot's spacers (section 4.2). A widget that grew from 40 to 90 px moved the next line down by 50 px in the
  spike, in every engine.

### 3.3 Anchors and order

- **An `Above` slot anchors at the start of its line and follows the text.** Enter at column 0 moves the
  line's text down and the widget goes with it, because the widget annotates that text.
- **A `Below` slot anchors at the end of its line and stays with the line.** Enter or typing at the end of the
  line leaves the widget under it.
- **The anchor survives deletion.** When its line is deleted the slot attaches to the line where the text
  joined, and a host that wants the widget gone removes it on the edit it already observes.
- **Several slots of one side of one line stack in `order`, then in the order they were added.** An `Above`
  stack reads top to bottom, and a `Below` stack reads top to bottom starting at the line. A feature that
  needs a fixed place in a stack sets `order`.
- **The collapsed state belongs to the engine.** The planner takes a predicate from the host and drops the
  slots of a collapsed line, because a hidden line has no visual line to hold a spacer. An unfold brings them
  back with their state.

### 3.4 The plan

`InlineWidgetPlanner` is a pure function, so the stacking, the ordering and the reserved height of a line have
engine-free tests, and the engine layer holds only calls. Its inputs are the slots with the line each one lies
on now (the engine resolves the line from the text anchor each time, so a stale offset never enters), the
default line height for `Lines(n)`, the measured content height for each `Content` slot, and the
collapsed-line predicate. The plan lists the lines that hold slots, the total above and below for each, and
the entries in stacking order. The host recomputes it when a slot is added, removed, resized or moved to
another line by an edit, and when a fold changes.

## 4. The engine host

### 4.1 Packages and names

The host is `InlineWidgetPresenter` in `Nickelony.CodeKit.Editor.Wpf` and `Nickelony.CodeKit.Editor.Avalonia`,
from one shared source under `shared/Editor/InlineWidgets/` with an `#if AVALONIA` header, as the [editor
sharing guide](EditorSharingGuide.md) says. The presenter role is the vocabulary's: it maps neutral state onto
toolkit surfaces and owns their lifetime. The container of a widget is `InlineWidgetChrome`, a lookless
`ContentControl`; the name avoids `Frame`, which the vocabulary gives to the render frame of the minimap. The
keys of the chrome go into the one key holder of each editor binding package, as the [lookless
note](LooklessControlsDesign.md) asks for every package, and not into a holder of their own. The names are
proposals until the build adds the vocabulary rows.

```csharp
var host = new InlineWidgetPresenter(editor);
var anchor = new InlineWidgetAnchor(offset, InlineWidgetPlacementKind.Below);
IDisposable peek = host.Add(
    new InlineWidgetSlot("peek", anchor, InlineWidgetHeight.Pixels(220)),
    content: peekViewModel);   // a control is shown as it is; any other object goes through a data template
peek.Dispose();               // removes the widget
host.FocusText();
```

`Add` returns an `IDisposable` that removes the widget, because a `...Handle` is a value that refers to one
running operation and a widget is not one. A host that needs to find a widget again resizes or replaces it by
the slot's key. A `Control` content is shown as it is, and any other object is shown through the content
template of the chrome or a data template, which is what a `ContentControl` does in every engine, so an
engine-free controller can hand over a view model and a binding supplies the template.

### 4.2 Reserving the height

One generator of the presenter makes the spacers, and the presenter is the only reserver of height on each
side of a line that holds a slot.

- **An `Above` spacer stands at the start offset of the visual line and a `Below` spacer at the end offset of
  its last document line.** The first sits in the first text line and the second in the last, so a wrapped
  line keeps its text together between them. A line with no text has one offset, and then one spacer carries
  both heights.
- **A spacer is a zero-width element whose measure returns the line's reserved height.** It reads the plan on
  each measure, so a slot that changes size invalidates its spacers and the engine disposes and rebuilds the
  visual line in the same pass.
- **In Avalonia the spacer takes the gap correction of section 2:** its height is `H + lh - g`, its baseline
  offset is `H + baseline - g/2`, and layout rounding is off on it. `g` is
  `LineGap * font size / DesignEmHeight` of the editor's typeface. The host still reads positions from the
  height tree, so a font whose gap the host cannot read costs a pixel and no position.
- **A spacer overrides its caret positioning** so a key press crosses it at no cost, as the two existing
  generators do. Each package keeps its own copy of that override, because a base class would span the Editor,
  the document-view and the language-feature packages.
- **The element generator is not the place of the widget.** It reserves and nothing else, so it builds and
  discards at the engine's rate and holds no control that has state.

### 4.3 Hosting the control

The widgets are children of one layer of the text view.

- **The layer sits above the text layer and below the caret layer.** `InsertLayer` places a new layer directly
  above the layer it names and below the layers inserted there earlier, so a layer inserted above the caret
  layer lands under the sticky strip when it is created after the strip and over the strip when it is created
  before. Inserting above the text layer puts the widgets under the strip in both orders (section 2). A widget
  has its own caret and selection, so the editor's caret layer has nothing to draw there.
- **The layer measures each widget at the view's width** and with the slot's height, or with no height limit
  for a `Content` slot, and reports a changed desired height to the plan.
- **The layer arranges each widget from the height tree**: the top of an `Above` stack is the top of the line,
  and the top of a `Below` stack is the top of the next line minus the stack, or the document height for the
  last line. Those two reads do not depend on the engine's line metrics.
- **A line is collapsed when the top of the next line equals its own.** The presenter hides the widgets of a
  collapsed line (visibility, not removal, so their state survives an unfold) and arranges none of them.
- **The layer invalidates its measure and arrange when the visual lines change, and its arrange when the
  scroll offset changes.** Either hook moves the widgets with the text, and the presenter keeps both: the
  second costs one invalidation, and a scroll that the text view applies without a new pass reaches at least
  one.
- **In Avalonia the presenter gives the layer the text view as its logical parent** (`SetParent`), as the
  [lookless note](LooklessControlsDesign.md) says, so the layer takes its template and follows a variant
  switch.
- **A widget that no visual line shows keeps living.** Its position is computed from the height tree, so a
  widget above the viewport is arranged above the clip, holds its focus and its text, and costs one arrange
  per pass.

The widget is pinned horizontally at the view's left edge and as wide as the view. A widget that scrolls
sideways with the text is a different policy and needs a measure of its own; the spike did not build it, and
section 5 says what waits for it.

### 4.4 Scrolling and the scroll bar

The scroll bar counts a slot once the slot's line has been built, so the presenter builds it when the slot is
added, resized or moved. A slot far from the viewport, or moved there by an edit, otherwise makes the thumb
jump when the user scrolls to it. The AvaloniaEdit option `AllowScrollBelowDocument` adds a viewport of scroll
space below the text, and the measurements ran with it off.

The cost was measured as the mean time of one scroll step over a document of 3,000 lines, 40 lines in the
viewport, with 0, 5 and 50 widgets spread over the 300 lines that the run scrolls through, and with 50 widgets
of 20 px each in 50 consecutive lines. Each widget was a panel with a text block, a text box and a button. The
table gives the means of the kept run, in ms.

| Engine and measure | Host | 0 | 5 | 50 | 50 dense |
| --- | --- | --- | --- | --- | --- |
| WPF, scroll step to idle | Control in the visual line | 0.83 | 0.88 | 0.67 | 1.00 |
| | Layer of the text view | 0.94 | 1.11 | 1.50 | 1.29 |
| | Adorner layer | 1.19 | 1.76 | 1.10 | 0.92 |
| Avalonia, layout plus Skia software render | Control in the visual line | 5.41 | 5.12 | 7.50 | 5.80 |
| | Layer of the text view | 5.61 | 5.91 | 5.56 | 5.88 |
| | Adorner layer | 5.21 | 5.07 | 5.83 | 5.94 |

The table does not rank the hosts. An earlier run of the same spike gave 0.33 to 0.77 ms in WPF and 4.98 to
6.51 ms in Avalonia with a different order, so the difference between hosts is inside the noise between runs,
and the desktop was in use during both. The 95th percentile reached 5.1 ms in WPF and 17.4 ms in Avalonia,
where the headless platform adds jitter, and the worst single steps were 63 ms and 42 ms. The first Avalonia
figures include a software render and no GPU, and the WPF figures stop where the render thread starts. The
numbers say that 50 widgets stay well inside the 16.7 ms budget on the mean and that the tail needs a closer
look in a real window; they say nothing of 500 widgets.

### 4.5 Focus and input

Keyboard focus in a widget works in every engine once the editor stops answering for it, so a small amount of
behavior lives in `InlineWidgetChrome`.

| Engine | The chrome does | Because |
| --- | --- | --- |
| Both | Swaps `TextArea.ActiveInputHandler` for an empty handler while the focus is inside any widget, and restores the handler it replaced when the focus leaves. | Every key binding, command binding and mouse selection handler of the text area belongs to that one handler, so one swap removes them all with no list to keep. |
| Both | Cycles its tab navigation. | The text area sets its tab navigation to none, so `Tab` would leave the widget; with the cycle it moves between the widget's own controls. Measured with the swap in every engine, and in Avalonia without it. |
| Both | Handles `Escape` by returning the focus to the text area and marking the key handled. | A widget must be left by the keyboard, and `FocusText()` is the same call for a host. |
| Both | Handles a pointer press that no control of the widget handled and puts the focus on the chrome. | Otherwise the text area takes the focus and the caret (measured in Avalonia, where the handled press alone sufficed). |
| Avalonia | Marks `GotFocus` handled. | `TextEditor` redirects it to the text area (section 2). |
| Avalonia | Marks the input-method request handled. | The text area would hand the editor's client to the widget's text box (section 2). |

WPF needs no input-method handling (section 2).

The swap has consequences that a host must know. A stacked input handler ends, and with it a snippet session
that the editor runs; the repository has no linked-editing handler. The WPF completion popup closes, because
the focus leaves the text area, and inline completion has nothing to show while the focus is in a widget. The
end of the stacked handlers is necessary and no side effect to avoid: a stacked handler sees the tunneling
preview keys of the widget's text box before the widget does. The handler the swap replaced comes back when
the focus leaves, and the stacked handlers do not.

Two other mechanisms were measured and rejected:

- **Suspending the default handler** (`Detach` and `Attach` on `DefaultInputHandler`) leaves the stacked
  handlers running, so they still see the widget's keys, and `Attach` throws when the handler is attached
  twice, so it needs a state of its own that the swap does not.
- **Filtering.** In WPF a command filter needs a handled `Tab` and a focus move by hand (section 2), and a key
  filter alone stopped neither `Tab` nor `Ctrl+Z`. In Avalonia a key filter that marks navigation keys and
  chords handled passed the probes and swallows the chords that the window binds, and a filter over the text
  area's gestures missed `Down`.

The swap is the smallest mechanism that passed every probe in each engine, and one rule is easier to keep in
step with the engines than a filter for each.

The scroll wheel needs nothing in Avalonia: it bubbles from a widget through the text view to the editor's
scroll viewer (150 px over a widget and over the text), and a widget with a scroller of its own handles it
first. The WPF wheel is unmeasured.

### 4.6 Look

`InlineWidgetChrome` is lookless as the [lookless note](LooklessControlsDesign.md) decides: a `ContentControl`
whose default theme gives the background, border and padding from keys, with a content part named
`PART_Content` and the state of the focus as a trigger in WPF and the pseudo-class `:focus-within` in
Avalonia. The chrome is one control for each widget, never one for each line of a scroll path, so its template
cost is the cost of the widget. The content is the host's: a lookless view that follows a variant by its own
template. The chrome adds no look to it.
