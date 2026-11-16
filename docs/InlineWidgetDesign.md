# Inline widgets - design rationale

An **inline widget** is a control that an editor places between two lines of its text: the peek of a
definition, a chat prompt, a rename box or the detail of an error, as the view zones of Visual Studio Code do.
This note decides how one engine-free model and one host per editor engine give any control that place in WPF
and in Avalonia. It covers what the engines allow, the model, the host, the generators that reserve
vertical space today, the rules the work in flight must keep so the host fits later, and the rejected
alternatives.

## 1. Why

A widget needs the following, and no type of the repository provides them together:

- **Height between lines.** The widget pushes the lines below it down and the scroll bar counts it, so the
  text under it stays readable and editable.
- **A place that follows the text.** It stays with its line through edits, scrolls with the text, and folds
  away with the region that hides its line.
- **Real input.** A text box in a widget takes the focus, the keys and the input method, and the editor's own
  input does not answer for it.
- **One owner of a line's reserved height.** Reservers on the same side of the text do not add up (section 2),
  so the host owns the reservation of a line once a widget can sit there.

Two generators reserve height today. `ReviewBlockGenerator` draws removed or added lines above or below a
line, and `CodeLensGenerator` draws a row above a declaration. Each builds its row in code inside a visual
line, owns its anchoring, and cannot hold a focusable control. A peek, a chat prompt and a rename box need all
of them, and a block or a lens row on the same line should stack with them.

The terms of this note are fixed here:

- **A widget** is the control. **A slot** is the space it reserves and the record that describes it.
- **A spacer** is the zero-width element in a visual line that reserves a slot's height.
- **The host** is the per-engine object that owns the spacers, the layer and the widgets of one editor.

## 2. What the engines do

These facts hold for the engine versions the repository pins. Each rule below rests on one of them. They come
from the engine sources and from a spike per engine: a throwaway project outside the repository that reserved
height with a spacer in three ways (a control inside the visual line, a control in a layer of the text view,
and a control in the adorner layer over the text view) and measured each. The WPF spike ran in a window of its
own on a real desktop and sent keys only while its window was the foreground window; a run that lost the
foreground ended at once and was repeated. The Avalonia spike ran on the headless platform with the Skia
renderer and its input helpers, so no real input reached any window. The outputs of the runs were kept. A
claim that rests on the engine source and no output says "by the source", and a claim that no run shows says
"unmeasured".

