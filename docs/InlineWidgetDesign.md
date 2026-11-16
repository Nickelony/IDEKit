# Inline widgets - design rationale

An **inline widget** is a control that an editor places between two lines of its text: the peek of a
definition, a chat prompt, a rename box or the detail of an error, as the view zones of Visual Studio Code do.
This note decides how one engine-free model and one host per editor engine give any control that place in WPF
and in Avalonia. The model and the host do not exist in the repository yet, so this note describes what the
build adds. This page holds sections 1 and 2. The other two pages hold the rest:

- The [inline widget host rationale](InlineWidgetHostDesign.md) owns sections 3 and 4, the model of a slot and
  the engine host that reserves its height and hosts its widget.
- The [inline widget generators rationale](InlineWidgetGeneratorsDesign.md) owns sections 5 to 8, the
  generators that reserve height today, the constraints on the review and drawn-surface work, the tests and
  samples, and the rejected alternatives.

| Sections | Page |
| --- | --- |
| 1. Why, 2. What the engines do | This page |
| 3. The model, 4. The engine host | [Host rationale](InlineWidgetHostDesign.md) |
| 5. The generators that reserve height today, 6. Constraints on the review and drawn-surface work, 7. Tests and samples, 8. Rejected alternatives | [Generators rationale](InlineWidgetGeneratorsDesign.md) |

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
four of those properties, and a block or a lens row on the same line should stack with them.

The terms of this note are fixed here:

- **A widget** is the control. **A slot** is the space it reserves and the record that describes it.
- **A spacer** is the zero-width element in a visual line that reserves a slot's height.
- **The host** is the per-engine object that owns the spacers, the layer and the widgets of one editor.

## 2. What the engines do

These facts hold for the engine versions the repository pins. Each rule below rests on one of them. They come
from the engine sources and from a spike per engine. A spike is a throwaway project outside the repository.
Each spike reserved height with a spacer in three ways: a control inside the visual line, a control in a layer
of the text view, and a control in the adorner layer over the text view. It measured each way.

The WPF spike ran in a window of its own on a real desktop, and it sent keys only while its window was the
foreground window. A run that lost the foreground ended at once and was repeated. The Avalonia spike ran on
the headless platform with the Skia renderer and its input helpers, so no real input reached any window. The
outputs of the runs were kept.

A claim that rests on the engine source and no output says "by the source", and a claim that no run shows says
"unmeasured".

