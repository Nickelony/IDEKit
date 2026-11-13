# Inline widgets - design rationale

An **inline widget** is a control that an editor places between two lines of its text: the peek of a
definition, a chat prompt, a rename box or the detail of an error, as the view zones of Visual Studio Code do.
This note decides how one engine-free model and one host per editor engine give any control that place in WPF
and in Avalonia. It covers what the two engines allow, the model, the host, the generators that reserve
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
- **One owner of a line's reserved height.** Two things that reserve height on one line do not add up (section
  2), so the host is the only reserver of a line once a widget can sit there.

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
own on a real desktop and sent keys only while its window was the foreground window. The Avalonia spike ran on
the headless platform with the Skia renderer and its input helpers, so no real input reached any window.

| Engine | Fact | The rule that rests on it |
| --- | --- | --- |
| Both | A visual line takes the height of its text line, and a zero-length inline object whose element is zero wide, `H + one line` tall and carries a baseline offset of `H + the text's baseline` makes the line `H` taller. The text sits on the baseline, so the space is above it. The line below moved by `H` plus one line height, exactly in WPF. In Avalonia a line that held a spacer was 3.4 px taller than that sum with the default font, and the cause was not identified. A spacer at the start of line 1 pushed the text of line 1 down in both engines, and a spacer on the empty last line reserved space below the text in WPF. | A spacer reserves a slot (section 4.2). Nothing predicts a line's height from the slot, so the host reads every position from the engine's height tree (section 4.3). |
| Both | Two inline objects of different generators at one offset are both constructed, and their heights do not add: a 60 px spacer and a one-row element on one line gave the height of the taller. | One owner reserves the height of a line (section 4.2). |
| Both | The text view measures an inline object with an infinite size. | A widget cannot take its width from its spacer, so it sits in a layer that measures it at the view width (section 4.3). |
| Both | The scroll extent learns the height of a line when the line's visual line is built. A slot below the viewport added nothing to the extent until its line was built, and building it once (`GetOrConstructVisualLine`, about 0.5 to 1.3 ms in WPF) made the extent exact. | The host builds the visual line of a slot when the slot is added or resized (section 4.4). |
| Both | The visual line of an inline object that scrolls away is disposed and the element leaves the tree. The engine then moves the keyboard focus to the text area, and the focus did not return when the line scrolled back. A control in a layer kept its focus and its text through a redraw, an edit above it and a scroll of 300 lines. | A widget lives in a layer, never inside a visual line (section 4.3). |
| Both | A layer that the text view arranges is not arranged again when the scroll offset changes, because its rectangle is unchanged, so its children stayed 164 px behind a 10-line scroll until the layer invalidated itself on the scroll event. With that hook and the arrange order below, the position error was 0 px in WPF and at most 0.35 px (layout rounding) in Avalonia. | The host invalidates its layer when the scroll offset or the visual lines change (section 4.3). |
| Both | The text view arranges its layers after it has built its visual lines in the same layout pass, so a layer that reads `GetVisualTopByDocumentLine` there reads current values. | The layer positions its widgets from the height tree in its own arrange (section 4.3). |
| Both | A collapsed line has no height in the height tree: the top of the next line equals its own top. | The host hides the widgets of a collapsed line from the height tree and knows nothing of folding (section 4.3). |
| Both | An anchor at the start of a line that moves after an insertion at its offset followed the text when Enter was pressed at column 0. An anchor at the end of a line that stays before an insertion stayed with its line for Enter and for typing at the end. An anchor that survives deletion moved to the next line when its own line was deleted, and a range deletion over it left it on the line at the join. | Slots anchor with engine text anchors of these two kinds (section 3.3). |
| WPF | An inline object adds a caret stop of its own: the caret needed one extra key press to cross a spacer at the start or at the end of a line. The element of AvaloniaEdit has the same shape (one visual column, no document length). | A spacer overrides its caret positioning, as `ReviewBlockGenerator` and `CodeLensGenerator` do (section 4.2). |
| WPF | Commands and keys of a control inside the text view reach the text area. With nothing guarding, `Tab` in a text box inserted one tab character into the document, and `Ctrl+Z` in a text box with no history of its own undid the document's last edit. Letters, `Enter`, the arrows, `Backspace`, `Delete` and `Ctrl+A` did nothing to the document. | The widget's chrome keeps the text area's input away while the focus is inside (section 4.5). |
| WPF | The tab character reaches the document by two routes, and either one is enough: the command the text box runs from its own class binding, and the text area's key binding when the unhandled key bubbles up. A filter that answers `CanExecute` false for the commands the text area binds stopped `Ctrl+Z` and not `Tab`, a filter that marks keys handled stopped neither, and a command filter with a handled `Tab` stopped every probe. | Filtering needs two mechanisms and a hand-made `Tab` (section 4.5). |
| WPF | Suspending the text area's active input handler while a widget held the focus stopped every case above in one step, and `Tab` then moved on by the platform's navigation: to the next control of the widget when the chrome cycles its tab navigation, to the text area when it does not. | The chrome swaps the active input handler (section 4.5). |
| WPF | The text area's input-method support acts only while the text area itself has the keyboard focus, and `IsInputMethodSuspended` read `False` on a text box inside the layer. | The input method of a widget needs no guard in WPF (section 4.5). |
| Avalonia | `TextEditor` forwards the focus of any bubbled `GotFocus` to its text area: `Focus()` of a text box inside the text view returned `False` and the text area kept the focus. Marking the event handled at the widget's root fixed it. | The chrome handles `GotFocus` (section 4.5). |
| Avalonia | The text area answers the input-method request that bubbles from a text box inside the text view with its own client, so composition would go to the editor. Handling the request at the widget's root gave the text box its own client. | The chrome handles the input-method request (section 4.5). |
| Avalonia | A pointer press on a dead area of a widget moved the editor's caret and took the focus. With the swap of the active input handler and a handled press at the root, the caret and the focus stayed. `Down` in a text box moved the editor's caret too, and the swap stopped it. The key bindings of the text area are split over several handlers, and filtering the gestures of one binding list missed `Down`. | The chrome handles pointer presses and swaps the active input handler; it does not filter gestures (section 4.5). |
| WPF | A press raised as a routed event on a dead area did not move the caret or the focus in any variant, so that spike proved nothing about the press. | The press handler is the same in both engines and is tested with a real press in the samples (section 7). |
| Avalonia | A control in the adorner layer over the text view did not see a resource set on the editor, and under a Dark `ThemeVariantScope` around the editor it resolved Light. A layer child that `SetParent` gave the text view saw the resource and resolved Dark. | The look of a widget follows its editor, so the layer sits in the text view (section 4.6, section 8). |
| Avalonia | The scroll wheel over a control in the adorner layer scrolled the editor by 0 px, against 150 px over the text and over a control in the text view. | Section 8. |
| WPF | A control in the adorner layer found a resource set on the editor, and no routed command or key reached the text area. | Section 8. |
| Both | A scroll of one line, repeated over 300 lines, with 0, 5 and 50 widgets and with 50 widgets in a 60-line stretch, cost below one millisecond more than with none (section 4.4). | The layer arranges its widgets on every pass without a cull (section 4.4). |

