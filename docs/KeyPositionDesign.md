# Key positions - design rationale

A binding can name the **position** of a key instead of its character, so a spatial shortcut such as WASD
stays under the same fingers on every keyboard layout. This note decides the shape of a stroke that names a
position, its text form and document form, how a key press matches it, what counts as a conflict under the
active layout, how each editor engine supplies the position, and what the key binding editor shows for it.

- [KeyPositionEnginesDesign.md](KeyPositionEnginesDesign.md) owns how each editor engine supplies a key
  position, how a host with per-layout sets adopts positions, how the tests simulate layouts, and which
  alternatives the design rejected.

| Sections | Page |
| --- | --- |
| 1. Why, 2. The model | This page |
| 3. The engines, 4. Adopting it in a host with per-layout sets, 5. Tests that simulate layouts, 6. Rejected alternatives | [KeyPositionEnginesDesign.md](KeyPositionEnginesDesign.md) |

## 1. Why

A binding by character moves with the layout. On QWERTY the characters W, A, S and D sit in the cluster that
the left hand rests on, and on AZERTY the same cluster types Z, Q, S and D, so a binding by character breaks
the shape that the user bound.

Tomb Editor solves it in its own code: `TombEditor/KeyboardLayout.cs` maps the scan codes of a few keys
through `MapVirtualKey`, tells QWERTY, QWERTZ and AZERTY apart, and picks a set of default hotkeys per layout.
Every host with a spatial shortcut would write the same detector and the same sets, and a user override would
belong to one layout.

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
- **A key press** is what an input event reports: the character key if the platform reports one, the position
  if the key has one, and the modifiers. Each reading of a press is a stroke.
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
name, or the numeral for a main-row digit as `ToString` writes it, so `[1]` and `[D1]` read as one key. The
names of the browser and of Visual Studio Code (`KeyW`, `Digit1`, `BracketLeft`) would double every key of the
set and differ from every other name in the package. A host that imports a keymap from that editor translates
the names itself.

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

- **A press needs at least one reading.** The constructor refuses a press with neither a key nor a position, a
  position outside the position set, a gesture key with a position, and the modifier rules of `KeyStroke`. The
  `default` value is uninitialized and dispatches nothing, as the `default` stroke does.
- **The conversion from a stroke is total.** A character stroke becomes a press with that key and no position,
  and a position stroke becomes a press with that position and no key. A gesture is a character stroke, so the
  callers that dispatch a mouse gesture or the double tap of a modifier compile as they are.
- **A press with no character reading is allowed.** A key that an IME processed and a key that has no `KeyCode`
  still have a place on the keyboard, so a binding by position can name them.
- **The console key is the example that matters.** It types a dead accent on German, US International and ABNT
  layouts. The press of the dead key itself carries its key like any press, so a binding by character names it.
- **A dispatched dead key is a consumed press.** The host marks the event handled, as it does for any consumed
  press, and a host that wants the accent leaves that position unbound. A handled dead-key event is expected
  to start no accent, but no test shows it, because a real press needs a layout with a dead key on an
  unmodified key. A press that a binding consumes while an accent is already pending leaves that accent pending.
- **An IME-processed press dispatches only with a modifier other than Shift held.** An unmodified key during a
  composition belongs to the IME, and a position binding must not take letters out of the composition.
- **The adapters add `ToKeyPress`.** `ToKeyStroke` stays and returns the character reading, which the code
  that reads strokes by itself uses. `ToKeyPress` returns `null` only where no reading exists: a modifier
  alone and a key that has neither a `KeyCode` nor a position.
- **`Dispatch` takes a key press.** `IKeyBindingDispatcher`, `KeyBindingDispatcher` and the chain take the new
  type, and the adapters build it from the event.
- **The AltGr filter and the auto-repeat filter work on the event**, before either reading, so a position
  binding never fires for an AltGr press, which types a character through the layout. The filter reads the key
  that the event carries, the key pressed while an accent is pending and the processed key of an IME event
  included.
- **The repeat memory stores the press.** The memory that reports the outcome of a repeated press holds the
  `KeyPress` it consumed and compares presses by value, and the Avalonia repeat gate keys a held key on the
  pair of its physical key and its key.

### 2.3 Matching

A press reads as up to two strokes: the character stroke and, when the key has a position, the position
stroke. The dispatcher settles one reading per press, so a pending chord is always one chord and never a set
of live readings that doubles with each stroke.

1. The dispatcher probes in tier order: the claims of the active context first, then the always-active claims.
   A press with no context probes the always-active tier alone.
2. Within a tier it probes the character reading and then the position reading. Each probe appends the reading
   to the pending strokes.
3. A probe that completes a bound chord whose command can run dispatches it.
4. Otherwise, a probe that is a strict prefix of a bound chord with a command that can run becomes the pending
   chord, and the call reports `Pending`.
5. When no probe settles, the call drops the buffer and reports `Abandoned` if a chord was buffered, otherwise
   `NotHandled`.

