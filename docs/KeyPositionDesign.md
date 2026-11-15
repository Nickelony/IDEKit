# Key positions - design rationale

A binding can name the **position** of a key instead of its character, so a spatial shortcut such as WASD
stays under the same fingers on every keyboard layout. This note decides the shape of a stroke that names a
position, its text form and document form, how a key press matches it, what counts as a conflict under the
active layout, how each editor engine supplies the position, and what the key binding editor shows for it. It
covers the model, the engines, the tests that simulate layouts, the build order, and the rejected alternatives.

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
- **A key press** is what an input event reports: the character key if the platform reports one, the
  position if the key has one, and the modifiers. Each reading of a press is a stroke.
- **A layout** is the map from each position to the key that the active keyboard layout gives it, and from a
  punctuation key to the label on its cap.

Visual Studio Code writes a position as `ctrl+[KeyW]` and keeps both kinds in one list. This note keeps the
idea and takes the vocabulary of the package.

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

- **The kind defaults to `Character`**, so every stroke, catalog and stored document that names no kind keeps
  its meaning.
- **A position stroke names a key from the position set**, which section 2.6 lists. A function key, an arrow,
  Enter, a keypad key, a media key and a gesture are the same key on every layout, so a position would be a
  second spelling of one binding, and the constructor refuses it.
- **Equality compares the key, the modifiers and the kind**, so `Control+W` and `Control+[W]` are two strokes.
  Whether they name one key is a question about a layout, which section 2.5 answers.
- **A chord may mix kinds**, such as `Control+K, [W]`, and each stroke matches by its own kind.
- **The canonical text of a position stroke wraps the key in brackets**: `Control+[W]`, `[1]`,
  `Alt+[LeftBracket]`. `ToString` writes it and `KeyTextParser` reads it.

The names inside the brackets are the canonical names of `KeyCode`, so there is one vocabulary: the member
name, or the numeral for a main-row digit as `ToString` writes it, so `[1]` and `[D1]` read as one key. The names
of the browser and of Visual Studio Code (`KeyW`, `Digit1`, `BracketLeft`) would double every key of the set and
differ from every other name in the package. A host that imports a keymap from that editor translates the names
itself.

The bracket grammar is closed so that a bracket never changes how a label reads:

- **Only canonical names are read inside brackets.** A label of a display profile and an alias do not count,
  and a name that is no key of the position set is no stroke.
- **The bracketed reading applies only to a whole canonical name.** `Ctrl+[,]` is not a position stroke, so it
  keeps its reading as `Ctrl+[` followed by `]`, and `Ctrl+[Comma]` is the position stroke.
- **Case is ignored**, as for every key name.

### 2.2 The key press

An input event produces one value that carries both readings. The value validates its parts, so a press that
no event could produce cannot exist:

```csharp
public readonly struct KeyPress : IEquatable<KeyPress>
{
    public KeyPress(KeyCode? key, KeyCode? position, KeyModifiers modifiers);   // validates

    public KeyCode? Key { get; }
    public KeyCode? Position { get; }
    public KeyModifiers Modifiers { get; }
    public bool IsInitialized { get; }

    public KeyStroke? CharacterStroke { get; }   // null when the platform reports no key
    public KeyStroke? PositionStroke { get; }    // null when the key has no position

    public static implicit operator KeyPress(KeyStroke stroke);
}
```

- **A press needs at least one reading.** The constructor refuses a press with neither a key nor a position,
  a position outside the position set, a gesture key with a position, and the modifier rules of `KeyStroke`. The
  `default` value is uninitialized and dispatches nothing, as the `default` stroke does.
- **The conversion from a stroke is total.** A character stroke becomes a press with that key and no
  position, and a position stroke becomes a press with that position and no key. A gesture is a character
  stroke, so the callers that dispatch a mouse gesture or the double tap of a modifier compile as they are.
- **A press with no character reading is allowed.** A dead key, a key that an IME processed and a key that
  has no `KeyCode` still have a place on the keyboard, so a binding by position can name them. The console key
  is the example that matters: it types a dead accent on German, US International and ABNT layouts, so a press
  of it has no character reading there.