## 3. The model

The model sits in `Nickelony.CodeKit.Editor`, slice `InlineWidgets`, and names no engine type, so a controller
that decides where a widget goes compiles once and a test needs no window.

### 3.1 The types

| Type | Role |
| --- | --- |
| `InlineWidgetSlot` | The description of one widget's place: its key, its `InlineWidgetAnchor`, its `InlineWidgetHeight` and its order. The key is an opaque string a host chooses and uses to find, replace or remove the slot. |
| `InlineWidgetAnchor` | A document offset and an `InlineWidgetPlacement`. The offset names the line, and the engine turns the pair into a text anchor (section 3.3). |
| `InlineWidgetPlacement` | `Above` or `Below` the line the anchor lies on. A slot above line 1 and a slot below the last line are ordinary slots. |
| `InlineWidgetHeight` | How tall the slot is: `Pixels(n)`, `Lines(n)` or `Content(minimum, maximum)` (section 3.2). |
| `InlineWidgetPlanner`, `InlineWidgetPlan` | The engine-free arithmetic: from the slots, their lines and a collapsed-line predicate, one plan that lists for each line its stack above and its stack below, in order, with the reserved heights (section 3.4). |

### 3.2 Heights

A slot's height is a policy and never a stored pixel count, so a change of the editor's font changes it:

- **`Pixels(n)`** is a fixed height, for a widget that has one, such as a peek frame that the user resizes by
  hand.
- **`Lines(n)`** is `n` times the text view's default line height. Review blocks and lens rows use it, because
  their content is text rows of the editor's own font.