The character reading settles first, whether it completes a chord or only continues one, before the position
reading is tried. These rules follow:

- **A context binding beats an always-active binding of the other kind.** A press whose position reading
  matches a context claim and whose character reading matches an always-active claim runs the context claim,
  as a context claim does for two claims of one kind.
- **The character reading wins a tie inside a tier.** When both readings of one press are bound to different
  commands in one tier, the character binding runs, and the position binding stays reachable on a layout where
  the keys differ. The rule is a tie-break, not a promise that a character binding outranks a position binding
  in general.
- **A collision at dispatch is rare.** Section 2.5 refuses the pair under the active layout when a user
  proposes it, so it reaches dispatch only when a document written under one layout runs under another.
- **`PendingChord` shows the strokes that settled.** Each stroke is in the reading that matched, so a status
  line shows the character stroke unless only the position reading was bound.
- **A press that settles nothing clears the buffer**, as a stroke that continues no chord does.
- **`IKeyBindingResolver` gains a tier.** The dispatcher sees only the resolver, so the resolver answers a
  question about one tier. Each member of it gets an overload with a `KeyBindingTier` parameter, `Context` or
  `AlwaysActive`.
- **The `Context` tier needs a context.** It answers `false` when the context is `null`, and the
  `AlwaysActive` tier of a prefix probe leaves out the always-active commands that the context shadows under
  the prefix. The members that take no tier answer the context tier and then the always-active tier.
- **Nothing skips the position probe.** A probe of a chord that no claim spells costs one dictionary lookup
  per tier. The dispatcher cannot ask the snapshot whether any claim is positional, because it holds a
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

- **A layout is immutable.** The constructor copies both tables, refuses a position outside the position set,
  and refuses an empty label. A source that learns a layout builds a new instance and swaps it, so a reader on
  any thread holds one consistent table.
- **The neutral package holds the types** and each adapter supplies a source. `KeyBindingServiceOptions` takes
  one optional `LayoutSource`, and the service hands its `Current` to the validation, the detector and the
  formatter. A service with no source reads `UsQwerty`, under which a position names its own key.
- **A source does not fail a dispatch or a validation.** A Windows call that fails or finds no library answers
  nothing, so a layout that cannot be read leaves each place positional, and no press fails for the layout.
  `Changed` may be raised on any thread.
- **The key and the label differ.** On a German layout under Windows the key at the `Backslash` position is
  the one that the platform calls `Slash`, and its cap says `#`. Conflicts compare keys, and the display shows
  a label only for a punctuation key, as section 2.7 says.
- **A change rebuilds the display text and rewrites nothing.** The service subscribes when it is created. The
  handler runs as a mutation through the mutation gate, republishes the maps with the display text of the new
  layout, and raises `BindingsChanged` with `AffectsAllCommands` through
  `KeyBindingServiceOptions.Dispatcher`, as every mutation does. It touches neither the overrides nor the
  store.
- **The subscription holds the service weakly.** The service is not disposable, because a mutation that waits
  on its gate must not fault, and a source normally lives as long as the process. The source holds a weak
  handler, so a source that outlives a service does not keep it alive, and the handler removes itself on the
  first change after the service was collected.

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
  character its key gives, and confirms each candidate with the pairing above. The next call may run under
  another layout, so nothing carries over.
- **A position that the layout does not know stays positional.** It collides only with the same position
  stroke, and the display shows its canonical text.
- **`Replace` removes the owner's claim in the owner's own spelling.** A command that holds `Ctrl+[Z]` loses
  that stroke, and not a character stroke it never held. A catalog default that the proposal spells another
  way, such as `Ctrl+W` against `Ctrl+[Z]`, is no exact shadow of the proposal, so the owner gives it up
  through an entry of its own.
- **The service answers a read-only query.** `GetLayoutCollisions()` returns each pair of published claims
  that collide under the current layout but are legal as spelled, as a `KeyBindingLayoutCollision` of two
  command ids and their two chords. It changes nothing and raises nothing, and the key binding editor shows
  each result as a warning, so a user who switches layouts sees which bindings now compete.
- **A layout change rewrites nothing.** A stored binding keeps its kind. A pair that a new layout makes
  collide is refused only when a user proposes it, reported as a warning by the query, and run by the dispatch
  rule until then.
