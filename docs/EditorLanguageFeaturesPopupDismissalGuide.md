# Language-features popup dismissal

This page of the [language-features guide](EditorLanguageFeaturesGuide.md) lists the events that close the
hover, the signature help, the completion popup and the code-action menu, and how each rule compares with Visual
Studio Code, whose editor (Monaco) the popups follow.

## Rules of Visual Studio Code

The rules come from the sources below, read on the main branch.

| Popup | What closes it | Source |
| --- | --- | --- |
| Hover | A press of a pointer button in the editor outside the hover. | [`contentHoverController.ts`](https://github.com/microsoft/vscode/blob/main/src/vs/editor/contrib/hover/browser/contentHoverController.ts), `_onEditorMouseDown` |
| Hover | A scroll that changes the top or the left offset. | `_onEditorScrollChanged` |
| Hover | Any key except a modifier, a chord that needs more keys, and the hover commands, so typing and the arrow keys close it. | `_onKeyDown` |
| Hover | The pointer leaving the editor, unless it enters the hover. `editor.hover.sticky` keeps the hover while the pointer is over it, and `editor.hover.hidingDelay` (300 ms by default) waits before the hover reacts to a pointer that left it. | `_onEditorMouseLeave`, `_shouldKeepCurrentHover`, [`contentHoverWidgetWrapper.ts`](https://github.com/microsoft/vscode/blob/main/src/vs/editor/contrib/hover/browser/contentHoverWidgetWrapper.ts) |
| Hover | A pointer that moves with a button down, as in a selection drag, hides it and suppresses new hovers until the release. | `_onEditorMouseMove` |
| Hover | A change of the model hides it; a change of its content only cancels the computation that is pending. Nothing reads the blur of the editor, because the hover needs the pointer over the editor. | `_hookListeners` |
| Signature help | The blur of the editor, a caret change whose source is the mouse, a change of the model, and Esc. A caret change by the keyboard or a change of the content asks for the signature again, and an empty answer closes it. | [`parameterHintsModel.ts`](https://github.com/microsoft/vscode/blob/main/src/vs/editor/contrib/parameterHints/browser/parameterHintsModel.ts), [`parameterHints.ts`](https://github.com/microsoft/vscode/blob/main/src/vs/editor/contrib/parameterHints/browser/parameterHints.ts) |
| Suggest widget | The blur of the editor, a change of the model, Esc, and any caret change that is not a keyboard move with an empty selection, so a click ends it. Typing refilters the list. | [`suggestModel.ts`](https://github.com/microsoft/vscode/blob/main/src/vs/editor/contrib/suggest/browser/suggestModel.ts), [`suggestController.ts`](https://github.com/microsoft/vscode/blob/main/src/vs/editor/contrib/suggest/browser/suggestController.ts) |
| Code actions | The action widget closes on Esc, on the blur of its list (after 75 ms, unless the focus moved to its own hover or submenu), and on a press outside it, which the context view reads. The light bulb follows the caret and hides when its line is removed. | [`actionWidget.ts`](https://github.com/microsoft/vscode/blob/main/src/vs/platform/actionWidget/browser/actionWidget.ts), [`contextview.ts`](https://github.com/microsoft/vscode/blob/main/src/vs/base/browser/ui/contextview/contextview.ts), [`lightBulbWidget.ts`](https://github.com/microsoft/vscode/blob/main/src/vs/editor/contrib/codeAction/browser/lightBulbWidget.ts) |

Only the hover reads a scroll. The signature help and the suggest widget are anchored to a position, so they move
with the text.

## Rules of the CodeKit popups

The bindings for WPF (AvalonEdit) and Avalonia (AvaloniaEdit) apply the same rules, and a test in each binding
raises each event.

| Event | Hover | Signature help | Completion | Code-action menu |
| --- | --- | --- | --- | --- |
| The pointer leaves | Closes at once; with `KeepOpenOverPopup`, closes after the grace of 300 ms unless the pointer is over the popup. | Not applicable. | Not applicable. | The menu stays. |
| A press of a pointer button in the text area, outside the popup | Closes. | Closes. | Closes. | The menu closes, because the engine's menu dismisses on an outside press. |
| A move of the caret | Closes. | The controller asks again, and closes the popup when the caret left the call. | Filters the list inside the range, and closes when the caret leaves it. | Closes when the set of actions changes. |
| A change of the text | Closes. | Asks again. | Filters the list. | Closes when the set of actions changes. |
| A scroll | Closes. | Moves with the text. | Moves with the line, and closes when the line leaves the view. | The menu stays. |
| The text area loses the keyboard focus | Closes. | Closes. | Closes after the pending input. | The menu closes. |
| The window deactivates or minimizes | Closes. | Closes. | Closes. | The menu closes. |
| Esc | Closes and handles the key. | Closes and handles the key. | Closes and handles the key. | The menu closes. |
| The text area replaces its document | Closes. | Closes. | Closes. | Closes when the set of actions changes. |

A press inside the popup closes nothing, so a link or a code-block selection in a hover, and an item of a completion
list, stay usable. The hover and the signature help take no keyboard focus: their popup refuses it, so a press on
a focusable link or code block of the content keeps the popup open, and that content works by pointer and not by
keyboard. While a pointer button is down, the hover asks for no hover and reports no target, so a drag
that selects text opens none, and an answer that arrives after the press is dropped. A pointer move that reports no
pressed button ends a press whose release another element took. A move of the caret drops a hover request in
flight, as a key cancels the hover in Visual Studio Code.

## Where CodeKit differs

- **The hover also closes on the blur of the editor and on the deactivation of its window.** The WPF popup is a
  topmost window of its own, so it would stay over another application.
- **The hover closes on any change of the text,** where Visual Studio Code only cancels the pending computation,
  because the text the hover describes moved.
- **The hover closes on a move of the caret,** where Visual Studio Code closes it on the key that moves it. A
  caret that moved before the show does not close the popup, so a host can show a hover for the caret position that
  a command set.
- **The hover is not sticky by default.** `HoverPresentationOptions.KeepOpenOverPopup` is `editor.hover.sticky`,
  and its default is `false`; the grace after the pointer left matches the default of `editor.hover.hidingDelay`.
- **The completion popup closes on any press in the text area,** where Visual Studio Code closes it on a caret change
  that the mouse causes. The two agree, because every press in the editor causes one.
- **A scroll closes the hover and leaves the signature help and the completion popup in place,** as in Visual
  Studio Code, where the first two are content widgets that follow their anchor.