- **`Content(minimum, maximum)`** is the content's desired height measured at the view's width with no height
  limit, then clamped. The layer measures the content, and a change of its desired height invalidates the
  slot's spacers (section 4.2). A widget that grew from 40 to 90 px moved the next line down by 50 px in the
  spike, in both engines.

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

`InlineWidgetPlanner` is a pure function from the slots to a plan, so the stacking, the ordering and the
reserved height of a line have engine-free tests, and the engine layer holds only calls. The plan lists the
lines that hold slots, the total above and below for each, and the entries in stacking order. The host
recomputes it when a slot is added, removed, resized or moved to another line by an edit, and when a fold
changes.

## 4. The engine host

### 4.1 Packages and names

The host is `InlineWidgetPresenter` in `Nickelony.CodeKit.Editor.Wpf` and `Nickelony.CodeKit.Editor.Avalonia`,
from one shared source under `shared/Editor/InlineWidgets/` with an `#if AVALONIAEDIT` header, as the [editor
sharing guide](EditorSharingGuide.md) says. The presenter role is the vocabulary's: it maps neutral state onto
toolkit surfaces and owns their lifetime. The container of a widget is `InlineWidgetChrome`, a lookless
`ContentControl`; the name avoids `Frame`, which the vocabulary gives to the render frame of the minimap. The
names are proposals until the build adds the vocabulary rows.

```csharp
var host = new InlineWidgetPresenter(editor);
var anchor = new InlineWidgetAnchor(offset, InlineWidgetPlacement.Below);
InlineWidgetHandle peek = host.Add(
    new InlineWidgetSlot("peek", anchor, InlineWidgetHeight.Pixels(220)),
    content: peekViewModel);   // a control is shown as it is; any other object goes through a data template
peek.Remove();
host.FocusText();
```

A `Control` content is shown as it is, and any other object is shown through the content template of the
chrome or a data template, which is what a `ContentControl` does in both engines, so an engine-free controller
can hand over a view model and a binding supplies the template.

### 4.2 Reserving the height

One generator of the presenter makes the spacers, and the presenter is the only reserver of height on a line
that holds a slot.

- **An `Above` spacer stands at the start offset of the visual line and a `Below` spacer at the end offset of
  its last document line.** The first sits in the first text line and the second in the last, so a wrapped
  line keeps its text together between them. A line with no text has one offset, and then one spacer carries
  both heights.
- **A spacer is a zero-width element whose measure returns the line's reserved height.** It reads the plan on
  each measure, so a slot that changes size invalidates its spacers and the engine disposes and rebuilds the
  visual line in the same pass.
- **A spacer overrides its caret positioning** so a key press crosses it at no cost. The existing generators
  have the override, and a base class can carry it for them and for the presenter.
- **The element generator is not the place of the widget.** It reserves and nothing else, so it builds and
  discards at the engine's rate and holds no control that has state.

### 4.3 Hosting the control

The widgets are children of one layer of the text view, inserted above the caret layer.

- **The layer measures each widget at the view's width** and with the slot's height, or with no height limit
  for a `Content` slot, and reports a changed desired height to the plan.
- **The layer arranges each widget from the height tree**: the top of an `Above` stack is the top of the line,
  and the top of a `Below` stack is the top of the next line minus the stack, or the document height for the
  last line. Those two reads do not depend on the engine's line metrics, which is why a 3.4 px surprise in
  Avalonia moved nothing.
- **A line is collapsed when the top of the next line equals its own.** The presenter hides the widgets of a
  collapsed line (visibility, not removal, so their state survives an unfold) and arranges none of them.
- **The layer invalidates its measure and arrange when the visual lines or the scroll offset change.** Without
  the scroll hook the widgets stay behind the text.
- **In Avalonia the presenter gives the layer the text view as its logical parent** (`SetParent`), as the
  [lookless note](LooklessControlsDesign.md) says, so the layer takes its template and follows a variant
  switch.
- **A widget that no visual line shows keeps living.** Its position is computed from the height tree, so a
  widget above the viewport is arranged above the clip, holds its focus and its text, and costs one arrange
  per pass.

The widget is pinned horizontally at the view's left edge and as wide as the view. A widget that scrolls with
a long line sideways is a different policy and needs a measure of its own; the spike did not build it.

### 4.4 Scrolling and the scroll bar