- **A dispatched dead key is a consumed press.** The host marks the event handled, as it does for any
  consumed press, and a host that wants the accent leaves that position unbound. A handled dead-key event is
  expected to start no accent, but no test shows it, because a real press needs a layout with a dead key on an
  unmodified key.
- **An IME-processed press dispatches only with a modifier other than Shift held.** An unmodified key during
  a composition belongs to the IME, and a position binding must not take letters out of the composition.
- **The adapters add `ToKeyPress`.** `ToKeyStroke` stays and returns the character reading, which the code
  that reads strokes by itself uses. `ToKeyPress` returns `null` only where no reading exists: a modifier
  alone and a key that has neither a `KeyCode` nor a position.
- **`Dispatch` takes a key press.** `IKeyBindingDispatcher`, `KeyBindingDispatcher` and the chain take the new
  type, and the adapters build it from the event.
- **The AltGr filter and the auto-repeat filter work on the event**, before either reading, so a position
  binding never fires for an AltGr press, which types a character through the layout. The filter reads the key
  that the event carries, the processed key of a dead-key or IME event included.
- **The repeat memory stores the press.** The memory that reports the outcome of a repeated press holds the
  `KeyPress` it consumed and compares presses by value, and the Avalonia repeat gate keys a held key on the pair
  of its physical key and its key.

### 2.3 Matching

A press reads as up to two strokes: the character stroke and, when the key has a position, the position
stroke. The dispatcher settles one reading per press, so a pending chord is always one chord and never a set
of live readings that doubles with each stroke.

1. The dispatcher probes in tier order: the claims of the active context first, then the always-active
   claims. A press with no context probes the always-active tier alone.
2. Within a tier it probes the character reading and then the position reading. Each probe appends the
   reading to the pending strokes.
3. A probe that completes a bound chord whose command can run dispatches it.
4. Otherwise, a probe that is a strict prefix of a bound chord with a command that can run becomes the pending
   chord, and the call reports `Pending`.
5. When no probe settles, the call reports `NotHandled` and drops the buffer.

The character reading settles first, whether it completes a chord or only continues one, before the position
reading is tried. These rules follow:

- **A context binding beats an always-active binding of the other kind.** A press whose position reading
  matches a context claim and whose character reading matches an always-active claim runs the context claim,
  as a context claim does for two claims of one kind.
- **The character reading wins a tie inside a tier.** When both readings of one press are bound to different
  commands in one tier, the character binding runs, and the position binding stays reachable on a layout where
  the keys differ. The rule is a tie-break, not a promise that a character binding outranks a position
  binding in general.
- **A collision at dispatch is rare.** Section 2.5 refuses the pair under the active layout when a user
  proposes it, so it reaches dispatch only when a document written under one layout runs under another.
- **`PendingChord` shows the strokes that settled.** Each stroke is in the reading that matched, so a status
  line shows the character stroke unless only the position reading was bound.
- **A press that settles nothing clears the buffer**, as a stroke that continues no chord does.
- **`IKeyBindingResolver` gains a tier.** The dispatcher sees only the resolver, so the resolver answers a
  question about one tier. Each member of it gets an overload with a `KeyBindingTier` parameter, `Context` or
  `AlwaysActive`. The `Context` tier answers `false` when the context is `null`, and the `AlwaysActive` tier of
  a prefix probe leaves out the always-active commands that the context shadows under the prefix. The members
  that take no tier answer the context tier and then the always-active tier.
- **Nothing skips the position probe.** A probe of a chord that no claim spells costs one dictionary lookup per
  tier. The dispatcher has no way to ask the snapshot whether any claim is positional, because it holds a
  resolver and the adapters hold a dispatcher, so a flag on the snapshot would reach neither.

### 2.4 The layout

```csharp
public sealed class KeyLayout
{
    public KeyLayout(
        IReadOnlyDictionary<KeyCode, KeyCode> keysByPosition,
        IReadOnlyDictionary<KeyCode, string> labelsByKey);

    public static KeyLayout UsQwerty { get; }
    public KeyCode? GetKey(KeyCode position);   // the key the layout gives the place, or null when unknown
    public string? GetLabel(KeyCode key);       // the cap label of a punctuation key, such as ";" or "^", or null
}

public interface IKeyLayoutSource
{
    KeyLayout Current { get; }
    event EventHandler? Changed;
}
```

