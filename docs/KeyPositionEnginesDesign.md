# Key positions - engines, adoption, tests and alternatives

This page continues [Key positions - design rationale](KeyPositionDesign.md) and owns how each editor engine
supplies a key position, how a host with per-layout sets adopts positions, how the tests simulate layouts, and
which alternatives the design rejected.

## 3. The engines

An adapter turns an event into a key press and supplies a layout source. Neither engine can name the key a
layout gives to a place the user has not pressed, which each engine solves in its own way.

### 3.1 Avalonia

- **The position is `KeyEventArgs.PhysicalKey`**, which follows the W3C codes and does not depend on the
  layout.
- **A table maps the physical key to a `KeyCode`.** It maps `A` to `Z`, `Digit0` to `Digit9`, `Minus`,
  `Equal`, `BracketLeft`, `BracketRight`, `Backslash`, `Semicolon`, `Quote`, `Backquote`, `Comma`, `Period`,
  `Slash` and `IntlBackslash`.
- **Some physical keys name no place.** `PhysicalKey.None`, which a platform that cannot tell reports, gives
  no position, and so do `IntlRo` and `IntlYen`, which are no key of the position set.
- **The character is `KeyEventArgs.Key`**, the reading of a character stroke. An IME event has no `Key` that
  a `KeyCode` names, so its press keeps the position alone, and a dead-character event that a platform could
  raise is read the same way.
- **The layout source depends on the platform.** Avalonia has no call that lists a layout.
- **On Windows the source asks the operating system.** Avalonia has no `KeyInterop` and no
  `InputLanguageManager`, so a table of virtual keys to `KeyCode` lives in `shared/KeyBindings/` beside the
  key table, and the same source file builds a layout in every adapter.
- **The Avalonia source finds a change by the handle.** It compares the handle of the layout of the UI thread
  on each read of `Current` and on each key press of the scope that it observes.
- **On macOS and Linux the source learns the layout from presses.** It records the pair of position and key
  from each press it converts, and the label of a punctuation key from the `KeySymbol` of an unmodified press.
- **A place it has not seen answers `null`.** The answer is never the US key, so the conflict check treats the
  place as positional and the display shows the canonical text.
- **A contradiction means the layout changed.** A pair that contradicts a stored pair means the layout
  changed, so the source drops every stored pair and keeps the new one. It swaps an immutable `KeyLayout` on
  each learned pair and raises `Changed` only on a contradiction, so a press does not rebuild the menus.
- **A learned label waits for the next rebuild.** A label learned from a press reaches a menu at its next
  rebuild. The rule that only an unmodified press teaches a pair follows the Avalonia sources of the backends
  and has not been run on macOS or Linux.
- **The conflict check is partial there until the keys were pressed**, and the dispatch rule keeps the
  behavior deterministic. `Validate` answers with the places pressed in the session, and the key binding
  editor says so beside a warning that rests on a partial layout.

### 3.2 WPF

WPF reports the virtual key and no scan code, so the adapter derives the position under the layout that
produced the key:

1. The scan code comes from `ComponentDispatcher.CurrentKeyboardMessage`: bits 16 to 23 of its `lParam`, and
   bit 24 for the extended flag. The message is current on the routed `KeyDown` path.
   - The reader trusts the message when it is a key message (`WM_KEYDOWN`, `WM_KEYUP`, `WM_SYSKEYDOWN` or
     `WM_SYSKEYUP`) whose `wParam` is the virtual key of the event, or `VK_PROCESSKEY` (`0xE5`) for a key that
     an IME took.
   - For an event that code synthesized, the property is zeroed or holds the message of an earlier key, and
     the reader falls back to step 2.
2. The fallback is `MapVirtualKeyEx` with `MAPVK_VK_TO_VSC_EX` and the layout handle of the thread, applied to
   `KeyInterop.VirtualKeyFromKey` of the event key. A key pressed while a dead-key accent is pending gives its
   `DeadCharProcessedKey`, and an IME event gives its `ImeProcessedKey`, which is the key of the press for the
   same call.
3. A scan code with the extended prefix gives no position, because no key of the position set is extended.
4. A table maps the scan code to the position, over the set 1 codes:

| Scan code | Position |
| --- | --- |
| `0x02` to `0x0B` | The main-row digits, `D1` to `D9` and then `D0`. |
| `0x0C` and `0x0D` | `Minus` and `Equals`. |
| `0x10` to `0x19` | The letters `Q` to `P`. |
| `0x1A` and `0x1B` | `LeftBracket` and `RightBracket`. |
| `0x1E` to `0x26` | The letters `A` to `L`. |
| `0x27`, `0x28` and `0x29` | `Semicolon`, `Apostrophe` and `Grave`. |
| `0x2B` | `Backslash`. |
| `0x2C` to `0x32` | The letters `Z` to `M`. |
| `0x33` to `0x35` | `Comma`, `Period` and `Slash`. |
| `0x56` | `IntlBackslash`. |
| `0x73` and `0x7D` | No position. |

- **The layout handle is that of the UI thread.** The adapter reads the handle with `GetKeyboardLayout` and
  the id of the UI thread, captured when the source is created on that thread, because the service validates
  on pool threads where `GetKeyboardLayout(0)` would answer the layout of the wrong thread.
- **The source maps back to a key.** The scan code of a position goes through `MAPVK_VSC_TO_VK_EX` to the key,
  and the key goes through the shared table to its `KeyCode`. Tomb Editor's detector reads the same table with
  `MAPVK_VSC_TO_VK`.
- **The label comes from `ToUnicodeEx`.** The label of a punctuation key comes from `ToUnicodeEx` with an
  empty key state and flag `0x4`, so a dead key leaves no state, and it is upper-cased invariantly.
  `MAPVK_VK_TO_CHAR` answers a capital and marks a dead key in its high bit.
- **The source keeps `ToUnicodeEx`.** Over the Latin layouts that were available, `MAPVK_VK_TO_CHAR` named the
  same character as `ToUnicodeEx` for every place of the position set. A non-Latin layout such as Russian was
  not available to compare, so the source keeps the call that reads the cap whatever the script.
- **The change is found two ways.** `InputLanguageManager.InputLanguageChanged` raises `Changed`, and the
  source compares the handle on each read of `Current` and on each key press of its scope, because a switch
  within one language, such as US to US International, may not raise the event. Whether Windows raises it for
  such a switch was not observed, so the comparison of the handle stays.
- **A virtual key that two scan codes produce has the position of the main block.** The keypad and the main
  row do not collide, because only the keys with a position are mapped.
- **The calls sit behind a record of delegates**, `KeyboardLayoutPrimitives`, so a test replaces the operating
  system with a table.