The scroll bar counts a slot once the slot's line has been built, so the presenter builds it when the slot is
added, resized or moved. A slot far from the viewport, or moved there by an edit, otherwise makes the thumb
jump when the user scrolls to it. The AvaloniaEdit option `AllowScrollBelowDocument` adds a viewport of scroll
space below the text, and the measurements ran with it off.

The cost was measured as the mean time of one scroll step over a document of 3,000 lines, 40 lines in the
viewport, with 0, 5 and 50 widgets spread over the 300 lines that the run scrolls through, and with 50 widgets
of 20 px each in 50 consecutive lines. Each widget was a panel with a text block, a text box and a button.

| Engine and measure | Host | 0 | 5 | 50 | 50 dense |
| --- | --- | --- | --- | --- | --- |
| WPF, scroll step to idle, ms | Control in the visual line | 0.40 | 0.39 | 0.37 | 0.46 |
| | Layer of the text view | 0.33 | 0.37 | 0.42 | 0.44 |
| | Adorner layer | 0.63 | 0.61 | 0.77 | 0.77 |
| Avalonia, layout plus Skia software render, ms | Control in the visual line | 5.20 | 5.13 | 5.54 | 6.06 |
| | Layer of the text view | 5.03 | 4.98 | 5.18 | 5.52 |
| | Adorner layer | 5.53 | 5.68 | 6.01 | 6.51 |

The 95th percentile stayed below 1.4 ms in WPF and below 15 ms in Avalonia, where the headless platform adds
jitter. The worst single step was 21 ms in WPF and 43 ms in Avalonia, in isolated steps. A step of three lines
gave the same figures. The Avalonia figures include a software render and no GPU, and the WPF figures stop
where the render thread starts. The numbers say that 50 widgets are free next to the 16.7 ms budget; they say
nothing of 500, which decides whether code lenses can sit on the layer (section 5.2).

### 4.5 Focus and input

Keyboard focus in a widget works in both engines once the editor stops answering for it, so a small amount of
behavior lives in `InlineWidgetChrome`.

| Engine | The chrome does | Because |
| --- | --- | --- |
| Both | Swaps `TextArea.ActiveInputHandler` for an empty handler while the focus is inside any widget, and restores the handler it replaced when the focus leaves. | Every key binding, command binding and mouse selection handler of the text area is one handler's set, so one swap removes all of them with no list to keep. |
| Both | Handles `Escape` by returning the focus to the text area and marking the key handled. | A widget must be left by the keyboard, and `FocusText()` is the same call for a host. |
| Both | Sets the chrome's tab navigation to cycle. | `Tab` then moves between the widget's own controls instead of leaving for the text area. Measured in both engines with the swap. |
| Both | Handles a pointer press that no control of the widget handled and puts the focus on the chrome. | Otherwise the text area takes the focus and the caret (measured in Avalonia). |
| Avalonia | Marks `GotFocus` handled. | `TextEditor` redirects it to the text area (section 2). |
| Avalonia | Marks the input-method request handled. | The text area would hand the editor's client to the widget's text box (section 2). |

WPF needs no input-method handling (section 2).

The swap has one consequence a host must know: setting `ActiveInputHandler` ends the stacked handlers of the
text area, so a linked-editing or snippet session ends when the focus enters a widget, and the stacked
handlers do not come back when the focus returns. A widget that must keep such a session alive is outside the
scope of this host.

The alternatives were measured in WPF. A command filter plus a handled `Tab` passed every probe, and it needs
two mechanisms, a hand-made `Tab` and a command list that follows the text area's bindings. A key filter alone
stopped neither `Tab` nor `Ctrl+Z`. In Avalonia a key filter that marks navigation keys and chords handled
passed the probes, and it swallows the chords that the window binds; a filter over the text area's gestures
missed `Down`. The swap is the smallest mechanism that passed every probe in both engines, and one rule is
easier to keep in step with the engines than a filter for each.

The scroll wheel needs nothing in Avalonia: it bubbles from a widget through the text view to the editor's
scroll viewer (150 px over a widget and over the text), and a widget with a scroller of its own handles it
first.

### 4.6 Look

`InlineWidgetChrome` is lookless as the [lookless note](LooklessControlsDesign.md) decides: a `ContentControl`
whose default theme gives the background, border and padding from keys of `InlineWidgetResourceKeys`, with a
content part named `PART_Content` and the state of the focus as a trigger in WPF and the pseudo-class
`:focus-within` in Avalonia. The content is the host's: a lookless view that follows a variant by its own
template. The chrome adds no look to it.