- **A layout is immutable.** The constructor copies both tables, refuses a position outside the position
  set, and refuses an empty label. A source that learns a layout builds a new instance and swaps it, so a
  reader on any thread holds one consistent table.
- **The neutral package holds the types** and each adapter supplies a source. `KeyBindingServiceOptions` takes
  one optional `LayoutSource`, and the service hands its `Current` to the validation, the detector and the
  formatter. A service with no source reads `UsQwerty`, under which a position names its own key.
- **A source never throws.** A query that fails answers the layout it had, or `UsQwerty`, so a dispatch and a
  validation never fail for the layout. `Changed` may be raised on any thread.
- **The key and the label differ.** On a German layout under Windows the key at the `Backslash` position is
  the one that the platform calls `Slash`, and its cap says `#`. Conflicts compare keys, and the display shows a label only for
  a punctuation key, as section 2.7 says.
- **A change rebuilds the display text and rewrites nothing.** The service subscribes when it is created.
  The handler runs as a mutation through the mutation gate, republishes the maps with the display text of the
  new layout, and raises `BindingsChanged` with `AffectsAllCommands` through `KeyBindingServiceOptions.Dispatcher`,
  as every mutation does. It touches neither the overrides nor the store.
- **The subscription holds the service weakly.** The service is not disposable, because a mutation that waits on
  its gate must not fault, and a source normally lives as long as the process. The source holds a weak handler,
  so a source that outlives a service does not keep it alive, and the handler removes itself on the first change
  after the service was collected.

### 2.5 Conflicts under the active layout

Two chords collide when their strokes pair up one to one and, in contexts that can be active together, every
pair names the same key with the same modifiers. A pair is the same key by these rules:

| The two strokes | They name the same key when |
| --- | --- |
| Both by character | The keys are equal. |
| Both by position | The positions are equal. |
| One of each | The layout gives the position the key of the character stroke. |

Position meets position by position because two places can hold the same key on an unusual layout, and a
conflict between them would be false. The strict-prefix rule uses the same pairing. The position `Z` makes the
mixed case concrete:

| Proposal `Ctrl+[Z]` collides with | QWERTY | AZERTY | QWERTZ |
| --- | --- | --- | --- |
| `Ctrl+Z` | yes | no | no |
| `Ctrl+W` | no | yes | no |
| `Ctrl+Y` | no | no | yes |

Each check applies the rules at its own level:

| The check | Layout it reads | What it compares |
| --- | --- | --- |
| The catalog, for its defaults | `UsQwerty` | Pairs of one kind, and mixed pairs. |
| The map build, for the catalog and the overrides | None | Pairs of one kind. |
| `Validate` and `ApplyAsync` | The current layout | Pairs of one kind, and mixed pairs. |
| `GetLayoutCollisions` | The current layout | Pairs of one kind, and mixed pairs, among the published claims. |

- **The catalog is checked under US QWERTY.** It ships to every layout, and under that layout a position names
  its own key, so a default `Ctrl+[K]` beside `Ctrl+K` is refused, as is any pair that collides on the layout
  that most hosts test under. A catalog never relies on the dispatch tie-break.
- **The map build reads no layout.** A document loads the same under every layout, so a document written under
  QWERTZ does not fail to load under QWERTY.
- **Validation builds an index per call and caches none.** The detector lists the published claims under the
  layout it is given, finds the candidates of a proposal by the chord with each position replaced by the
  character its key gives, and confirms each candidate with the pairing above. The next call may run under another
  layout, so nothing carries over.
- **A position that the layout does not know stays positional.** It collides only with the same position
  stroke, and the display shows its canonical text.
- **`Replace` removes the owner's claim in the owner's own spelling.** A command that holds `Ctrl+[Z]` loses
  that stroke, and not a character stroke it never held. A catalog default that the proposal spells another way,
  such as `Ctrl+W` against `Ctrl+[Z]`, is no exact shadow of the proposal, so the owner gives it up through an
  entry of its own.