The adapters keep their filters: an AltGr press and a press that is a modifier alone yield no key press, and
an IME press yields the position-only press that [section
2.2](KeyPositionDesign.md#22-the-key-press) describes. A host that calls only `HandleKeyDown` compiles
unchanged, because the adapter converts the event itself.

## 4. Adopting it in a host with per-layout sets

A host that keeps a hotkey set per layout, as Tomb Editor does, replaces the detector and the sets with one
catalog, and chooses by position or by character for each command:

- **A spatial command binds by position.** WASD movement, the number row, and the lower and raise keys that
  Tomb Editor lays on the `A` and `Z` places bind by position, so the shape stays under the left hand on every
  layout.
- **A command named after a letter binds by character.** Tomb Editor binds `Undo`, `Redo` and `SelectAll`
  positionally today: its default for `Undo` is the `Z` place, which holds the `W` key on AZERTY.
- **A character binding moves each command to its letter's cap.** A binding by character moves each of them to
  the cap labeled with its letter on every layout, which is the platform convention, and is a visible change
  for AZERTY and QWERTZ users of those three commands. The host decides each command, because the choice is a
  change of the muscle memory of its users.
- **A user override moves with the user.** An override belongs to the catalog and not to a layout, so a user
  who switches layouts keeps every binding.

## 5. Tests that simulate layouts

The neutral package needs no operating system to prove the behavior, because a layout is a table:

| Position | QWERTY | AZERTY | QWERTZ |
| --- | --- | --- | --- |
| `Q` | `Q` | `A` | `Q` |
| `A` | `A` | `Q` | `A` |
| `W` | `W` | `Z` | `W` |
| `Z` | `Z` | `W` | `Y` |
| `Y` | `Y` | `Y` | `Z` |

A fake keyboard presses a position under a layout and returns the key press that an adapter would, so the
tests cover the dispatcher, the detector, the formatter and the codec in one process:

- **A WASD chord bound by position fires on the same four places under each layout.** The test presses the
  positions `W`, `A`, `S` and `D` and expects the command each time.
- **`Ctrl+Z` bound by character fires on the key that the layout labels Z**: position `Z` on QWERTY, position
  `W` on AZERTY, position `Y` on QWERTZ, and on no other.
- **The detector reports the layout that causes a conflict**: `Ctrl+[Z]` against `Ctrl+Y` conflicts on QWERTZ
  only, and the table of [section 2.5](KeyPositionDesign.md#25-conflicts-under-the-active-layout) holds for
  each layout of the table above. Two positions that a layout maps to one key do not conflict.
- **A press with a position and no character fires a binding by position.** The test covers the IME press and
  the key that has no `KeyCode`.
- **A context binding by position beats an always-active binding by character, and one tier runs the character
  binding** when both readings of a press are bound there.
- **A chord of two strokes settles one reading per stroke**, and a press that continues no chord clears it.
- **The text form and the document round-trip**, including a document of characters only, which loads
  unchanged, a bracketed name of a key that has no position, which is skipped, and a document of the earlier
  schema version, which is refused whole.
- **The bracket grammar** reads `[,]` as no position stroke and `[Comma]` as one.
- **A layout change** rebuilds the display text and raises `BindingsChanged` without touching a binding, and a
  source that outlives its service does not keep the service alive.
- **The display** shows `Ctrl+Z` for `Ctrl+[W]` on AZERTY, `Ctrl+1` for `[1]` on AZERTY, and the cap label of
  `Backslash` on German for a character stroke.
- **Each adapter has a table test** of its position mapping, over `KeyboardLayoutPrimitives` on WPF and over
  constructed key events on Avalonia, and a smoke test on Windows that reads the real layout and reports
  inconclusive elsewhere. An injected event with scan code 0 reports `PhysicalKey.None` on Avalonia, so a test
  event sets `PhysicalKey` itself.

## 6. Rejected alternatives

- **Resolve each position to a character when the bindings load**, as Visual Studio Code resolves a scan-code
  binding to a dispatch string for the layout. One lookup then serves both kinds, and a conflict is a map
  collision.
- **The resolved character loses the position.** The maps would depend on the layout, so each layout change
  rebuilds and republishes them, and a collision at that moment has no user to ask. A resolved character does
  not say that the user chose a position, and a layout without a character for the position would need a
  second path anyway.
- **A set of default bindings per layout in the host**, as Tomb Editor does. The host keeps the detector and
  one table per layout, and the override of a user belongs to the layout it was made under.
- **A flag beside the key name in the document.** A reader of the earlier version binds the character, which
  is the wrong key ([section 2.6](KeyPositionDesign.md#26-persistence)).
- **No schema version change.** A reader of the earlier version skips what it cannot parse and can then delete
  or rewrite the entry, so the user's bindings are lost instead of refused.
- **The names of the browser as the canonical text.** They double the vocabulary of one concept.
- **A scan code number as the stroke.** It is unreadable in a document, and it names no key that the user can
  find on the cap.
- **The position as the only kind.** A shortcut named after a letter, such as undo, would then move away from
  the letter on every other layout, which no user expects.
- **The position wins at dispatch.** A press with a character binding would run a position binding that the
  user added later on a layout where the keys differ, so the shortcut that the menu shows would stop working.
- **The character reading wins across tiers.** An always-active binding by character would beat a context
  binding by position, which breaks the rule that a context binding wins over an always-active one.
- **Every live reading stays pending.** A chord of up to the largest stroke count would hold a set of up to
  two to the power of that count, and each press would extend every member.
- **A disposable service that unsubscribes.** A source normally lives as long as the process, and the gate of
  the service stays undisposed on purpose.
- **A layout list kept by the neutral package.** The package has no operating system, so a table of layouts
  would go stale, and a source that reads the real layout cannot go stale.
- **Match a character stroke by the symbol that the press types**, so `Ctrl+/` follows the layout that types a
  slash. It solves another problem, the punctuation that a layout reaches through Shift or AltGr, and the
  symbol match is a third kind, which this note does not decide.
- **The key, not the symbol, decides a punctuation stroke.** A character stroke of a punctuation key names the
  key that the platform calls `Slash`, which on Windows is the `#` key of a German layout, and a positional
  stroke names the key at the US place. The label that [section
  2.7](KeyPositionDesign.md#27-display-and-the-key-binding-editor) shows names the cap the user presses.
