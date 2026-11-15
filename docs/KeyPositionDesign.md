# Key positions - design rationale

A binding can name the **position** of a key instead of its character, so a spatial shortcut such as WASD
stays under the same fingers on every keyboard layout. This note decides the shape of a stroke that names a
position, its text form, how a key press matches it, what counts as a conflict under the active layout, how
each editor engine supplies the position, and what the key binding editor shows for it. It covers the model,
the engines, the tests that simulate three layouts, and the rejected alternatives.

## 1. Why

A binding by character moves with the layout. On QWERTY the characters W, A, S and D sit in the cluster that
the left hand rests on, and on AZERTY the same cluster types Z, Q, S and D, so a binding by character breaks
the shape that the user bound. Tomb Editor solves it in its own code: `TombEditor/KeyboardLayout.cs` maps the
scan codes of a few keys through `MapVirtualKey`, tells QWERTY, QWERTZ and AZERTY apart, and picks a set of
default hotkeys per layout. Every host with a spatial shortcut would write the same detector and the same
sets, and a user override would belong to one layout.

A shortcut is one of two things, and the model keeps both:

| The shortcut | Example | It follows |
| --- | --- | --- |
| A letter that the user reads off the key | `Ctrl+Z` for undo | The character: the key that the layout labels Z. |
| A place that the hands remember | WASD, the number row, the key below Escape | The position: the key at that place on every layout. |

The terms of this note are fixed here:

- **A stroke** names one key press as a binding states it, by character or by position.
- **By character** is the default: the key that the active layout reports for the press.
- **By position** names the key that US QWERTY has at the place of the key that was pressed, with the
  `KeyCode` of that key, as the `code` of a browser keyboard event does.
- **A key press** is what an input event reports: the character key, the position and the modifiers. Either
  kind of stroke can be read from it.
- **A layout** is the map from each position to the key and the label that the active keyboard layout gives
  it.

Visual Studio Code writes a position as `ctrl+[KeyW]` and keeps both kinds in one list. This note keeps the
idea and the vocabulary of the package.

## 2. The model

### 2.1 The stroke

```csharp
public enum KeyStrokeKind { Character = 0, Position = 1 }

public readonly record struct KeyStroke
{
    public KeyStroke(KeyCode key, KeyModifiers modifiers);                         // by character
    public KeyStroke(KeyCode key, KeyModifiers modifiers, KeyStrokeKind kind);

    public KeyStrokeKind Kind { get; }
}
```

- **The kind defaults to `Character`**, so every stroke, catalog and stored document keeps its meaning.
- **A position stroke names a key that varies by layout**: a letter, a main-row digit or a punctuation key. A
  function key, an arrow, Enter, a keypad key, a media key and a gesture are the same key on every layout, so
  a position would be a second spelling of one binding, and the constructor refuses it.
- **Equality compares the key, the modifiers and the kind**, so `Control+W` and `Control+[W]` are two strokes.
  Whether they name one key is a question about a layout, which section 2.5 answers.
- **A chord may mix kinds**, such as `Control+K, [W]`, and each stroke matches by its own kind.
- **The text of a position stroke wraps the key in brackets**: `Control+[W]`, `[D1]`, `Alt+[LeftBracket]`. The
  canonical formatter writes it, and `KeyTextParser` reads it with the same rules as any key: case is ignored,
  the digit form `[1]` is accepted, and a label of a display profile may be bracketed. A profile whose label
  holds a bracket, such as `[` for `LeftBracket`, is read by the rule that already keeps the reading that
  consumes the whole text.

The names inside the brackets are the members of `KeyCode`, so there is one vocabulary. The names of the
browser and of Visual Studio Code (`KeyW`, `Digit1`, `BracketLeft`) would double every key of the set and
differ from every other name in the package. A host that imports a keymap from that editor translates the
names itself.

### 2.2 The key press

An input event produces one value that carries both readings:

```csharp
public readonly record struct KeyPress(KeyCode Key, KeyCode? Position, KeyModifiers Modifiers)
{
    public KeyStroke Character => new(Key, Modifiers);
    public KeyStroke? AtPosition { get; }   // null when the press has no position or the key has none
}
```