| Engine | Fact | The rule that rests on it |
| --- | --- | --- |
| Both | A visual line takes the height of its text line, and a zero-length inline object whose element is zero wide, `H + one line` tall and carries a baseline offset of `H + the text's baseline` makes the line `H` taller. The text sits on the baseline, so the space is above it. The line below moved by `H` plus one line height, exactly in WPF. A spacer at the start of line 1 pushed the text of line 1 down in every engine, and a spacer on the empty last line reserved space below the text in WPF (the last line in Avalonia is unmeasured). | A spacer reserves a slot (section 4.2). The host reads every position from the engine's height tree (section 4.3). |
| Avalonia | A line that held a spacer was 3.4 px taller than `H + one line` with a font that has a line gap. The text formatter adds the font's line gap to the height of an inline object and half of it to its baseline, and `DefaultLineHeight` and `DefaultBaseline` already hold the gap, so the gap counts twice (by the source of the formatter's line metrics). Layout rounding then rounds the spacer's desired height up to whole pixels. With a line gap of 2.39 px the excess was 3.38 px; subtracting the gap from the spacer's height and half of it from its baseline offset left 0.38 px; turning layout rounding off on the spacer instead left 2.39 px; both together left 0 px. A font with no line gap left 0.40 px, the rounding alone. | In Avalonia a spacer's height is `H + lh - g`, its baseline offset is `H + baseline - g/2`, and it opts out of layout rounding, where `g` is the line gap of the editor's typeface (section 4.2). |
| Both | Reservers on the same side of the text do not add: a 60 px spacer above the text and a one-row element above the text on one line gave the height of the taller. An element above the text and a spacer below it add: 60 px below plus one row above gave the sum, because a line takes its largest ascent and its largest descent. The second generator's element is constructed too, since the engine asks every generator at a zero-length element's offset. | One owner reserves each side of a line (section 4.2). |
| Both | The text view measures an inline object with an infinite size (by the source). | A widget cannot take its width from its spacer, so it sits in a layer that measures it at the view width (section 4.3). |
| Both | The scroll extent learns the height of a line when the line's visual line is built. A slot below the viewport added nothing to the extent until its line was built, and building it once (`GetOrConstructVisualLine`, 0.7 to 1.7 ms in the WPF runs) made the extent exact. | The host builds the visual line of a slot when the slot is added or resized (section 4.4). |
| Both | The visual line of an inline object that scrolls away is disposed and the element leaves the tree. The engine then moves the keyboard focus to the text area (by the source), and the focus did not return when the line scrolled back. A control in a layer kept its focus and its text through a redraw, an edit above it and a scroll of 300 lines. | A widget lives in a layer, never inside a visual line (section 4.3). |
| Both | A layer that the text view arranges is not arranged again when the rectangle is unchanged. With neither the scroll-offset hook nor the visual-lines hook the widgets stayed where they were during a 10-line scroll (0 px of 164 in WPF, 0 px of 190 in Avalonia). Either hook alone was enough. With the hooks the position error of the widgets was 0 px in WPF and at most 0.35 px (layout rounding) in Avalonia. | The host invalidates its layer when the visual lines change, and when the scroll offset changes (section 4.3). |
| Both | The text view arranges its layers after it has built its visual lines in the same layout pass (by the source), so a layer that reads `GetVisualTopByDocumentLine` there reads current values. | The layer positions its widgets from the height tree in its own arrange (section 4.3). |
| Both | A collapsed line has no height in the height tree: the top of the next line equals its own top. A widget on a collapsed line was hidden by that test and came back on unfolding with its state. | The host hides the widgets of a collapsed line from the height tree and knows nothing of folding (section 4.3). |
| Both | An anchor at the start of a line that moves after an insertion at its offset followed the text when Enter was pressed at column 0. An anchor at the end of a line that stays before an insertion stayed with its line for Enter and for typing at the end. An anchor that survives deletion moved to the next line when its own line was deleted, and a range deletion over it left it on the line at the join. | Slots anchor with engine text anchors of these two kinds (section 3.3). |
| WPF | An inline object adds a caret stop of its own: the caret needed one extra key press to cross a spacer at the start or at the end of a line. The element of AvaloniaEdit has the same shape (one visual column, no document length), and the Avalonia caret is unmeasured. | A spacer overrides its caret positioning, as `ReviewBlockGenerator` and `CodeLensGenerator` do (section 4.2). |
| WPF | With nothing guarding, `Tab` in a text box inserted one tab character into the document, and `Ctrl+Z` in a text box with no history of its own undid the document's last edit. Letters, `Enter`, the arrows, `Backspace`, `Delete` and `Ctrl+A` did nothing to the document. | The widget's chrome keeps the text area's input away while the focus is inside (section 4.5). |
| WPF | The tab character reaches the document by two routes, and either one is enough: the command the text box runs from its own class binding, and the text area's key binding when the unhandled key bubbles up. A filter that answers `CanExecute` false for the commands the text area binds stopped `Ctrl+Z` and not `Tab` (the tab character was still inserted), a filter that marks keys handled stopped neither, and the command filter with a handled `Tab` that moved the focus by hand stopped every probe. | A filter needs two mechanisms and a hand-made `Tab` (section 4.5). |
| WPF | Replacing the text area's active input handler with an empty one while a widget held the focus stopped every probe in one step, with no hand-made `Tab`: with the chrome cycling its tab navigation, `Tab` and `Shift+Tab` moved between the widget's own controls. Without the cycle, `Tab` leaves the widget, because the text area sets its tab navigation to none (by the source); that variant was not kept in the final run and is unmeasured. | The chrome swaps the active input handler and cycles its tab navigation (section 4.5). |
| WPF | The text area's input-method support acts only while the text area itself has the keyboard focus (by the source), and `IsInputMethodSuspended` read `False` on a text box inside the layer. | The input method of a widget needs no guard in WPF (section 4.5). |
| Avalonia | `TextEditor` forwards the focus of any bubbled `GotFocus` to its text area: `Focus()` of a text box inside the text view returned `False` and the text area kept the focus. Marking the event handled at the widget's root made it return `True`. | The chrome handles `GotFocus` (section 4.5). |
| Avalonia | The text area answers the input-method request that bubbles from a text box inside the text view with its own client, so composition would go to the editor. Handling the request at the widget's root gave the text box its own client. | The chrome handles the input-method request (section 4.5). |
| Avalonia | A pointer press on a dead area of a widget moved the editor's caret and took the focus. A handled press at the widget's root alone kept both. `Down` in a text box moved the editor's caret, and the swap of the active input handler stopped it; filtering the gestures of one binding list missed `Down`. `Tab` moved between the widget's own controls once the chrome cycled, with no guard. | The chrome handles pointer presses and swaps the active input handler; it does not filter gestures (section 4.5). |
| WPF | A press raised as a routed event on a dead area did not move the caret or the focus in any variant, so that spike proved nothing about the press. | A real press is part of the sample drive (section 7). |
| Avalonia | A control in the adorner layer over the text view did not see a resource set on the editor, and under a Dark `ThemeVariantScope` around the editor it resolved Light. A layer child that `SetParent` gave the text view saw the resource and resolved Dark. Giving the adorner content a logical parent was not tried and is unmeasured. | The look of a widget follows its editor, so the layer sits in the text view (section 8). |
| Avalonia | The scroll wheel over a control in the adorner layer scrolled the editor by 0 px, against 150 px over the text and over a control in the text view. The WPF wheel is unmeasured. | Section 8. |
| WPF | A control in the adorner layer found a resource set on the editor, and none of the input probes needed a guard there; `Tab` moved between the widget's own controls. | Section 8. |
| Avalonia | `InsertLayer` places a new layer directly above the layer it names, below the layers inserted there before. With the sticky strip and the widget layer both inserted above the caret layer, the later one ended up lower. Inserting the widget layer above the text layer put it under the caret layer and under the strip in both orders. | Section 4.3. The WPF `InsertLayer` has the same code (by the source) and is unmeasured. |
| Both | A scroll of one line, repeated over 300 lines, with 0, 5 and 50 widgets and with 50 widgets in 50 consecutive lines, changed the mean step time by no more than the noise between two runs (section 4.4). | The layer arranges its widgets on every pass without a cull (section 4.4). |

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