- **The service answers a read-only query.** `GetLayoutCollisions()` returns each pair of published claims that
  collide under the current layout but are legal as spelled, as a `KeyBindingLayoutCollision` of two command
  ids and their two chords. It changes nothing and raises nothing, and the key binding editor shows each result
  as a warning, so a user who switches layouts sees which bindings now compete.
- **A layout change rewrites nothing.** A stored binding keeps its kind. A pair that a new layout makes
  collide is refused only when a user proposes it, reported as a warning by the query, and run by the dispatch
  rule until then.
- **An answer can depend on the session.** Where the source learns its layout from key presses, as section 3.1
  describes, `Validate` and `GetLayoutCollisions` answer with the places pressed so far.

### 2.6 Persistence

The override document stores a stroke as a key name and a modifier number. A position stroke stores the
bracketed name, so `{ "key": "[W]", "modifiers": 2 }` and `<Stroke Key="[W]" Modifiers="2" />` are the
document forms of `Control+[W]`, and a main-row digit stores `[D1]`, the member name that a character stroke
stores as `D1`.

- **The codec reads the bracketed form strictly**: a bracket, the exact member name of a key of the position
  set, a bracket. A name that brackets any other key is skipped with the diagnostic of an invalid key name, and
  its binding with it.
- **The position set** holds the keys of the US main block that carry a printed character, and the extra
  key that 102-key and 105-key keyboards add: the letters `A` to `Z`, `D0` to `D9`, `Minus`, `Equals`,
  `LeftBracket`, `RightBracket`, `Backslash`, `Semicolon`, `Apostrophe`, `Grave`, `Comma`, `Period`, `Slash` and
  `IntlBackslash`. The keys outside it follow one rule: a key that sits at no place of the US block has no
  position. `Oem8`, the key that a UK layout gives the `Grave` position, is a character that layouts reach by
  position and so is no place itself. `AbntC1` and the Japanese yen key have scan codes that no US key
  has, and `AbntC2` is a keypad key. Each of them is a character-only press, and a position binding cannot name
  them.
- **The schema version rises by one.** A reader of an earlier version finds no key named `[W]` and skips the
  binding. An entry whose bindings all fail to parse falls back to the catalog defaults, and a later remove or
  apply by that reader deletes or rewrites the entry, so the user's binding is lost and not only skipped.
- **A reader refuses a document of another version whole.** `KeyBindingService.CreateAsync` throws
  `NotSupportedException`, a reload answers `InvalidOverrides`, and `JsonKeyBindingOverrideStore` keeps the file
  as it is. The package writes the current version and reads it and the version before it, because that document
  holds no binding by position and so reads unchanged. The next write stamps the current version, and a version
  two or more below the current one is refused like any other.
- **The stores need no other change.** `JsonKeyBindingOverrideStore` persists the document as it is.

### 2.7 Display and the key binding editor

- **A position stroke shows what its key shows.** The display resolves the stroke to the character stroke of
  the key that the layout gives its place, and renders that stroke. On AZERTY `Control+[W]` shows `Ctrl+Z`, on
  QWERTZ it shows `Ctrl+W`, and a menu item therefore names the key to press and not a place the user must
  translate.
- **A letter and a main-row digit show their key name under every layout.** The text of a key is the same for
  a character stroke and a position stroke, so `[1]` on AZERTY shows `Ctrl+1`, as `Ctrl+1` by character
  does, and the cap that carries `&` is not named. The shortcut text of a platform menu names a key the same way.
- **A character stroke of a punctuation key shows the label of its cap.** The sample binding `Alt+Backslash`
  shows `Alt+^` on German, where the key that the platform calls `Backslash` is the `^` key, and the user presses
  the cap that reads `^`. A layout that has no label for the key leaves the profile text. The label wins over
  the profile's glyph and loses to a host label override.
- **A layout the formatter cannot read shows the canonical text.** A formatter built with no layout, or a
  position that the layout does not know, shows `Control+[W]`. The canonical `KeyDisplayTextFormatter` shows
  key names and never labels, so its text for a character stroke still parses back to it.