- **`Dispatch` takes a key press.** A character stroke converts to one implicitly, so the callers that
  dispatch a mouse gesture or the double tap of a modifier compile as they are, and a gesture has no position.
- **The adapters add `ToKeyPress`.** `ToKeyStroke` stays and returns the character reading, which the code
  that reads strokes by itself uses. Both return `null` where they do today: a modifier alone, an IME event, a
  dead character and a key outside the model.
- **The AltGr filter and the auto-repeat filter work on the event**, before either reading, so a position
  binding cannot fire for a press that types a character.

### 2.3 Matching

A key press reads as up to two strokes: the character stroke and, when the press has a position, the position
stroke. A chord matches stroke by stroke, so a pending chord can hold several live readings.

1. For each live prefix, in the order they became live, the dispatcher extends the prefix with the character
   reading and then with the position reading.
2. The first extension that is a bound chord whose command can run is dispatched.
3. Otherwise, each extension that is a strict prefix of a bound chord with a command that can run stays live,
   and the call reports `Pending`. When none stays, the call reports `NotHandled` and drops the buffer.

- **The character reading wins.** When both readings of one press are bound to different commands in a
  context, the character binding runs. A character binding is the one that existed first, so adding a position
  binding never changes what a stroke already did, and the position binding stays reachable on a layout where
  the keys differ.
- **A collision at dispatch is rare.** Section 2.5 refuses the pair under the active layout when a user
  proposes it. It reaches dispatch when a catalog declares both, since the catalog checks its defaults without
  a layout, or when a document written under one layout runs under another.
- **`PendingChord` shows the first live reading.** A status line shows what the user pressed, which is the
  character reading unless only the position reading is live.
- **A catalog with no position stroke pays nothing.** The published snapshot knows whether any claim is
  positional, so the dispatcher skips the second reading and the adapters skip the position query.
- **`IKeyBindingResolver` does not change.** It resolves a chord, and the dispatcher builds the chords.

### 2.4 The layout

```csharp
public sealed class KeyLayout
{
    public static KeyLayout UsQwerty { get; }
    public KeyCode? GetKey(KeyCode position);     // the key the layout gives the place, or null when unknown
    public string? GetLabel(KeyCode position);    // what the key types unshifted, such as "Z" or ";"
}

public interface IKeyLayoutSource
{
    KeyLayout Current { get; }
    event EventHandler? Changed;
}
```

- **The neutral package holds the types** and each adapter supplies a source. `KeyBindingServiceOptions` takes
  an optional source, and a service with none reads `UsQwerty`, under which a position names its own key.
- **A source never throws.** A query that fails answers the layout it had, or `UsQwerty`, so a dispatch and a
  validation never fail for the layout.
- **The key and the label differ.** On a Russian layout the key at the W position is still `W` for the
  operating system, and its label is the Cyrillic letter on the cap. Conflicts compare keys, and the display
  shows labels.
- **A change raises `Changed`.** The service rebuilds the display text of every command and raises
  `BindingsChanged` with `AffectsAllCommands`, so a menu shows the new label. It rewrites no binding.

### 2.5 Conflicts under the active layout

Two claims collide when, under the active layout, they name the same key with the same modifiers in contexts
that can be active together. The detector turns each position stroke into the character stroke the layout
gives its key and compares the results, so the proposed chord, the published claims and the prefix rule all
use one normalization. The position `Z` makes the idea concrete:

| Proposal `Ctrl+[Z]` collides with | QWERTY | AZERTY | QWERTZ |
| --- | --- | --- | --- |
| `Ctrl+Z` | yes | no | no |
| `Ctrl+W` | no | yes | no |
| `Ctrl+Y` | no | no | yes |

- **A key the layout does not know stays positional.** It collides only with the same position stroke.
- **The strict-prefix rule uses the same normalization**, so `Ctrl+[Z]` is a strict prefix of `Ctrl+W, X` on
  AZERTY, where that position gives the key `W`, and no prefix of it on QWERTY.