## 5. The generators that reserve height today

Review blocks and lens rows stay generators until the host has a policy that scrolls a widget sideways with
the text. Both rows scroll with the text today, and the pinned widget of section 4.3 would be a regression for
them. The decision, the measurement of 500 slots and the move are one piece of work, and until then the
generators keep their place and their reservation.

### 5.1 Review blocks

`ReviewBlockGenerator` builds a block of removed or added lines as a canvas of rows inside a visual line,
tinted with the colors of a theme record. It is the case the host is for: lines the document does not hold,
shown above or below a line, with the text, the caret and the selection unable to see them.

The block moves onto the host as one slot per block, with `Lines(rows)`, once the host scrolls with the text.
The move gains:

- **Anchoring through edits.** The owner clears the blocks on every text change, because a block names a line
  number.
- **Several blocks on one line,** stacked by order, where `ReviewBlockGenerator` keeps the first and drops the
  rest.
- **A style** for the rows, in place of a fixed `4096` px tint width and a theme record.
- **Controls in a block.** An accept and a reject button can sit in the block. A focusable control in an
  inline object loses its focus on a scroll and lets the keys reach the text area, so the actions stay in
  margins until then.

Until the move the block stays an inline-object generator whose rows are plain elements styled by one shared
style, as the rows of the sticky strip are (section 6).

### 5.2 Code lenses

