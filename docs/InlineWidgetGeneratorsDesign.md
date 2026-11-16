# Inline widgets - generators rationale

This page holds sections 5 to 8 of the [inline widget design note](InlineWidgetDesign.md): the generators that
reserve height today, the constraints on the review and drawn-surface work, the tests and samples, and the
rejected alternatives.

## 5. The generators that reserve height today

Review blocks and lens rows stay generators until the host has a policy that scrolls a widget sideways with
the text. Both rows scroll with the text today, and the pinned widget of [host rationale, section
4.3](InlineWidgetHostDesign.md#43-hosting-the-control) would be a regression for them. The decision, the
measurement of 500 slots and the move are one piece of work, and until then the generators keep their place
and their reservation.

### 5.1 Review blocks

`ReviewBlockGenerator` builds a block of removed or added lines as a canvas of rows inside a visual line. It
tints the rows with the brushes of two theme keys, one for added lines and one for removed lines. It is the
case the host is for: lines the document does not hold, shown above or below a line, with the text, the caret
and the selection unable to see them.

The block moves onto the host as one slot per block, with `Lines(rows)`, once the host scrolls with the text.
The move gains:

- **Anchoring through edits.** The owner clears the blocks on every text change, because a block names a line
  number.
- **Several blocks on one line,** stacked by order, where `ReviewBlockGenerator` keeps the first and drops the
  rest.
- **A style** for the rows, in place of the fixed `4096` px tint width and the two theme keys.
- **Controls in a block.** An accept and a reject button can sit in the block. A focusable control in an
  inline object loses its focus on a scroll and lets the keys reach the text area, so the actions stay in
  margins until then.

Until the move, the block stays an inline-object generator whose rows are plain elements styled by one shared
style, as the rows of the sticky strip are (section 6).

### 5.2 Code lenses

`CodeLensGenerator` builds one row of text lenses above a declaration. It is internal (section 6), so the host
can take it over without a break. It joins the host as a slot of `Lines(scale)`. The scale is
`CodeLensPresentationOptions.FontScale`, and a row is as tall as the [code lens section of the editor language
features actions guide](EditorLanguageFeaturesActionsGuide.md#code-lenses) says.

The slot joins once the host scrolls with the text, and once the layer has been measured with one slot for
each declaration of a large file. That measurement is needed because the cost table of [host rationale,
section 4.4](InlineWidgetHostDesign.md#44-scrolling-and-the-scroll-bar) says nothing of 500 slots. A lens row
is also text with a click, with no focus to keep.

A lens above a line that also holds a peek or a review block overlaps the ones on its side of the text,
because reservers on one side take the taller height and not the sum ([inline widget design note, section
2](InlineWidgetDesign.md#2-what-the-engines-do)). The code shows the same defect today without the host. An
above review block and a lens on one line draw the lens row over the last removed row, because both stand
above the text and the rows of each are placed from the top of its own element. This was found by reading
`ReviewBlockGenerator` and `CodeLensGenerator`, and it is unmeasured with the real classes.

If the measurement fails, the lens generator gives its row count to the presenter. The presenter adds it to
the spacer of the line, and one owner reserves each side of every line either way.

In Avalonia the rows of both generators sit half a line gap from the text baseline, because they take the
spacer's baseline arithmetic of the [inline widget design note, section
2](InlineWidgetDesign.md#2-what-the-engines-do). That is true by that arithmetic, and it is unmeasured with
the real classes.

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
   with the public diff panel, as the [lookless controls design](LooklessControlsDesign.md) key rule has it.
   The keys of the lens look are owned by the public type that creates the generator, as that rule says for an
   internal control: the controller factory or its options record. `ReviewBlockGenerator` and
   `CodeLensGenerator` own no key, because the host replaces both generators, and a key renamed after
   publication is a break. A WPF key also needs a public owner type in the binding assembly.
3. **Keep the content of an inline object non-focusable.** No button, text box or other focusable element goes
   into a review block or a lens row. A focusable element in an inline object loses its focus when the line
   scrolls away, and it lets `Tab` and `Ctrl+Z` reach the text area ([inline widget design note, section
   2](InlineWidgetDesign.md#2-what-the-engines-do)). Accept and reject stay in the margins until the host
   exists.
4. **Add no second element that reserves height on the same side of a line that a generator already reserves
   on.** Reservers on one side take the taller height, not the sum ([inline widget design note, section
   2](InlineWidgetDesign.md#2-what-the-engines-do)). The work adds no reserving generator, and it lets neither
   the lens nor the review block grow a row beside the other on one side of a line.
5. **Publish no line number as the anchor of a block or a lens.** A lens anchors at an offset, and the host
   anchors by offset ([host rationale, section 3.3](InlineWidgetHostDesign.md#33-anchors-and-order)).
6. **State neither "one block per line" nor "one lens row per line" as a contract** in a doc, a test name or a
   public comment. The host stacks several.
7. **Leave the names `InlineWidget...` free** for a type, a key or a namespace, and leave the namespace
   `Nickelony.CodeKit.Editor.InlineWidgets` free, so the build adds them with no rename.
8. **Turn no tint width, row padding or pixel height into a public member or a key.** A widget fills the
   view's width, and its height is a count of lines.

**Advice:**

1. **Build the rows of a block and of a lens row as plain elements in one panel, styled by one shared style,**
   as the rows of the sticky strip are. Create no templated control in the generator call, because a scroll
   path creates none ([lookless controls records design, section
   12](LooklessControlsRecordsDesign.md#12-cost)). The host adopts the panel as the widget's content
   unchanged. Rows, kind and lenses go into it as data, and events come out.
2. **State the height of a block or a row as a count of lines in one function** of the row count and the
   view's line height, so `Lines(n)` replaces it. Keep the zero-width element, its height and its baseline
   offset in one internal factory beside the generator.
3. **Read the place of a line that holds a block from the engine's height tree**
   (`GetVisualTopByDocumentLine`, the visual line's own height), not from the line height and a row count. An
   Avalonia line that held a spacer was taller than that sum ([inline widget design note, section
   2](InlineWidgetDesign.md#2-what-the-engines-do)).
4. **Keep `ReviewBlockGenerator` internal,** and keep both generators in shared source under `shared/`, so the
   move to the host is a change to shared source.
5. **Do not make a block or a lens a drawn surface** (a renderer, a margin or a layer painted in a render
   pass). Only an element in the visual line reserves height.
6. **Do not bind the content to the generator instance,** so a different parent can host it.

The text-run generators (inlay hints, inline values, inline completions) reserve no height and follow none of
these.

## 7. Tests and samples

- **The planner needs engine-free tests** for the stacking, for equal orders taken in insertion order, for the
  drop of a collapsed line's slots, and for a slot above line 1 and a slot below the last line.
- **Each engine needs shared tests** for the reserved height after a given line, above line 1 and below the
  last line. It also needs tests for a `Content` slot that grows, for the anchor kinds under the edits of the
  [inline widget design note, section 2](InlineWidgetDesign.md#2-what-the-engines-do), for a fold that hides
  and restores a widget, and for the extent before and after the build of a far slot. The tests cover the
  layer's position after a scroll, the order of the layers against the sticky strip, and focus kept across a
  scroll of 300 lines.
- **Input tests** drive `Tab`, `Enter`, an arrow, `Backspace`, `Ctrl+Z`, `Ctrl+A`, `Escape`, typed text and a
  pointer press on a dead area, with the focus in a widget. They assert the document, the caret and the focus
  after each. The Avalonia suite adds the input-method request and the focus request of a text box.
- **A measurement gate** repeats the scroll-step measurement of [host rationale, section
  4.4](InlineWidgetHostDesign.md#44-scrolling-and-the-scroll-bar) with 500 slots of one line each, in a real
  window in each engine. The decision of section 5.2 then rests on a number.
- **The samples** need to show a widget with a text box and a button in each engine, in Light, Dark and high
  contrast, and a widget above line 1 and below the last line. A drive with a real press and a real wheel
  covers what the spikes could not.

## 8. Rejected alternatives

- **A popup over the text.** Rejected: a popup reserves no height, so it covers the lines below it instead of
  moving them. It also does not follow the text without a reposition on every scroll. Hover and completion are
  popups because they are transient, and a peek is part of the document's layout.
- **A control inside the visual line, the way the generators draw.** Rejected for widgets. The engine measures
  it with an infinite size, removes it, and moves the focus away when the line scrolls out. A second reserver
  on one side of the line does not add. It stays the right shape for a non-focusable row of text, which is why
  the generators stay until the host exists.
- **The adorner layer over the text view.** Rejected, and it is the strongest alternative on input. The text
  area's input never reaches it, so none of the guards of [host rationale, section
  4.5](InlineWidgetHostDesign.md#45-focus-and-input) is needed. `Tab` moved between the widget's controls in
  every engine, with no guard. Two things decide against it:
  - The wheel over a widget did not scroll the editor in Avalonia, so that engine needs a forwarder.
  - By construction, the adorner layer draws over the sticky strip and the caret instead of between them.

  The resource and theme-scope result is weaker evidence. A widget in the Avalonia adorner layer did not see a
  resource set on the editor or a scope around it. A logical parent for the content would probably fix that,
  but it was not tried. A host with no adorner layer shows no widgets, and a re-parented editor needs its
  adorner moved. The layer in the text view costs one input swap and a few handlers per engine.
- **An adorner layer scoped to one editor.** A third option, unmeasured: the presenter wraps the editor in a
  decorator that owns an adorner layer of its own, clipped to the text view. It keeps the input isolation of
  the adorner layer, and its own layer fixes the z-order and the wheel path by construction. It changes the
  template and the layout of the editor, which a host restyles. The build can take it if the guards of [host
  rationale, section 4.5](InlineWidgetHostDesign.md#45-focus-and-input) prove too costly to keep.
- **A separate panel beside the editor.** Rejected: it cannot move the editor's lines, so the text under a
  widget would stay under it. A split view that gives the widget a region of its own is a different feature,
  and it loses the relation to a line.
- **Filtering the text area's commands and keys.** Rejected in [host rationale, section
  4.5](InlineWidgetHostDesign.md#45-focus-and-input): the filters need lists that follow the engines, and WPF
  needs both a command filter and a hand-made `Tab`.
- **Suspending the default input handler.** Rejected in [host rationale, section
  4.5](InlineWidgetHostDesign.md#45-focus-and-input).
- **Storing a slot's height in pixels.** Rejected: the font changes, and a block of rows then changes height
  with no record of why. `Lines(n)` follows the font, and `Content` follows the content.
- **One layer child per line instead of per slot.** Rejected: the widgets of a line stack and reorder, and a
  child for each slot lets each hold its own focus and state.
- **A widget that scrolls sideways with the text.** Not in the first version: the pinned widget needs no width
  per line, and the spike built only that policy. Review blocks and lens rows wait for it (section 5).