- **`Replace` removes the owner's claim in the owner's own spelling.** A command that holds `Ctrl+[Z]` loses
  that stroke, and not a character stroke it never held.
- **The catalog checks its defaults without a layout.** It is built once for every host and every layout, so
  it refuses only exact duplicates and prefixes, and the dispatch rule of section 2.3 covers the rest.
- **A layout change rewrites nothing.** A stored binding keeps its kind. A pair that a new layout makes
  collide is refused only when a user proposes it, and runs by the dispatch rule until then.

### 2.6 Persistence

The override document stores a stroke as a key name and a modifier number. A position stroke stores the
bracketed name, so `{ "key": "[W]", "modifiers": 2 }` and `<Stroke Key="[W]" Modifiers="2" />` are the
document forms of `Control+[W]`.

- **The codec reads the bracketed form strictly**: a bracket, the exact name of a position key, a bracket. A
  name that brackets a key without a position is skipped with the diagnostic of an invalid key name, and its
  binding with it.
- **The schema version does not change**, because the shape does not, as for a stroke that repeats in a chord.
- **A reader that predates the form skips the binding.** It finds no key named `[W]` and applies its rule for
  an invalid name. A separate flag would be ignored by that reader and bind the character, which is the wrong
  key for a position the user chose. Skipping is the safe failure.
- **The stores need no change.** `JsonKeyBindingOverrideStore` persists the document as it is.

### 2.7 Display and the key binding editor

- **A position stroke shows the label of its key under the active layout.** On AZERTY `Control+[W]` shows
  `Ctrl+Z`, because that is the cap the user presses, and on QWERTZ it shows `Ctrl+W`. A menu item therefore
  names the key to press and not a position the user must translate.
- **A layout without a label shows the canonical text.** A source that cannot name the key, or a formatter
  built with no source, shows `Control+[W]`.
- **The formatter takes the source.** `DesktopKeyDisplayTextFormatter` and the default formatter accept an
  optional `IKeyLayoutSource`, and the platform profile still decides the modifier text and the separators.
- **The editor marks a position binding.** The label alone cannot tell `Ctrl+Z` bound by character from the
  same cap bound by position, so the editor reads `KeyStroke.Kind` and adds its own marker, such as an icon or
  the words "key position". The formatter adds none, because a menu item has no use for it.
- **Typed text reads the canonical form.** The label `Z` that the editor shows parses as a character stroke,
  so a position binding is entered by capture or by typing the brackets. The round trip through display text
  holds for character strokes, and a position stroke round-trips through the canonical text and the document.
- **Capture records the reading the user asked for.** `KeyChordRecorder` takes a `KeyPress` and a `Basis` of
  `KeyStrokeKind`, which the editor sets from a toggle such as "bind to the key position", and it records the
  matching reading. A press with no position records nothing while the basis is `Position`.

## 3. The engines

An adapter turns an event into a key press and supplies a layout source. Neither engine can name the key a
layout gives to a place the user has not pressed, which the two sources solve differently.

### 3.1 Avalonia

- **The position is `KeyEventArgs.PhysicalKey`**, which follows the W3C codes and does not depend on the
  layout. A table maps it to a `KeyCode`: `A` to `Z`, `Digit0` to `Digit9`, `Minus`, `Equal`, `BracketLeft`,
  `BracketRight`, `Backslash`, `Semicolon`, `Quote`, `Backquote`, `Comma`, `Period`, `Slash` and
  `IntlBackslash`. `PhysicalKey.None`, which a platform that cannot tell reports, gives no position, so a
  position binding does not fire there.
- **The character is `KeyEventArgs.Key`**, the reading of a character stroke.
- **The layout source depends on the platform.** Avalonia has no call that lists a layout. On Windows the
  source asks the operating system as the WPF source does. On macOS and Linux it learns each pair of position
  and key from the events it converts, and answers the US key for a place it has not seen. The conflict check
  is then partial there until the keys were pressed, and the dispatch rule keeps the behavior deterministic.

### 3.2 WPF