`CodeLensGenerator` builds one row of text lenses above a declaration, and is internal (section 6), so the
host can take it over without a break. It joins the host as a slot of `Lines(scale)`, where the scale is
`CodeLensPresentationOptions.FontScale` and a row is as tall as [the code lens
guide](EditorLanguageFeaturesActionsGuide.md#code-lenses) says, once the host scrolls with the text and the layer has
been measured with one slot for each declaration of a large file, because the cost table says nothing of 500
slots and a lens row is text with a click, with no focus to keep.

A lens above a line that also holds a peek or a review block overlaps the ones on its side of the text,
because reservers on one side take the taller height and not the sum (section 2). The code shows the same
defect today without the host: an above review block and a lens on one line draw the lens row over the last
removed row, because both stand above the text and the rows of each are placed from the top of its own element
(found by reading `ReviewBlockGenerator` and `CodeLensGenerator`; unmeasured with the real classes). If the
measurement fails, the lens generator gives its row count to the presenter, which adds it to the spacer of the
line, and one owner reserves each side of every line either way.

In Avalonia the rows of both generators sit half a line gap from the text baseline, because they take the
spacer's baseline arithmetic of section 2 (by that arithmetic; unmeasured with the real classes).

### 5.3 Generators that reserve nothing

The inlay-hint, inline-value and inline-completion generators draw text runs in the line and reserve no
height. They are unaffected by the host.

## 6. Constraints on the review and drawn-surface work

The work that converts the diff, merge and review panels and the remaining drawn surfaces edits
`ReviewBlockGenerator`, `CodeLensGenerator` and the look defaults of the other generators. The rules protect a
public name, a key, a visible behavior or a document, and the advice keeps the internal pieces movable. A rule
that rests on a measured fact cites its section.

**Rules:**

1. **Keep `CodeLensGenerator` internal, and take its look members through `CodeLensPresentationOptions` on
   `CodeLensControllerFactory.Create`.** A public generator, style or lens list would have to survive the move
   to the host.
2. **Own each key on a public type that survives the move, never on a generator.** The tints of the diff stay
   with the public diff panel, as the lookless note's key rule has it. The keys of the lens look are owned by
   the public type that creates the generator, as that rule says for an internal control: the controller
   factory or its options record. `ReviewBlockGenerator` and `CodeLensGenerator` own no key, because the host
   replaces both generators and a key renamed after publication is a break, and a WPF key needs a public owner
   type in the binding assembly.
3. **Keep the content of an inline object non-focusable.** No button, text box or other focusable element goes
   into a review block or a lens row. A focusable element in an inline object loses its focus when the line
   scrolls away and lets `Tab` and `Ctrl+Z` reach the text area (section 2). Accept and reject stay in the
   margins until the host exists.
4. **Add no second element that reserves height on the same side of a line that a generator already reserves
   on.** Reservers on one side take the taller height, not the sum (section 2). The work adds no reserving
   generator and lets neither the lens nor the review block grow a row beside the other on one side of a line.
5. **Publish no line number as the anchor of a block or a lens.** A lens anchors at an offset, and the host
   anchors by offset (section 3.3).
6. **State neither "one block per line" nor "one lens row per line" as a contract** in a doc, a test name or a
   public comment. The host stacks several.
7. **Leave the names `InlineWidget...` free** for a type, a key or a namespace, and leave the namespace
   `Nickelony.CodeKit.Editor.InlineWidgets` free, so the build adds them with no rename.
8. **Turn no tint width, row padding or pixel height into a public member or a key.** A widget fills the
   view's width, and its height is a count of lines.

**Advice:**

1. **Build the rows of a block and of a lens row as plain elements in one panel, styled by one shared style,**
   as the rows of the sticky strip are, and create no templated control in the generator call, because a
   scroll path creates none (section 12 of the lookless note). The host adopts the panel as the widget's
   content unchanged. Rows, kind and lenses go into it as data, and events come out.
2. **State the height of a block or a row as a count of lines in one function** of the row count and the
   view's line height, so `Lines(n)` replaces it, and keep the zero-width element, its height and its baseline
   offset in one internal factory beside the generator.
3. **Read the place of a line that holds a block from the engine's height tree**
   (`GetVisualTopByDocumentLine`, the visual line's own height), not from the line height and a row count: an
   Avalonia line that held a spacer was taller than that sum (section 2).
4. **Keep `ReviewBlockGenerator` internal,** and keep both generators in shared source under `shared/`, so the
   move to the host is a change to shared source.
5. **Do not make a block or a lens a drawn surface** (a renderer, a margin or a layer painted in a render
   pass). Only an element in the visual line reserves height.
6. **Do not bind the content to the generator instance,** so a different parent can host it.

The text-run generators (inlay hints, inline values, inline completions) reserve no height and follow none of
these.

## 7. Tests and samples

- **The planner** has engine-free tests for the stacking, the order of equal orders by insertion, the drop of
  a collapsed line's slots, a slot above line 1 and a slot below the last line.
- **Each engine** has shared tests for the reserved height after a given line, above line 1 and below the last
  line; for a `Content` slot that grows; for the anchor kinds under the edits of section 2; for a fold that
  hides and restores a widget; for the extent before and after the build of a far slot; for the layer's
  position after a scroll; for the order of the layers against the sticky strip; and for focus kept across a
  scroll of 300 lines.
- **Input tests** drive `Tab`, `Enter`, an arrow, `Backspace`, `Ctrl+Z`, `Ctrl+A`, `Escape`, typed text and a
  pointer press on a dead area with the focus in a widget, and assert the document, the caret and the focus
  after each. The Avalonia suite adds the input-method request and the focus request of a text box.
- **A measurement gate** repeats the scroll-step measurement of section 4.4 with 500 slots of one line each,
  in a real window in each engine, so the decision of section 5.2 rests on a number.
- **The samples** show a widget with a text box and a button in each engine, in Light, Dark and high contrast,
  and a widget above line 1 and below the last line. A drive with a real press and a real wheel covers what
  the spikes could not.

## 8. Rejected alternatives

- **A popup over the text.** Rejected: a popup reserves no height, so it covers the lines below it instead of
  moving them, and it does not follow the text without a reposition on every scroll. Hover and completion are
  popups because they are transient, and a peek is part of the document's layout.
- **A control inside the visual line, the way the generators draw.** Rejected for widgets: the engine measures
  it with an infinite size, removes it and moves the focus away when the line scrolls out, and a second
  reserver on one side of the line does not add. It stays the right shape for a non-focusable row of text,
  which is why the generators stay until the host exists.
- **The adorner layer over the text view.** Rejected, and it is the strongest alternative on input: the text
  area's input never reaches it, so none of the guards of section 4.5 is needed, and `Tab` moved between the
  widget's controls (every engine, no guard). Two things decide against it. The wheel over a widget did not
  scroll the editor in Avalonia, so that engine needs a forwarder, and by construction the adorner layer draws
  over the sticky strip and the caret instead of between them. The resource and theme-scope result is weaker
  evidence: a widget in the Avalonia adorner layer did not see a resource set on the editor or a scope around
  it, and a logical parent for the content would probably fix that, which was not tried. A host with no
  adorner layer shows no widgets, and a re-parented editor needs its adorner moved. The layer in the text view
  costs one input swap and a few handlers per engine.
- **An adorner layer scoped to one editor.** A third option, unmeasured: the presenter wraps the editor in a
  decorator that owns an adorner layer of its own, clipped to the text view. It keeps the input isolation of
  the adorner layer, and its own layer fixes the z-order and the wheel path by construction. It changes the
  template and the layout of the editor, which a host restyles, and the build can take it if the guards of
  section 4.5 prove too costly to keep.
- **A separate panel beside the editor.** Rejected: it cannot move the editor's lines, so the text under a
  widget would stay under it. A split view that gives the widget a region of its own is a different feature
  and loses the relation to a line.
- **Filtering the text area's commands and keys.** Rejected in section 4.5: the filters need lists that follow
  the engines, and WPF needs both a command filter and a hand-made `Tab`.
- **Suspending the default input handler.** Rejected in section 4.5.
- **Storing a slot's height in pixels.** Rejected: the font changes, and a block of rows then changes height
  with no record of why. `Lines(n)` follows the font and `Content` follows the content.
- **One layer child per line instead of per slot.** Rejected: the widgets of a line stack and reorder, and a
  child for each slot lets each hold its own focus and state.
- **A widget that scrolls sideways with the text.** Not in the first version: the pinned widget needs no width
  per line, and the spike built only that policy. Review blocks and lens rows wait for it (section 5).