## 5. The generators that reserve height today

### 5.1 Review blocks

`ReviewBlockGenerator` builds a block of removed or added lines as a canvas of rows inside a visual line,
tinted with the colors of a theme record. It is the case the host is for: lines the document does not hold,
shown above or below a line, with the text, the caret and the selection unable to see them.

The block moves onto the host as one slot per block, with `Lines(rows)` and a lookless content control that
holds the rows and takes the added or removed kind as a state. The move gains:

- **Anchoring through edits.** The owner clears the blocks on every text change, because a block names a line
  number.
- **Several blocks on one line,** stacked by order, where `ReviewBlockGenerator` keeps the first and drops the
  rest.
- **A template and keys** for the rows, in place of a fixed `4096` px tint width and a theme record.
- **Controls in a block.** An accept and a reject button can sit in the block. A focusable control in an
  inline object loses its focus on a scroll and lets the keys reach the text area, so the actions stay in
  margins until then.

The block waits for the host. Until then it stays an inline-object generator, and the rules of section 6 keep
its content a control that the host can adopt unchanged.

### 5.2 Code lenses

`CodeLensGenerator` builds one row of text lenses above a declaration. It stays a generator when the host
first ships and joins the host as a slot of `Lines(1)` when the host's layer proves it can carry one slot per
declaration of a large file: the cost table says that 50 widgets are free and does not say that 500 are, and a
lens row is text with a click, with no focus to keep.

It cannot stay a generator for good, because of the second row of section 2: a lens above a line that also
holds a peek or a review block would overlap it, as the two reservations take the taller height and not the
sum. That was measured with a test generator beside the spacer, not with the two classes, and the same
mechanism applies to a lens and a review block on one changed line. If the measurement of section 7 fails, the
lens generator gives its row count to the presenter, which adds it to the spacer of the line, and one owner
reserves each line either way.

### 5.3 Generators that reserve nothing

The inlay-hint, inline-value and inline-completion generators draw text runs in the line and reserve no
height. They are unaffected by the host.

## 6. Constraints on the review and drawn-surface work

The work that converts the diff, merge and review panels and the remaining drawn surfaces edits
`ReviewBlockGenerator`, `CodeLensGenerator` and the look defaults of the other generators. These rules keep
the host buildable without a second rewrite. A rule that rests on a measured fact cites its section.

**Do:**

1. **Build the content of a review block and of a lens row as a control of its own**, apart from the
   generator: rows, kind and lenses go in as data, events come out. The generator creates the control and
   places it in the element it reserves. A control that is made lookless (a template, keys, states) moves to
   the host unchanged, so the move changes the host and not the control.
2. **Keep the content of an inline object non-focusable.** No button, text box or other focusable element goes
   into a review block or a lens row. A focusable element in an inline object loses its focus when the line
   scrolls away, and lets `Tab` and `Ctrl+Z` reach the text area (section 2). Accept and reject stay in the
   margins until the host exists.
3. **Own each key on a type that survives the move, and let the content control read it.** The tints of the
   diff stay with the public diff panel, as the lookless note's key rule has it. The keys of the lens look
   belong to a public type of the lens row, not to `CodeLensGenerator`. `ReviewBlockGenerator` and
   `CodeLensGenerator` own no key, because the host replaces both generators and a key renamed after
   publication is a break.
4. **State the height of a block or a row as a count of lines in one function** of the content's row count and
   the view's line height, so `Lines(n)` replaces it. Keep the zero-width element, its height and its baseline
   offset in one internal factory beside the generator.