WPF reports the virtual key and no scan code, so the adapter derives the position under the layout that
produced the key:

1. `KeyInterop.VirtualKeyFromKey` gives the virtual key of the event.
2. `MapVirtualKeyEx` with `MAPVK_VK_TO_VSC_EX` and the layout handle of the thread gives the scan code.
3. A table maps the scan code to the position: set 1 codes `0x02` to `0x0B` for the digits, `0x10` to `0x19`,
   `0x1E` to `0x26` and `0x2C` to `0x32` for the letters, and the punctuation codes between and after them,
   including `0x56` for `IntlBackslash`.

- **The layout handle is that of the thread that handles the event.** `GetKeyboardLayout(0)` on the UI thread
  is the layout the key was translated under, and `InputLanguageManager.InputLanguageChanged` raises
  `Changed`.
- **The source runs the same calls the other way.** The scan code of a position goes through
  `MAPVK_VSC_TO_VK_EX` to the key, and the key goes through `MAPVK_VK_TO_CHAR` to the label. Tomb Editor's
  detector reads the same table with `MAPVK_VSC_TO_VK`.
- **A virtual key that two scan codes produce has the position of the main block.** The keypad and the main
  row do not collide, because only the keys with a position are mapped.
- **The calls sit behind a record of delegates**, so a test replaces the operating system with a table.

Both adapters keep their filters: an AltGr press, an IME event and a dead character yield no key press, as
they yield no stroke.

## 4. Tests that simulate layouts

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
  only, and the table of section 2.5 holds for the three layouts.
- **Both readings bound to different commands run the character binding.**
- **The text form and the document round-trip**, including a document of characters only, which loads
  unchanged, and a bracketed name of a key that has no position, which is skipped.
- **A layout change** rebuilds the display text and raises `BindingsChanged` without touching a binding.
- **Each adapter has a table test** of its position mapping, over the primitives that replace the operating
  system on WPF and over constructed key events on Avalonia, and a smoke test on Windows that reads the real
  layout and reports inconclusive elsewhere.

## 5. Order of the work

1. **The neutral model**: the stroke kind, the key press, the dispatcher and the chain, the layout types, the
   detector, the formatter, the codec and the parser, with the layout tests. No engine is involved.
2. **The adapters**: `ToKeyPress` and the layout source for Avalonia and for WPF, and the recorder basis.
3. **The samples and the guide**: each sample binds a spatial pair by position and shows its label, and the
   key bindings guide absorbs the rules of this note and links it.

A host that calls only `HandleKeyDown` compiles unchanged, because the adapter converts the event itself.

## 6. Rejected alternatives

- **Resolve each position to a character when the bindings load**, as Visual Studio Code resolves a scan-code
  binding to a dispatch string for the layout. One lookup then serves both kinds, and a conflict is a map
  collision. The maps would depend on the layout, so each layout change rebuilds and republishes them and a
  collision at that moment has no user to ask. A resolved character does not say that the user chose a
  position, and a layout without a character for the position would need a second path anyway.
- **A set of default bindings per layout in the host**, as Tomb Editor does. The host keeps the detector and
  one table per layout, and the override of a user belongs to the layout it was made under.
- **A flag beside the key name in the document.** A reader that predates it binds the character, which is the
  wrong key (section 2.6).
- **The names of the browser as the canonical text.** They double the vocabulary of one concept.
- **A scan code number as the stroke.** It is unreadable in a document, and it names no key that the user can
  find on the cap.
- **The position as the only kind.** A shortcut named after a letter, such as undo, would then move away from
  the letter on every other layout, which no user expects.
- **The position wins at dispatch.** An existing character binding would change meaning the day a position
  binding is added.
- **Match a character stroke by the symbol that the press types**, so `Ctrl+/` follows the layout that types a
  slash. It solves another problem, the punctuation that a layout reaches through Shift or AltGr. A character
  stroke of a punctuation key names the key that the platform calls `Slash`, which is the `#` key on a German
  layout, and a positional stroke names the key at the US place. The symbol match is a third kind that this
  note does not decide.