- **The formatter takes the layout from the service.** `IKeyDisplayTextFormatter` takes a `KeyLayout?` as a
  parameter of each method, and the service hands it the layout of the options source when it builds the
  display text. The base class keeps the overloads with no layout, which pass `null`. A position stroke
  never reaches a formatter hook: the base class resolves it to its character stroke first, or renders the
  bracketed text itself, so `GetStrokeText` and `GetKeyText` receive character strokes and the layout.
- **The WPF formatter reads the layout like the others.** `KeyGestureDisplayTextFormatter` resolves a position
  stroke before it builds the gesture, uses the layout label for a punctuation key where WPF's own key text
  would say `OemQuestion`, and adds the label to the key of its memo, because a memo keyed by key, modifiers and
  culture would serve the text of an earlier layout.
- **The editor marks a position binding.** The label alone cannot tell `Ctrl+Z` bound by character from the
  same cap bound by position, so the editor reads `KeyStroke.Kind` and adds its own marker, such as an icon or
  the words "key position". The formatter adds none, because a menu item has no use for it.
- **Typed text reads the canonical form.** The label `Z` that the editor shows parses as a character stroke,
  so a position binding is entered by capture or by typing the brackets. The round trip through display text
  holds for character strokes of letters and digits, and a position stroke round-trips through the canonical
  text and the document.
- **Capture records the reading the user asked for.** `KeyChordRecorder` takes a `KeyPress` and has a
  `StrokeKind` property, which the editor sets from a toggle such as "bind to the key position", and it records
  the matching reading. A press whose key has no position, such as `F5`, records its character stroke while the
  kind is `Position`, because no position stroke could name it. The Avalonia adapter gets a `Record` extension
  beside the WPF one.

## 3. The engines

An adapter turns an event into a key press and supplies a layout source. Neither engine can name the key a
layout gives to a place the user has not pressed, which each engine solves in its own way.

### 3.1 Avalonia

- **The position is `KeyEventArgs.PhysicalKey`**, which follows the W3C codes and does not depend on the
  layout. A table maps it to a `KeyCode`: `A` to `Z`, `Digit0` to `Digit9`, `Minus`, `Equal`, `BracketLeft`,
  `BracketRight`, `Backslash`, `Semicolon`, `Quote`, `Backquote`, `Comma`, `Period`, `Slash` and
  `IntlBackslash`. `PhysicalKey.None`, which a platform that cannot tell reports, gives no position, and so do
  `IntlRo` and `IntlYen`, which are no key of the position set.
- **The character is `KeyEventArgs.Key`**, the reading of a character stroke. A dead-key event or an
  IME event has no `Key` that a `KeyCode` names, so its press keeps the position alone.
- **The layout source depends on the platform.** Avalonia has no call that lists a layout.
- **On Windows the source asks the operating system.** Avalonia has no `KeyInterop` and no
  `InputLanguageManager`, so a table of virtual keys to `KeyCode` lives in `shared/KeyBindings/` beside the
  key table, and the same source file builds a layout in both adapters. The Avalonia source finds a change by
  comparing the handle of the layout of the UI thread on each read of `Current` and on each key press of the
  scope that it observes.
- **On macOS and Linux the source learns the layout.** It records the pair of position and key from each press
  it converts, and the label of a punctuation key from the `KeySymbol` of an unmodified press. A place it has
  not seen answers `null`, never the US key, so the conflict check treats the place as positional and the
  display shows the canonical text. A pair that contradicts a stored pair means the layout changed, so the
  source drops every stored pair and keeps the new one. It swaps an immutable `KeyLayout` on each learned pair
  and raises `Changed` only on a contradiction, so a press does not rebuild the menus. A label learned from a
  press reaches a menu at its next rebuild. The rule that only an unmodified press teaches a pair follows the
  Avalonia sources of the backends and has not been run on macOS or Linux.
- **The conflict check is partial there until the keys were pressed**, and the dispatch rule keeps the
  behavior deterministic. `Validate` answers with the places pressed in the session, and the key binding editor
  says so beside a warning that rests on a partial layout.

### 3.2 WPF

WPF reports the virtual key and no scan code, so the adapter derives the position under the layout that
produced the key:

1. The scan code comes from `ComponentDispatcher.CurrentKeyboardMessage`: bits 16 to 23 of its `lParam`, and
   bit 24 for the extended flag. The message is current on the routed `KeyDown` path. The reader trusts it
   when it is a key message (`WM_KEYDOWN`, `WM_KEYUP`, `WM_SYSKEYDOWN` or `WM_SYSKEYUP`) whose `wParam` is the
   virtual key of the event, or `VK_PROCESSKEY` (`0xE5`) for a key that an IME took. For an event that code
   synthesized the property is zeroed or holds the message of an earlier key, and the reader falls back to
   step 2.
2. The fallback is `MapVirtualKeyEx` with `MAPVK_VK_TO_VSC_EX` and the layout handle of the thread, applied to
   `KeyInterop.VirtualKeyFromKey` of the event key. A dead-key event gives its `DeadCharProcessedKey`, and an
   IME event gives its `ImeProcessedKey`, which is the key of the press for the same call.
3. A scan code with the extended prefix gives no position, because no key of the position set is extended.
4. A table maps the scan code to the position, over the set 1 codes: `0x02` to `0x0B` for the digits,
   `0x0C` and `0x0D` for `Minus` and `Equals`, `0x10` to `0x19`, `0x1E` to `0x26` and `0x2C` to `0x32` for the
   letters, `0x1A` and `0x1B` for the brackets, `0x27`, `0x28` and `0x29` for `Semicolon`, `Apostrophe` and
   `Grave`, `0x2B` for `Backslash`, `0x33` to `0x35` for `Comma`, `Period` and `Slash`, and `0x56` for
   `IntlBackslash`. The codes `0x73` and `0x7D` map to no position.

- **The layout handle is that of the UI thread.** The adapter reads the handle with `GetKeyboardLayout` and the
  id of the UI thread, captured when the source is created on that thread, because the service validates on
  pool threads where `GetKeyboardLayout(0)` would answer the layout of the wrong thread.
- **The source runs the calls the other way.** The scan code of a position goes through
  `MAPVK_VSC_TO_VK_EX` to the key, and the key goes through the shared table to its `KeyCode`. Tomb Editor's
  detector reads the same table with `MAPVK_VSC_TO_VK`. The label of a punctuation key comes from
  `ToUnicodeEx` with an empty key state and flag `0x4`, so a dead key leaves no state, and is upper-cased
  invariantly. `MAPVK_VK_TO_CHAR` answers a capital and marks a dead key in its high bit. Over the Latin layouts
  that were available it named the same character as `ToUnicodeEx` for every place of the position set, but
  a non-Latin layout such as Russian was not available to compare, so the source keeps the call that reads the
  cap whatever the script.
- **The change is found two ways.** `InputLanguageManager.InputLanguageChanged` raises `Changed`, and the source
  compares the handle on each read of `Current` and on each key press of its scope, because a switch within
  one language, such as US to US International, may not raise the event. Whether Windows raises it for such a
  switch was not observed, so the comparison of the handle stays.
- **A virtual key that two scan codes produce has the position of the main block.** The keypad and the main
  row do not collide, because only the keys with a position are mapped.
- **The calls sit behind a record of delegates**, `KeyboardLayoutPrimitives`, so a test replaces the operating
  system with a table.

The adapters keep their filters: an AltGr press and a press that is a modifier alone yield no key press, and an
IME or dead-key press yields the position-only press that section 2.2 describes.

## 4. Adopting it in a host with per-layout sets

A host that keeps a hotkey set per layout, as Tomb Editor does, replaces the detector and the sets with one
catalog, and chooses by position or by character for each command:

- **A spatial command binds by position.** WASD movement, the number row, and the lower and raise keys that
  Tomb Editor lays on the `A` and `Z` places bind by position, so the shape stays under the left hand on every
  layout.