- **An answer can depend on the session.** Where the source learns its layout from key presses, as [section
  3.1](KeyPositionEnginesDesign.md#31-avalonia) describes, `Validate` and `GetLayoutCollisions` answer with
  the places pressed so far.

### 2.6 Persistence

The override document stores a stroke as a key name and the names of its modifiers. A position stroke stores the
bracketed name, so `{ "key": "[W]", "modifiers": "Control" }` and `<Stroke Key="[W]" Modifiers="Control" />` are the
document forms of `Control+[W]`, and a main-row digit stores `[D1]`, the member name that a character stroke
stores as `D1`.

- **The codec reads the bracketed form strictly**: a bracket, the exact member name of a key of the position
  set, a bracket. A name that brackets any other key is skipped with the diagnostic of an invalid key name,
  and its binding with it.
- **The position set holds the US main-block keys with a printed character, and the extra key of 102-key and
  105-key keyboards.** Those keys are the letters `A` to `Z`, `D0` to `D9`, `Minus`, `Equals`, `LeftBracket`,
  `RightBracket`, `Backslash`, `Semicolon`, `Apostrophe`, `Grave`, `Comma`, `Period`, `Slash` and
  `IntlBackslash`.
- **A key that sits at no place of the US block has no position.** `Oem8`, the key that a UK layout gives the
  `Grave` position, is a character that layouts reach by position, so it is no place itself. `AbntC1` and the
  Japanese yen key have scan codes that no US key has, and `AbntC2` is a keypad key. Each of them is a
  character-only press, and a position binding cannot name them.
- **The schema version rises by one.** A reader of an earlier version finds no key named `[W]` and skips the
  binding. An entry whose bindings all fail to parse falls back to the catalog defaults, and a later remove or
  apply by that reader deletes or rewrites the entry, so the user's binding is lost and not only skipped.
- **A reader refuses a document of another version whole.** `KeyBindingService.CreateAsync` throws
  `InvalidDataException`, a reload answers `InvalidOverrides`, and `JsonKeyBindingOverrideStore` keeps the
  file as it is.
- **The package reads two versions.** It writes the current version and reads it and the version before it,
  because the service reads the form of that document too, including the number that it stores for the modifiers
  of a stroke, which it rewrites as names before it reads the strokes. The next write stamps the current version, and a version two or more below the current one is
  refused like any other.
- **The stores need no other change.** `JsonKeyBindingOverrideStore` persists the document as it is.

### 2.7 Display and the key binding editor

- **A position stroke shows what its key shows.** The display resolves the stroke to the character stroke of
  the key that the layout gives its place, and renders that stroke. On AZERTY `Control+[W]` shows `Ctrl+Z`, on
  QWERTZ it shows `Ctrl+W`, and a menu item therefore names the key to press and not a place the user must
  translate.
- **A letter and a main-row digit show their key name under every layout.** The text of a key is the same for
  a character stroke and a position stroke, so `[1]` on AZERTY shows `Ctrl+1`, as `Ctrl+1` by character does,
  and the cap that carries `&` is not named. The shortcut text of a platform menu names a key the same way.
- **A character stroke of a punctuation key shows the label of its cap.** The sample binding `Alt+Backslash`
  shows `Alt+^` on German, where the key that the platform calls `Backslash` is the `^` key, and the user
  presses the cap that reads `^`. A layout that has no label for the key leaves the profile text. The label
  wins over the profile's glyph and loses to a host label override.
- **A layout the formatter cannot read shows the canonical text.** A formatter built with no layout, or a
  position that the layout does not know, shows `Control+[W]`. The canonical `KeyDisplayTextFormatter` shows
  key names and never labels, so its text for a character stroke still parses back to it.
- **The formatter takes the layout from the service.** `IKeyDisplayTextFormatter` takes a `KeyLayout?` as a
  parameter of each method, and the service hands it the layout of the options source when it builds the
  display text.
- **A position stroke never reaches a formatter hook.** The base class keeps the overloads with no layout,
  which pass `null`. It resolves a position stroke to its character stroke first, or renders the bracketed
  text itself, so `GetStrokeText` and `GetKeyText` receive character strokes and the layout.
- **The WPF formatter reads the layout like the others.** `KeyGestureDisplayTextFormatter` resolves a position
  stroke before it builds the gesture, and it uses the layout label for a punctuation key where WPF's own key
  text would say `OemQuestion`.
- **The WPF memo keys on the label too.** The formatter adds the label to the key of its memo, because a memo
  keyed by key, modifiers and culture would serve the text of an earlier layout.
- **The editor marks a position binding.** The label alone cannot tell `Ctrl+Z` bound by character from the
  same cap bound by position, so the editor reads `KeyStroke.Kind` and adds its own marker, such as an icon or
  the words "key position". The formatter adds none, because a menu item has no use for it.
- **Typed text reads the canonical form.** The label `Z` that the editor shows parses as a character stroke,
  so a position binding is entered by capture or by typing the brackets. The round trip through display text
  holds for character strokes of letters and digits, and a position stroke round-trips through the canonical
  text and the document.
- **Capture records the reading the user asked for.** `KeyChordRecorder` takes a `KeyPress` and has a
  `StrokeKind` property, which the editor sets from a toggle such as "bind to the key position", and it
  records the matching reading.
- **A press without a position records its character stroke.** A press whose key has no position, such as
  `F5`, records its character stroke while the kind is `Position`, because no position stroke could name it.
  The Avalonia adapter gets a `Record` extension beside the WPF one.