| Engine | Fact | The rule that rests on it |
| --- | --- | --- |
| Both | A visual line takes the height of its text line, and a zero-length inline object whose element is zero wide, `H + one line` tall and carries a baseline offset of `H + the text's baseline` makes the line `H` taller. The text sits on the baseline, so the space is above it. The line below moved by `H` plus one line height, exactly in WPF. A spacer at the start of line 1 pushed the text of line 1 down in every engine. A spacer on the empty last line reserved space below the text in WPF, and the last line in Avalonia is unmeasured. | A spacer reserves a slot ([host rationale, section 4.2](InlineWidgetHostDesign.md#42-reserving-the-height)). The host reads every position from the engine's height tree ([host rationale, section 4.3](InlineWidgetHostDesign.md#43-hosting-the-control)). |
| Avalonia | A line that held a spacer was 3.4 px taller than `H + one line` with a font that has a line gap. The text formatter adds the font's line gap to the height of an inline object and half of it to its baseline. `DefaultLineHeight` and `DefaultBaseline` already hold the gap, so the gap counts twice (by the source of the formatter's line metrics). Layout rounding then rounds the spacer's desired height up to whole pixels. With a line gap of 2.39 px the excess was 3.38 px. Subtracting the gap from the spacer's height and half of it from its baseline offset left 0.38 px. Turning layout rounding off on the spacer instead left 2.39 px, and both together left 0 px. A font with no line gap left 0.40 px, the rounding alone. | In Avalonia a spacer's height is `H + lh - g`, its baseline offset is `H + baseline - g/2`, and it opts out of layout rounding, where `g` is the line gap of the editor's typeface ([host rationale, section 4.2](InlineWidgetHostDesign.md#42-reserving-the-height)). |
| Both | Reservers on the same side of the text do not add. A 60 px spacer above the text and a one-row element above the text on one line gave the height of the taller. An element above the text and a spacer below it add: 60 px below plus one row above gave the sum, because a line takes its largest ascent and its largest descent. The second generator's element is constructed too, since the engine asks every generator at a zero-length element's offset. | One owner reserves each side of a line ([host rationale, section 4.2](InlineWidgetHostDesign.md#42-reserving-the-height)). |
| Both | The text view measures an inline object with an infinite size (by the source). | A widget cannot take its width from its spacer, so it sits in a layer that measures it at the view width ([host rationale, section 4.3](InlineWidgetHostDesign.md#43-hosting-the-control)). |
| Both | The scroll extent learns the height of a line when the line's visual line is built. A slot below the viewport added nothing to the extent until its line was built. Building it once (`GetOrConstructVisualLine`, 0.7 to 1.7 ms in the WPF runs) made the extent exact. | The host builds the visual line of a slot when the slot is added or resized ([host rationale, section 4.4](InlineWidgetHostDesign.md#44-scrolling-and-the-scroll-bar)). |
| Both | The visual line of an inline object that scrolls away is disposed, and the element leaves the tree. The engine then moves the keyboard focus to the text area (by the source). The focus did not return when the line scrolled back. A control in a layer kept its focus and its text through a redraw, an edit above it and a scroll of 300 lines. | A widget lives in a layer, never inside a visual line ([host rationale, section 4.3](InlineWidgetHostDesign.md#43-hosting-the-control)). |
| Both | A layer that the text view arranges is not arranged again when the rectangle is unchanged. With neither the scroll-offset hook nor the visual-lines hook, the widgets stayed where they were during a 10-line scroll (0 px of 164 in WPF, 0 px of 190 in Avalonia). Either hook alone was enough. With the hooks, the position error of the widgets was 0 px in WPF and at most 0.35 px (layout rounding) in Avalonia. | The host invalidates its layer when the visual lines change, and when the scroll offset changes ([host rationale, section 4.3](InlineWidgetHostDesign.md#43-hosting-the-control)). |
| Both | The text view arranges its layers after it has built its visual lines in the same layout pass (by the source). So a layer that reads `GetVisualTopByDocumentLine` there reads current values. | The layer positions its widgets from the height tree in its own arrange ([host rationale, section 4.3](InlineWidgetHostDesign.md#43-hosting-the-control)). |
| Both | A collapsed line has no height in the height tree: the top of the next line equals its own top. A widget on a collapsed line was hidden by that test, and it came back on unfolding with its state. | The host hides the widgets of a collapsed line from the height tree, and it knows nothing of folding ([host rationale, section 4.3](InlineWidgetHostDesign.md#43-hosting-the-control)). |
| Both | An anchor at the start of a line that moves after an insertion at its offset followed the text when Enter was pressed at column 0. An anchor at the end of a line that stays before an insertion stayed with its line for Enter and for typing at the end. An anchor that survives deletion moved to the next line when its own line was deleted, and a range deletion over it left it on the line at the join. | Slots anchor with engine text anchors of these two kinds ([host rationale, section 3.3](InlineWidgetHostDesign.md#33-anchors-and-order)). |
| WPF | An inline object adds a caret stop of its own. The caret needed one extra key press to cross a spacer at the start or at the end of a line. The element of AvaloniaEdit has the same shape (one visual column, no document length), and the Avalonia caret is unmeasured. | A spacer overrides its caret positioning, as `ReviewBlockGenerator` and `CodeLensGenerator` do ([host rationale, section 4.2](InlineWidgetHostDesign.md#42-reserving-the-height)). |
| WPF | With nothing guarding, `Tab` in a text box inserted one tab character into the document, and `Ctrl+Z` in a text box with no history of its own undid the document's last edit. Letters, `Enter`, the arrows, `Backspace`, `Delete` and `Ctrl+A` did nothing to the document. | The widget's chrome keeps the text area's input away while the focus is inside ([host rationale, section 4.5](InlineWidgetHostDesign.md#45-focus-and-input)). |
| WPF | The tab character reaches the document by two routes, and either one is enough: the command the text box runs from its own class binding, and the text area's key binding when the unhandled key bubbles up. A filter that answers `CanExecute` false for the commands the text area binds stopped `Ctrl+Z` and not `Tab` (the tab character was still inserted). A filter that marks keys handled stopped neither. The command filter with a handled `Tab` that moved the focus by hand stopped every probe. | A filter needs two mechanisms and a hand-made `Tab` ([host rationale, section 4.5](InlineWidgetHostDesign.md#45-focus-and-input)). |
| WPF | Replacing the text area's active input handler with an empty one while a widget held the focus stopped every probe in one step, with no hand-made `Tab`. With the chrome cycling its tab navigation, `Tab` and `Shift+Tab` moved between the widget's own controls. Without the cycle, `Tab` leaves the widget, because the text area sets its tab navigation to none (by the source). That variant was not kept in the final run, and it is unmeasured. | The chrome swaps the active input handler and cycles its tab navigation ([host rationale, section 4.5](InlineWidgetHostDesign.md#45-focus-and-input)). |
| WPF | The text area's input-method support acts only while the text area itself has the keyboard focus (by the source). `IsInputMethodSuspended` read `False` on a text box inside the layer. | The input method of a widget needs no guard in WPF ([host rationale, section 4.5](InlineWidgetHostDesign.md#45-focus-and-input)). |
| Avalonia | `TextEditor` forwards the focus of any bubbled `GotFocus` to its text area. `Focus()` of a text box inside the text view returned `False`, and the text area kept the focus. Marking the event handled at the widget's root made it return `True`. | The chrome handles `GotFocus` ([host rationale, section 4.5](InlineWidgetHostDesign.md#45-focus-and-input)). |
| Avalonia | The text area answers the input-method request that bubbles from a text box inside the text view with its own client, so composition would go to the editor. Handling the request at the widget's root gave the text box its own client. | The chrome handles the input-method request ([host rationale, section 4.5](InlineWidgetHostDesign.md#45-focus-and-input)). |
| Avalonia | A pointer press on a dead area of a widget moved the editor's caret and took the focus. A handled press at the widget's root alone kept both. `Down` in a text box moved the editor's caret, and the swap of the active input handler stopped it. Filtering the gestures of one binding list missed `Down`. `Tab` moved between the widget's own controls once the chrome cycled, with no guard. | The chrome handles pointer presses and swaps the active input handler. It does not filter gestures ([host rationale, section 4.5](InlineWidgetHostDesign.md#45-focus-and-input)). |
| WPF | A press raised as a routed event on a dead area did not move the caret or the focus in any variant, so that spike proved nothing about the press. | A real press is part of the sample drive ([generators rationale, section 7](InlineWidgetGeneratorsDesign.md#7-tests-and-samples)). |
| Avalonia | A control in the adorner layer over the text view did not see a resource set on the editor. Under a Dark `ThemeVariantScope` around the editor, it resolved Light. A layer child that `SetParent` gave the text view saw the resource and resolved Dark. Giving the adorner content a logical parent was not tried, and it is unmeasured. | The look of a widget follows its editor, so the layer sits in the text view ([generators rationale, section 8](InlineWidgetGeneratorsDesign.md#8-rejected-alternatives)). |
| Avalonia | The scroll wheel over a control in the adorner layer scrolled the editor by 0 px, against 150 px over the text and over a control in the text view. The WPF wheel is unmeasured. | The adorner layer is rejected, and [generators rationale, section 8](InlineWidgetGeneratorsDesign.md#8-rejected-alternatives) gives the reasons. |
| WPF | A control in the adorner layer found a resource set on the editor, and none of the input probes needed a guard there. `Tab` moved between the widget's own controls. | The adorner layer is rejected, and [generators rationale, section 8](InlineWidgetGeneratorsDesign.md#8-rejected-alternatives) gives the reasons. |
| Avalonia | `InsertLayer` places a new layer directly above the layer it names, below the layers inserted there before. With the sticky strip and the widget layer both inserted above the caret layer, the later one ended up lower. Inserting the widget layer above the text layer put it under the caret layer and under the strip in both orders. | [Host rationale, section 4.3](InlineWidgetHostDesign.md#43-hosting-the-control). The WPF `InsertLayer` has the same code (by the source) and is unmeasured. |
| Both | A scroll of one line, repeated over 300 lines, with 0, 5 and 50 widgets and with 50 widgets in 50 consecutive lines, changed the mean step time by no more than the noise between two runs ([host rationale, section 4.4](InlineWidgetHostDesign.md#44-scrolling-and-the-scroll-bar)). | The layer arranges its widgets on every pass without a cull ([host rationale, section 4.4](InlineWidgetHostDesign.md#44-scrolling-and-the-scroll-bar)). |