- **A command named after a letter binds by character.** Tomb Editor binds `Undo`, `Redo` and `SelectAll`
  positionally today: its default for `Undo` is the `Z` place, which holds the `W` key on AZERTY. A binding by
  character moves each of them to the cap labeled with its letter on every layout, which is the platform
  convention, and is a visible change for AZERTY and QWERTZ users of those three commands. The host decides
  each command, because the choice is a change of the muscle memory of its users.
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
  only, and the table of section 2.5 holds for each layout of the table above. Two positions that a layout maps to one key
  do not conflict.
- **A press with a position and no character fires a binding by position.** The test covers the dead key and
  the key that has no `KeyCode`.
- **A context binding by position beats an always-active binding by character, and one tier runs the character
  binding** when both readings of a press are bound there.
- **A chord of two strokes settles one reading per stroke**, and a press that continues no chord clears it.
- **The text form and the document round-trip**, including a document of characters only, which loads
  unchanged, a bracketed name of a key that has no position, which is skipped, and a document of the earlier
  schema version, which is refused whole.
- **The bracket grammar** reads `[,]` as no position stroke and `[Comma]` as one.
- **A layout change** rebuilds the display text and raises `BindingsChanged` without touching a binding, and
  a source that outlives its service does not keep the service alive.
- **The display** shows `Ctrl+Z` for `Ctrl+[W]` on AZERTY, `Ctrl+1` for `[1]` on AZERTY, and the cap label of
  `Backslash` on German for a character stroke.
- **Each adapter has a table test** of its position mapping, over `KeyboardLayoutPrimitives` on WPF and over
  constructed key events on Avalonia, and a smoke test on Windows that reads the real layout and reports
  inconclusive elsewhere. An injected event with scan code 0 reports `PhysicalKey.None` on Avalonia, so a test
  event sets `PhysicalKey` itself.

## 6. Rejected alternatives

- **Resolve each position to a character when the bindings load**, as Visual Studio Code resolves a scan-code
  binding to a dispatch string for the layout. One lookup then serves both kinds, and a conflict is a map
  collision. The maps would depend on the layout, so each layout change rebuilds and republishes them and a
  collision at that moment has no user to ask. A resolved character does not say that the user chose a
  position, and a layout without a character for the position would need a second path anyway.
- **A set of default bindings per layout in the host**, as Tomb Editor does. The host keeps the detector and
  one table per layout, and the override of a user belongs to the layout it was made under.
- **A flag beside the key name in the document.** A reader of the earlier version binds the character, which is
  the wrong key (section 2.6).
- **No schema version change.** A reader of the earlier version skips what it cannot parse and can then
  delete or rewrite the entry, so the user's bindings are lost instead of refused.
- **The names of the browser as the canonical text.** They double the vocabulary of one concept.
- **A scan code number as the stroke.** It is unreadable in a document, and it names no key that the user can
  find on the cap.
- **The position as the only kind.** A shortcut named after a letter, such as undo, would then move away from
  the letter on every other layout, which no user expects.
- **The position wins at dispatch.** A press with a character binding would run a position binding that the
  user added later on a layout where the keys differ, so the shortcut that the menu shows would stop
  working.
- **The character reading wins across tiers.** An always-active binding by character would beat a context
  binding by position, which breaks the rule that a context binding wins over an always-active one.
- **Every live reading stays pending.** A chord of up to the largest stroke count would hold a set of up to
  two to the power of that count, and each press would extend every member.
- **A disposable service that unsubscribes.** A source normally lives as long as the process, and the gate of
  the service stays undisposed on purpose.
- **A layout list kept by the neutral package.** The package has no operating system, so a table of layouts
  would go stale, and a source that reads the real layout cannot go stale.
- **Match a character stroke by the symbol that the press types**, so `Ctrl+/` follows the layout that types a
  slash. It solves another problem, the punctuation that a layout reaches through Shift or AltGr. A character
  stroke of a punctuation key names the key that the platform calls `Slash`, which on Windows is the `#` key of
  a German layout, and a positional stroke names the key at the US place. The label that section 2.7 shows names
  the cap the user presses. The symbol match is a third kind, which this note does not decide.

## 7. Build order

1. **The samples and the guide**: each sample binds a spatial pair by position and shows its label, and the
   key bindings guide absorbs the rules of this note and links it.

A host that calls only `HandleKeyDown` compiles unchanged, because the adapter converts the event itself.