5. **Read the place of a line that holds a block from the engine's height tree**
   (`GetVisualTopByDocumentLine`, the visual line's own height). Do not compute it from the line height and a
   row count: an Avalonia line that held a spacer was 3.4 px taller than that sum (section 2).
6. **Keep `ReviewBlockGenerator` internal** and keep both generators in shared source under `shared/`, so the
   move to the host is a change to shared source.

**Do not:**

1. **Do not add a second element that reserves height to a line that a generator already reserves on.** Two
   reserving elements on one line take the taller height, not the sum (section 2). The work adds no reserving
   generator and lets neither the lens nor the review block grow a row on one line.
2. **Do not widen the public surface of `CodeLensGenerator`** with a member that describes reservation or
   place (a height, a placement, an order, a row size), or with a look property beyond the ones it has. Its
   surface is a promise that the host cannot keep once the lens is a slot.
3. **Do not publish a line number as the anchor of a block or a lens.** `ReviewBlock` names a line number and
   stays internal, and a lens anchors at an offset. The host anchors by offset (section 3.3).
4. **Do not make a block or a lens a drawn surface** (a renderer, a margin or a layer painted in a render
   pass). Only an element in the visual line reserves height, so the drawn-surface rules of the lookless note
   do not apply to a row that takes space.
5. **Do not turn a tint width, a row padding or a pixel height into a public member or a key.** A widget fills
   the view's width, and its height is a count of lines.
6. **Do not state "one block per line" or "one lens row per line" as a contract** in a doc, a test name or a
   public comment. The host stacks several.
7. **Do not bind the content to the generator instance.** A different parent has to be able to host it.
8. **Do not use the names `InlineWidget...` for a type, a key or a namespace**, and leave the namespace
   `Nickelony.CodeKit.Editor.InlineWidgets` free, so the build adds them with no rename.

The text-run generators (inlay hints, inline values, inline completions) reserve no height and follow none of
these rules.

## 7. Tests and samples

- **The planner** has engine-free tests for the stacking, the order of equal orders by insertion, the drop of
  a collapsed line's slots, a slot above line 1 and a slot below the last line.
- **Each engine** has shared tests for the reserved height after a given line, above line 1 and below the last
  line; for a `Content` slot that grows; for the anchor kinds under the edits of section 2; for a fold that
  hides and restores a widget; for the extent before and after the build of a far slot; for the layer's
  position after a scroll; and for focus kept across a scroll of 300 lines.
- **Input tests** drive `Tab`, `Enter`, an arrow, `Backspace`, `Ctrl+Z`, `Ctrl+A`, `Escape`, typed text and a
  pointer press on a dead area with the focus in a widget, and assert the document, the caret and the focus
  after each. The Avalonia suite adds the input-method request and the focus request of a text box.
- **A measurement gate** repeats the scroll-step measurement of section 4.4 with 500 slots of one line each,
  so the decision of section 5.2 rests on a number.
- **The samples** show a widget with a text box and a button in each engine, in Light, Dark and high contrast,
  and a widget above line 1 and below the last line. A drive with a real press covers what the WPF spike could
  not.

## 8. Rejected alternatives

- **A popup over the text.** Rejected: a popup reserves no height, so it covers the lines below it instead of
  moving them, and it does not follow the text without a reposition on every scroll. Hover and completion are
  popups because they are transient, and a peek is part of the document's layout.
- **A control inside the visual line, the way the generators draw.** Rejected for widgets: the engine measures
  it with an infinite size, removes it and moves the focus away when the line scrolls out, and a second
  reserver on the line does not add. It stays the right shape for a non-focusable row of text, which is why
  the generators stay until the host exists.
- **The adorner layer over the text view.** Rejected, and it is the strongest alternative: the text area's
  input never reaches it, so none of the guards of section 4.5 is needed (every probe passed with no guard in
  both engines). Against it, in Avalonia a widget did not see a resource set on the editor and did not follow
  a theme scope around it, which breaks the lookless note's rule that a host overrides a key where it likes.
  The wheel over a widget did not scroll the editor in Avalonia, so that engine needs a forwarder. By
  construction, a host with no adorner layer shows no widgets, a re-parented editor needs its adorner moved,
  and the adorner layer draws over the sticky strip and the caret instead of between them. The layer in the
  text view costs one input swap and a few handlers per engine.
- **A separate panel beside the editor.** Rejected: it cannot move the editor's lines, so the text under a
  widget would stay under it. A split view that gives the widget a region of its own is a different feature
  and loses the relation to a line.
- **Filtering the text area's commands and keys.** Rejected in section 4.5: the filters need lists that follow
  the engines, and WPF needs both a command filter and a key filter.
- **Storing a slot's height in pixels.** Rejected: the font changes, and a block of rows then changes height
  with no record of why. `Lines(n)` follows the font and `Content` follows the content.
- **One layer child per line instead of per slot.** Rejected: the widgets of a line stack and reorder, and a
  child for each slot lets each hold its own focus and state.
- **A widget that scrolls sideways with the text.** Not in the first version: the pinned widget needs no width
  per line, and the spike built only that policy.
