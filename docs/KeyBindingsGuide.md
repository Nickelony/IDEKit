# Key bindings guide

`Nickelony.Toolkit.KeyBindings` is the UI-framework-neutral keyboard shortcut system that binds keys to
command ids. It owns the key binding catalog, key bindings, persisted overrides,
validation, rebinding, and key dispatch, and it references no UI toolkit. Its only operating-system check is
`PrimaryModifierProfile.ForCurrentPlatform` and `KeyDisplayProfile.ForCurrentPlatform`, which a host may skip.

## The key model

- A binding is a `KeyChord`: an ordered sequence of one or more `KeyStroke` values, each carrying its own
  modifiers, so `Control+K, S` is two strokes (three physical key presses).
- A single stroke is a one-stroke chord, so a `KeyStroke` converts implicitly to a `KeyChord` and the
  single-key form is the common case.
- Construction requires at least one initialized stroke, so an empty chord is never built; the `default`
  value is the model's reserved "no chord" chord, and `IsInitialized` reports whether a chord carries
  strokes.
- A chord may repeat a stroke: `Control+K, Control+K` and `A, A, A` are chords, as in editors that bind them.
- A chord holds at most `KeyChord.MaxStrokeCount` strokes, so the constructor throws an `ArgumentException` for a
  longer sequence.
- `KeyStroke.ToString()` and `KeyChord.ToString()` render the canonical names (`Control+K, S`) that the default
  formatter renders, for a log line or a debugger, and they are empty for the `default` value. A window shows a
  chord through the host's own formatter.
- `KeyCode` owns its own dense numbering, starting at `1`; the `0` default is not a defined member. The
  numbering is part of the package contract, so a toolkit adapter translates through an explicit table rather
  than an integer cast.
- An adapter maps the keys its toolkit exposes and drops keys outside the model, such as modifier keys, lock
  keys, processing pseudo-keys, and double-byte IME keys.
- The `KeyCodeConversion` of each adapter does the mapping, and its `ToKeyCode` returns `null` for a dropped key, so a
  host that reads keys itself converts them the same way.
- Member names are the canonical serialized names: the physical key by its unshifted US character or
  position (`Slash`, `LeftBracket`, `IntlBackslash`), not the active layout's label.
- `KeyModifiers` is a flags enum. Its modifiers are `Control`, `Shift`, `Alt`, and `Meta`, each a single
  bit in a package-owned mask. They are the model's whole modifier vocabulary, and the display presets map
  them to desktop text.
- A command is named by a string id. The id compares ordinally and is the value a persisted override stores, so
  it stays stable across releases.

## Mouse and modifier gestures

A binding can name a press of a mouse button or the double tap of a modifier. Both are strokes of the key model, so they bind
through the same catalog, service, contexts and conflict rules as a key, persist in the same override document, and show in the
same display text. A gesture is a `KeyCode` member, and `KeyStroke.IsGesture` tells it from a key:

| Gesture | `KeyCode` | Written | Windows text |
| --- | --- | --- | --- |
| The left, middle, right, back and forward buttons | `MouseLeft`, `MouseMiddle`, `MouseRight`, `MouseBack`, `MouseForward` | `Control+MouseLeft` | `Ctrl+Click`, `Middle Click` |
| The second press of a quick left double click | `MouseLeftDouble` | `MouseLeftDouble` | `Double Click` |
| A modifier tapped twice | `ShiftDoubleTap`, `ControlDoubleTap`, `AltDoubleTap`, `MetaDoubleTap` | `ShiftDoubleTap` | `Double Shift` |

```csharp
var catalog = new KeyBindingCatalog(
[
    new KeyBindingDescriptor(
        "navigate.goToDefinition",
        KeyBindingRemappingPolicy.Remappable,
        new KeyStroke(KeyCode.F12, KeyModifiers.None),
        new KeyStroke(KeyCode.MouseMiddle, KeyModifiers.None)),

    new KeyBindingDescriptor(
        "view.commandPalette",
        KeyBindingRemappingPolicy.Remappable,
        new KeyStroke(KeyCode.ShiftDoubleTap, KeyModifiers.None)),
]);
```

- **A mouse button takes modifiers.** `new KeyStroke(KeyCode.MouseLeft, KeyModifiers.Control | KeyModifiers.Alt)` is a click with
  Control and Alt held. The double tap of a modifier is the modifier alone, so `KeyStroke` throws an `ArgumentException` when it
  gets modifiers with one, and the typed-text parser and the override document refuse such a stroke.
- **A gesture is a chord of one stroke.** `KeyChord` refuses a gesture beside another stroke, `KeyChord.TryParse` returns
  `false` for the text, and an override document that holds such a sequence logs the `InvalidGesture` warning and skips that
  binding. A gesture therefore never starts a sequence, and the dispatcher ends a chord in progress when a gesture arrives.
- **The rules of keys apply unchanged.** The same gesture in two co-active contexts is a conflict, in two contexts that exclude
  each other it is legal, a user can rebind a command to a gesture through `ApplyAsync`, and `Validate` reports what it would do.
- **Keymap presets stay host data.** The package names no command, so a host that offers a keymap (a set of keys and clicks for
  its own command ids) ships it as defaults of its descriptors or as an override document.

Each adapter turns its events into strokes, and the host dispatches them like any key press:

```csharp
// WPF: the preview events of the window that routes the keys.
var doubleTaps = new ModifierDoubleTapDetector();

PreviewKeyDown += (_, e) =>
{
    doubleTaps.HandleKeyDown(e);
    e.Handled |= dispatcher.HandleKeyDown(e, context: null) != KeyStrokeDispatchOutcome.NotHandled;
};

PreviewKeyUp += (_, e) =>
{
    if (doubleTaps.HandleKeyUp(e) is { } doubleTap)
        dispatcher.Dispatch(doubleTap, context: null);
};

PreviewMouseDown += (_, e) =>
{
    doubleTaps.HandleOtherInput();
    e.Handled |= dispatcher.HandleMouseDown(e, context: null) != KeyStrokeDispatchOutcome.NotHandled;
};
```

- **A press converts as the adapter says.** `ToKeyStroke` of `MouseButtonEventArgs` (WPF) and of `PointerPressedEventArgs`
  (Avalonia) names the button that went down, the modifiers held and, for the left button, the click count: `MouseLeft` for the
  first click, `MouseLeftDouble` for the second of a quick double click and none for a third. The other buttons report
  their own code whatever the count, and a touch or a pen is no mouse press. `HandleMouseDown` and `HandlePointerPressed` dispatch the
  converted stroke. A host that dispatches in the tunneling phase marks the event handled for `Dispatched` when the control
  under the pointer must not act on the press. A command that acts at the pointer needs the control to place the caret first,
  and the runner starts a command at once on the thread of its dispatcher, so such a host dispatches as the press bubbles, as
  the sample does.
- **A double tap is two clean taps.** `ModifierDoubleTapDetector` raises the stroke at the second release when both releases
  come within `Window` (half a second by default) and nothing came between the taps: no other key, no mouse press and no second
  modifier. A modifier used with another key, as in `Shift+A` or `Shift+Click`, is no tap, so typing capitals cannot raise
  `ShiftDoubleTap`. Feed it every key event of the window, handled or not, and every mouse press through `HandleOtherInput`.
  Every key event also tells it which modifiers are held, so a release that a popup swallowed, as the popup of Ctrl+G does, leaves
  no modifier stuck. It is not thread-safe, because the host feeds it from its input thread.
- **The display text names the gesture as the platform does.** The Windows and Linux presets write `Click`, `Middle Click`,
  `Double Click` and `Double Shift`, the macOS preset writes `⇧⇧` and `⌘Click`, and the neutral profile writes the member names.
  `KeyDisplayProfile.CreateParser` reads every text back. `KeyGestureDisplayTextFormatter` of the WPF package, which renders
  strokes through WPF key gestures, writes a gesture with the Windows text.
- **A gesture has no key.** `KeyCodeConversion.ToWpfKey` throws for it, and `KeyCodeConversion.ToKeyCode` never returns it.
  `KeyCodeConversion.ToModifier` converts either side of a modifier key to the modifier, for a host that feeds the detector itself.

## Key positions

A stroke names its key by character or by position, so a shortcut named after a letter follows the keyboard
layout and a spatial one, such as WASD, stays under the same fingers on every layout. The [key position
design](KeyPositionDesign.md) gives the reasoning behind each rule below.

| The shortcut | Example | It follows |
| --- | --- | --- |
| A letter that the user reads off the key | `Ctrl+Z` for undo | The character: the key that the layout labels Z. |
| A place that the hands remember | WASD, the number row | The position: the key at that place on every layout. |

- **The kind of a stroke is `KeyStroke.Kind`.** `KeyStrokeKind.Character` is the default. A stroke of kind
  `KeyStrokeKind.Position` names the key that US QWERTY has at the place of the pressed key, as the `code` of
  a browser keyboard event does, so `new KeyStroke(KeyCode.W, KeyModifiers.None, KeyStrokeKind.Position)`
  names the place that US QWERTY labels W.
- **A stroke by position names a key of the position set.** The set holds the letters, the main-row digits,
  the punctuation keys of the main block and `IntlBackslash`. The constructor refuses any other key, because a
  function key, an arrow, Enter, a keypad key, a media key and a gesture are the same key on every layout, and
  so are `Oem8`, `AbntC1` and `AbntC2`, which sit at no place of the US block.
- **Equality compares the kind.** `Control+W` and `Control+[W]` are two strokes, and a chord may mix kinds,
  such as `Control+K, [W]`.
- **The text wraps a position in brackets.** `Control+[W]`, `[1]` and `Alt+[LeftBracket]` are what `ToString`
  writes and `KeyStroke.TryParse` reads. Only a whole canonical name counts inside the brackets, never a label
  of a display profile or an alias, so `[Comma]` is a position and `[,]` is not. The numeral of a main-row
  digit and its member name read as one key, and case is ignored.
- **A key press carries both readings.** A `KeyPress` holds the key that the layout reported, the position and
  the modifiers of one input event, and `IKeyBindingDispatcher.Dispatch` takes it. A `KeyStroke` converts to a
  press implicitly, so a host that dispatches a stroke compiles as it did. A press may have a position and no
  key, as the press of a dead key does, so a binding by position can still name it.

### Matching a press

A press reads as a stroke by character and, when its key has a place, as a stroke by position. The dispatcher
settles one reading per press, so a pending chord is always one chord and never a set of live readings.

1. The dispatcher probes the claims of the active context first, then the always-active claims. A press with
   no context probes the always-active claims alone.
2. Within a tier it probes the reading by character before the reading by position.
3. A probe that completes a bound chord of a command that can run dispatches it. Otherwise, a probe that is a
   strict prefix of such a chord becomes the pending chord.
4. When no probe settles, the call drops the buffer and reports `Abandoned` if a chord was buffered, otherwise
   `NotHandled`.

A binding of the active context therefore beats an always-active binding of the other kind of stroke, and
where both readings of one press are bound in one tier, the binding by character runs. `PendingChord` shows
the readings that settled. `IKeyBindingResolver` answers about one `KeyBindingTier` at a time, so a host that
implements it for itself answers the context tier and the always-active tier.

### Layouts and conflicts

A `KeyLayout` maps each place to the key that the active keyboard layout gives it and each punctuation key to
the label of its cap, and an `IKeyLayoutSource` supplies the layout that is active now.
`KeyBindingServiceOptions.LayoutSource` takes a source. A service with no source reads `KeyLayout.UsQwerty`,
under which a place names its own key. When the source raises `Changed`, the service builds its display text
again and raises `BindingsChanged` for every command. It rewrites no binding and touches no store, and a
source that outlives the service does not keep it alive.

Two chords collide when their strokes pair up one to one and every pair names the same key with the same
modifiers:

| The two strokes | They name the same key when |
| --- | --- |
| Both by character | The keys are equal. |
| Both by position | The places are equal. |
| One of each | The layout gives the place the key of the stroke by character. |

- **`Validate` and `ApplyAsync` read the current layout.** The place `Z` holds `Z` on QWERTY, `W` on AZERTY
  and `Y` on QWERTZ, so `Control+[Z]` collides with `Control+Z` on QWERTY only, with `Control+W` on AZERTY
  only and with `Control+Y` on QWERTZ only. A prefix relationship pairs the strokes the same way.
- **The catalog is checked under US QWERTY.** A default `Control+[K]` beside `Control+K` is refused, because
  the catalog ships to every layout and must not rely on the tie-break of the dispatcher.
- **The map build reads no layout.** A document loads the same under every layout, so a document written under
  QWERTZ does not fail to load under QWERTY.
- **`Replace` removes the claim of the owner as the owner spells it.** A command that holds `Control+[Z]`
  loses that stroke and not a stroke by character that it never held.
- **`GetLayoutCollisions` lists the pairs that only the layout makes collide.** Each
  `KeyBindingLayoutCollision` names two commands and their two chords. The query changes and raises nothing,
  and a key binding editor shows each result as a warning, so a user who switches layouts sees which bindings
  now compete.
- **A layout change rewrites nothing.** A stored binding keeps its kind, and a pair that a new layout makes
  collide is refused only when a user proposes it.

### Reading a press in an adapter

`HandleKeyDown` of each adapter converts the event with `ToKeyPress`, so a host that calls it writes no
conversion code, and a host that dispatches events of its own calls `ToKeyPress` itself.

- **WPF reads the place from the scan code.** WPF reports a virtual key and no scan code, so the adapter takes
  the scan code from the keyboard message that WPF is routing and, for an event that no message started,
  derives it from the virtual key under the layout of the UI thread. An extended scan code, as the arrow keys
  have, names no place, and neither does a scan code outside the position set.
- **Avalonia reads `KeyEventArgs.PhysicalKey`.** It follows the W3C codes whatever the layout, and
  `PhysicalKey.None`, `IntlRo` and `IntlYen` name no place.
- **A dead key and an IME press carry the place alone.** Neither has a key of the model, so only a binding by
  position names it. An IME press dispatches only while a modifier other than Shift is held, because an
  unmodified key during a composition belongs to the IME.
- **`KeyLayoutSource` supplies the layout.** Create one on the UI thread over the window that routes the key
  presses, pass it as `KeyBindingServiceOptions.LayoutSource` and dispose it with the window. On Windows the
  adapters read the layout of the UI thread from the operating system, and read it again when its handle
  changes. On macOS and Linux the Avalonia source learns the layout from the unmodified presses of its window:
  a place it has not seen answers `null`, so `Validate` and `GetLayoutCollisions` know only the places pressed
  so far, and a label it learned reaches a menu at its next rebuild. The service takes its source when it is
  created, so a host that creates the service before its window, as [`SampleKeyBindings`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Keys/SampleKeyBindings.cs)
  does, passes a source of its own that forwards to the `KeyLayoutSource` once the window exists.

## Typed input

`KeyChord.TryParse` and `KeyStroke.TryParse` read text a user typed, so a shortcut editor can turn input into a
chord and render it back with the configured formatter.

- A stroke is a `KeyCode` member name with optional modifiers joined by `+`; strokes are separated by a
  space, a tab, or a comma, and a run of separators (a double space, a trailing comma) is tolerated.
- Matching is case-insensitive and whitespace around `+` is ignored; a repeated modifier is tolerated, and a
  modifier must precede the key.
- The modifiers accept the member names, the `ctrl` alias for `Control`, and the aliases `cmd`, `command`,
  `super`, `win`, and `windows` for `Meta`. The main-row digits are accepted as `0`-`9` and `D0`-`D9`. Aliases
  are accepted for typed input only and are never emitted.
- Text that names no key, names two keys in one stroke, or orders a modifier after the key is invalid. A chord
  may repeat a stroke, so `Ctrl+K Ctrl+K` and `A A A` parse, but text of more than `KeyChord.MaxStrokeCount`
  strokes does not.

The grammar is a superset of the output of `KeyDisplayTextFormatter.Default`, so `Control+K, S` round-trips through
its `GetDisplayText` and back. It is an input grammar only: the persisted override format keeps its own strict
parser, so tolerating typed input does not loosen what a stored document may contain.

### Reading the text of a profile

A `DesktopKeyDisplayTextFormatter` renders keypad keys as `NumPad 0` or `Num 0`, a platform profile renders `Esc`
and `/`, and the macOS profile joins glyph modifiers without a separator (`⇧⌘Z`). `KeyDisplayProfile.CreateParser` returns a `KeyTextParser` that reads that text, so a
shortcut editor can feed the displayed text back:

```csharp
KeyTextParser parser = KeyDisplayProfile.MacOS.CreateParser();

parser.TryParseStroke("⇧⌘Z", out KeyStroke stroke);     // Shift+Meta+Z
parser.TryParseChord("⌘K ⌘S", out KeyChord chord);       // two strokes, though the separator is a space
```

- **The profile adds to the canonical grammar.** A parser over a profile reads the profile's labels and the canonical
  names, and a label of the profile wins where both spell the same text: the macOS `Delete` is the Backspace key
  there, while the canonical `Delete` is the Delete key.
- **One text names one key.** `CreateParser` throws `InvalidOperationException` and names both keys when two keys
  render the same text without regard to case, such as the keypad and the main-row zero over an empty keypad prefix,
  and the same holds for two modifiers. The text could not read back as either, so the profile is the defect.
- **A label may hold a space.** `Num 0`, `Page Up` and `Forward Delete` are single keys, so the parser tries each label
  that fits and keeps the reading that consumes the whole text. A key whose label is a separator, such as the comma of
  a platform profile, is read as a key where a stroke is expected.
- **A glyph needs no separator, a word does.** `⌘S` is one stroke, and `Ctrl+S` needs its `+`.
- **A host changes the alias set without a package change.** `WithModifierAlias`, `WithoutModifierAlias`,
  `WithKeyAlias` and `WithoutKeyAlias` return a copy, so `KeyTextParser.Canonical.WithModifierAlias("option", KeyModifiers.Alt)`
  reads `Option+S` and `KeyTextParser.Canonical.WithoutModifierAlias("win")` stops reading `Win+S`.
- **`KeyStroke.TryParse` and `KeyChord.TryParse` are the canonical case.** They call `KeyTextParser.Canonical`, so their
  grammar is the one listed above.

A parser reads the labels of its profile when `CreateParser` creates it, so a host whose labels follow a language creates it
again after a language switch.

## Commands and platform defaults

The key bindings of a command are described by a `KeyBindingDescriptor`: its `CommandId`, a
`KeyBindingRemappingPolicy`, its default bindings, and an optional context token. The descriptor carries no display
text: a command palette, a menu or a tooltip shows the title and the category that the host keeps for the command,
joined to the descriptor by `CommandId`. The catalog rejects a `CommandId` that two descriptors share, and the
descriptor rejects an empty or whitespace-only id.

A host authors a primary default binding once and resolves it against the platform's primary shortcut modifier -
Control on Windows and Linux, Command (`Meta`) on macOS - through a `PrimaryModifierProfile`. The host picks that
profile for the catalog and a `KeyDisplayProfile` of the same platform for the display formatter:

```csharp
PrimaryModifierProfile primary = PrimaryModifierProfile.ForCurrentPlatform;

var catalog = new KeyBindingCatalog(
[
	new KeyBindingDescriptor(
		"Save",
		KeyBindingRemappingPolicy.Remappable,
		primary.Stroke(KeyCode.S)),
	new KeyBindingDescriptor(
		"SaveAll",
		KeyBindingRemappingPolicy.Remappable,
		primary.Stroke(KeyCode.S, KeyModifiers.Shift))
]);

KeyBindingService service = await KeyBindingService.CreateAsync(
	catalog,
	overridesStore,
	new KeyBindingServiceOptions { DisplayTextFormatter = new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.ForCurrentPlatform) });
```

The `Windows` and `Linux` presets of `PrimaryModifierProfile` name Control and its `MacOS` preset names Meta. `Stroke`
builds a `<primary>+<key>` stroke with any additional modifiers combined in. The `Windows`, `Linux` and `MacOS` presets
of `KeyDisplayProfile` carry the display text of their platform, and its `Default` carries the canonical neutral labels.
The presets carry no operating-system check, so the platform choice stays with the host: `ForCurrentPlatform` picks the
preset of the running system, and a host that targets another platform names its preset in both profiles.

A binding that is not primary-relative is declared with an ordinary `KeyStroke` or `KeyChord`, so a genuine
Control shortcut on macOS is expressed unambiguously.

A command palette lists the commands of a `Nickelony.Toolkit.Commands` catalog and shows the shortcut of each one that
this service holds. The palette package references no key-binding package, so the host passes the shortcut as a
delegate by command id, and a command with no binding shows none:

```csharp
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.QuickPick.Commands;

// commands is the ICommandCatalog of the host, and service is the KeyBindingService built above.
var palette = new CommandQuickPickProvider(
    new CommandRunner(commands),
    new CommandQuickPickHooks { GetShortcutText = descriptor => service.GetDisplayText(descriptor.Id) });
```

The [quick pick guide](QuickPickGuide.md#the-command-palette) says which commands the palette lists and how it runs one.

## Overrides, precedence, and contexts

### Overrides and precedence

An override entry replaces its command's catalog defaults; an empty binding list explicitly unbinds the
command.

An override binding takes precedence over another command's catalog default for the same chord in the override's
context. The default stays stored but is shadowed until the override is removed, and `ResetAsync` and `ResetAllAsync`
remove overrides, which restores it.
`GetBindings` reports the bindings that currently dispatch to a command, so a shadowed default is omitted
while its shadowing override exists in that context.

An override may shadow only a remappable command's default, and the [context rules](#contexts) limit which
contexts it shadows the default in. A loaded document obeys the same rules, including when a preserved
entry's command becomes cataloged, so a document can never win a chord the catalog refuses to give it.

`KeyBindingService.CreateAsync` throws `InvalidOperationException` when a loaded document cannot be
applied:

- The document has two entries for one command.
- Two entries claim the same chord in co-active contexts.
- The document binds a chord that an unremappable command owns.
- Two chords in a co-active context make one a strict prefix of the other.
- A claim leaves a context-scoped command unreachable.

`KeyBindingService.Create` checks a document the same way and never calls the store, so it also serves a host that
composes the service synchronously, such as a dependency-injection factory, with a document it read through a path of
its own. A host that lets users hand-edit the document recovers from a rejection with it: the service starts from an
empty document with the catalog defaults, and every later rebinding still saves through the store it was given:

```csharp
KeyBindingService service;

try
{
	service = await KeyBindingService.CreateAsync(catalog, store);
}
catch (Exception exception) when (exception is InvalidDataException or ArgumentException or NotSupportedException or InvalidOperationException)
{
	log.Warning(exception.Message);
	service = KeyBindingService.Create(catalog, store, new KeyBindingOverrides());
}
```

A store that refuses to replace a document it could not read, as `JsonKeyBindingOverrideStore` does, answers those
saves with `PersistenceFailed` until the user fixes the file, which the [settings guide](SettingsGuide.md#adapters)
owns.

`Validate` returns the `KeyBindingOutcome` for a proposed binding set without changing state. `ApplyAsync` stores
the set as an override, persists it through the overrides store, and publishes the rebuilt runtime maps. Under
the default `KeyBindingConflictPolicy.Reject`, any conflict is refused.

`KeyBindingConflictPolicy.Replace` lets the proposal take precedence over remappable commands. A conflicting
catalog default is shadowed, and a conflicting binding is removed from the other command's stored override
entry, which is deleted when it empties. A conflict with a `HostManaged` or `HostReserved` command is rejected
under either policy.

`HostManaged` lets a host supply a per-installation binding through persisted settings while users may not
rebind it, so a loaded override is honored even though a proposal is refused. `HostReserved` commands are
fully host-owned and additionally ignore every loaded override.

`ResetAsync` removes one command's override and `ResetAllAsync` removes every cataloged command's. Neither takes a
conflict policy, but each validates the state it produces:

- A restored default that collides with another command's binding or with a preserved entry is refused as
  `Conflict` (or `PrefixConflict`), and the state does not change.
- A restored default that another command's override legally shadows is restored and stays shadowed, so the
  reset reports `Succeeded` and the command can end up with no dispatching binding.

A chord that is a strict prefix of another bound chord is a declaration error rather than a competing claim:
the shorter chord always resolves first, so the longer one could never dispatch. That is reported as
`KeyBindingOutcome.PrefixConflict`, and `Replace` deliberately does not resolve it - silently removing the
other command's binding to "fix" it would be wrong.

An unbound stroke shared as the prefix of several chords is legal: that is the point of chords. A repeated
stroke follows the same rules by position: with `Control+K, Control+K` bound, `Control+K` alone is a
prefix of it, so binding `Control+K` to a command is a `PrefixConflict`, while `Control+K, S` beside it is legal.
`A, A` and `A, A, A` conflict for the same reason.

### Former command ids

An override stores the id of its command, so renaming a command would strand the keys a user chose. A descriptor lists the ids
the command had before, and the service reads the override entry of a former id as the entry of the current id:

```csharp
var renamed = new KeyBindingCatalog(
[
    new KeyBindingDescriptor("editor.save", KeyBindingRemappingPolicy.Remappable, primary.Stroke(KeyCode.S))
    {
        FormerCommandIds = ["file.save"],
    },
]);
```

- **The entry moves when the document loads.** `KeyBindingService.CreateAsync`, `Create` and `ReloadAsync` rename the entries
  they read, so a user's `file.save` override binds `editor.save` at once, and the next save writes it under `editor.save`.
  The document the host passed stays as it was, and the store keeps the old id until that save.
- **The current id wins.** When a document holds an entry for the current id and one for a former id, the service takes the
  current one, and among former ids the first one the descriptor lists.
- **An unknown id stays unknown.** An entry that names neither an id nor a former id is still preserved with the warning of
  an unknown command.
- **Calls take the current id.** `GetBindings`, `ApplyAsync` and the other members find a command by its current id only, so a
  call under a former id is `KeyBindingOutcome.UnknownCommand`.
- **The catalog refuses an ambiguous id.** The constructor throws when a former id is the id of another command or a former id
  of one. [`CommandDescriptor.FormerIds`](CommandsSurfacesGuide.md#renaming-and-finding-commands) lists the same ids on the command
  side, and the host declares both because `Commands` and `KeyBindings` reference neither the other.

### Contexts

A command's bindings can be scoped to a context token: an opaque, host-authored string that names a mutually
exclusive state of the host, such as one of an editor's view modes. The token is declared on the catalog
descriptor and never persisted, so an override keeps working regardless of the active token.

```csharp
var extrude = new KeyBindingDescriptor(
    "edit.extrude",
    KeyBindingRemappingPolicy.Remappable,
    new KeyStroke(KeyCode.E, KeyModifiers.None)) { Context = "geometry" };
```

A second command can bind `E` in `"texture"` mode, so one catalog, one service and one dispatcher serve both modes, and
the host passes the token of its active mode with each stroke.

- `null` is the only always-active token, which is the default and where bindings shared by every mode belong,
  for example `Ctrl+S`. An empty or whitespace-only token cannot be declared (the catalog rejects it), so
  a lookup with one resolves only the always-active bindings.
- The host guarantees that at most one token is active at a time, and publishes it when it dispatches a
  stroke. A host with no contexts passes `null` everywhere.
- `Contexts` lists the declared tokens, so the host can fail fast on a typo instead of silently falling back
  to the always-active bindings. The comparison is ordinal.
- Two bindings conflict when their contexts can be active at the same time: the same token, or either
  `null`. The same chord may therefore be bound in geometry mode and in texture mode, while a catalog that
  declares one chord for a context-scoped and an always-active command is rejected.

A lookup probes the active token first and the always-active context second, and an override follows that order: a
context-scoped override shadows a remappable always-active default only in its own context, and an always-active
override never displaces a context-scoped binding. The
[context-token design](KeyBindingContextDesign.md#22-precedence-and-lookup) states the rule and why.

The strokes buffered at the start of a chord belong to the context it was started in, so a token change
between strokes abandons the buffer and the next stroke starts a fresh chord.

The full model, its conflict table, and the rejected alternatives are in the
[context-token design](KeyBindingContextDesign.md).

## Persistence

The library never reads or writes files. A host implements `IKeyBindingOverrideStore` and passes it to the
service: `LoadAsync` supplies the initial overrides once, when `KeyBindingService.CreateAsync` creates the
service (`KeyBindingService.Create` takes a document the host already holds instead), and `SaveAsync` receives every
committed mutation as a snapshot to persist. Both members are
asynchronous, so a store can write through a file, a network or a database without blocking the input thread.
The service runs one mutation at a time, so a store never sees two saves at once and needs no lock of its own.
A host that keeps the overrides in a JSON file takes `JsonKeyBindingOverrideStore` of
`Nickelony.Toolkit.Settings.KeyBindings`, which replaces the file atomically and never overwrites a file it could not
read, as the [settings guide](SettingsGuide.md#adapters) says.

The service keeps its own copy of the runtime state, so the instances the store returns and receives are
never mutated by the library, and the file format stays a host decision.

```csharp
sealed class SettingsOverridesStore : IKeyBindingOverrideStore
{
	// _settings is the host's own settings object.
	public Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken)
		=> Task.FromResult(_settings.KeyBindings ??= new KeyBindingOverrides());

	public async Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken)
	{
		_settings.KeyBindings = snapshot;
		return await _settings.TrySaveAsync(cancellationToken);
	}
}
```

The model is serialization-ready for both formats with one vocabulary. `KeyBindingOverrides.CurrentVersion`
is the schema version this package writes, and the service reads that version and the one before it, which holds no
binding by position. A document with any other version is rejected rather than tolerated:
`KeyBindingService.CreateAsync` throws `NotSupportedException`. The version rose when a binding by position became
storable, because a reader of an earlier build skips a binding whose key it does not know and could then delete or
rewrite its entry. The samples below show the version as an example value; read it from `CurrentVersion` instead of
copying it.

XML uses the `Version` attribute, `<Command>` elements, `<Binding>` elements that hold one or more
`<Stroke>` elements, and the `Id`/`Key`/`Modifiers` attributes:

```xml
<KeyBindingOverrides Version="4">
  <Command Id="Save">
    <Binding>
      <Stroke Key="K" Modifiers="2" />
      <Stroke Key="S" Modifiers="2" />
    </Binding>
  </Command>
</KeyBindingOverrides>
```

JSON uses the members `version`, `commands`, `id`, `bindings`, `strokes`, `key`, and `modifiers`:

```json
{
  "version": 4,
  "commands": [
    {
      "id": "Save",
      "bindings": [
        { "strokes": [ { "key": "K", "modifiers": 2 }, { "key": "S", "modifiers": 2 } ] }
      ]
    }
  ]
}
```

Either format, or both, can be used. A binding nests its strokes because a binding is an ordered chord, and
`Modifiers` stays a number because the schema stores the flag combination as one in both formats, so the
`KeyModifiers` numbering is a host-facing contract.

Loading accepts only exact canonical `KeyCode` member names: numeric strings and foreign alias names such as
`Oem1`, `Next`, or `Snapshot` are ignored. A stroke that cannot be parsed is skipped with a diagnostic, and a
binding with a skipped stroke is skipped whole, because a chord with a missing stroke is not the declared
chord. An entry whose bindings are all skipped falls back to its command's catalog defaults,
unlike an entry with an empty binding list, which unbinds the command.

A binding may repeat a stroke: two identical `<Stroke>` elements, or two identical entries of `strokes`, load as
the chord `Control+K, Control+K`.

A stroke by position stores its member name in brackets, so `{ "key": "[W]", "modifiers": 2 }` and
`<Stroke Key="[W]" Modifiers="2" />` are the document forms of `Control+[W]`, and a main-row digit stores `[D1]`.
The reading is strict: a bracket, the exact member name of a key of the position set, and a bracket. A name that
brackets any other key is skipped with the diagnostic of an invalid key name, and its binding with it.

Entries whose command id is not cataloged are ignored with a log entry and are preserved in the
snapshots the service writes. A mutation is refused when it would introduce a claim that collides with a
preserved entry, because a later run that catalogs the command would then reject the document; the writer
therefore never produces a document the loader refuses.

`Entries` and its nested collections are mutable `List<T>` properties with public setters so the model can
round-trip through `System.Xml.Serialization` and `System.Text.Json`; this is the deliberate exception to
the package rule that a public payload collection is typed `IReadOnlyList<T>`. A `KeyBindingOverrideEntry` holds
`KeyBindingOverrideChord` bindings, and a chord holds `KeyBindingOverrideStroke` strokes, each with a `KeyName` and a
numeric `Modifiers`. The entry types live in the `Nickelony.Toolkit.KeyBindings.OverrideEntries` namespace, which code
that reads or edits an entry imports.

`ApplyAsync`, `ResetAsync`, and `ResetAllAsync` await `SaveAsync` before they publish the rebuilt maps, so the next
key-down uses the new bindings. When `SaveAsync` returns `false`, the call returns
`KeyBindingOutcome.PersistenceFailed` and publishes nothing. A canceled token ends the call as
`KeyBindingOutcome.Canceled`, also when the store throws `OperationCanceledException`, and changes nothing.

The service persists before it publishes, so a store that writes the snapshot and then throws leaves the
persisted document ahead of the runtime state; that divergence is not repaired and is reconciled the next
time the service is created. A store that must not diverge makes `SaveAsync` atomic and reports failure by
returning `false`.

## Display text

`KeyBindingService` renders display text through an `IKeyDisplayTextFormatter`. The package
default is `KeyDisplayTextFormatter`, which renders the canonical member names (`Control+Shift+S`,
`Meta+Enter`, `Slash`) and carries no desktop conventions, so every host gets predictable text until it opts
in.

It renders the modifier order `Control`, `Shift`, `Alt`, `Meta` with `+` between modifiers, joins a chord's
stroke texts with `, `, and joins a command's several bindings with ` / ` in stored order.

`DesktopKeyDisplayTextFormatter` renders the text of a `KeyDisplayProfile` and carries no toolkit
dependency. A host assigns `new DesktopKeyDisplayTextFormatter(profile)` to
`KeyBindingServiceOptions.DisplayTextFormatter`, with the display profile of the platform it picked for its catalog. The
presets carry no operating-system check, because the host chooses the platform.

`KeyDisplayProfile.Default` renders the neutral labels (`Control`, `Meta`, `NumPad `), and a host can adjust
one label from a preset (`KeyDisplayProfile.Windows with { MetaLabel = "Cmd" }`). The members of `KeyDisplayProfile`
document the values each accepts and how profiles compare. The numeric keypad is where `Default` and
`KeyDisplayTextFormatter` differ: the formatter renders the member name (`NumPad0`, `Add`), and a profile renders its
`NumPadPrefix` and the symbol (`NumPad 0`, `NumPad +`).

### Positions and labels

`IKeyDisplayTextFormatter` takes the `KeyLayout?` that the service reads from its layout source, and the
formatter shows what the user presses:

- **A stroke by position shows what its key shows.** The formatter resolves it to the stroke by character of
  the key that the layout gives its place, so `Control+[W]` shows `Ctrl+Z` on AZERTY and `Ctrl+W` on QWERTZ. A
  menu item therefore names the key to press and not a place that the user must translate.
- **A letter and a main-row digit show their key name under every layout.** `[1]` on AZERTY shows `Ctrl+1`, as
  `Ctrl+1` by character does, and the cap that carries `&` is not named.
- **A punctuation key shows the label of its cap.** `DesktopKeyDisplayTextFormatter` shows `Alt+^` for the
  binding `Alt+Backslash` on a German layout, where the key that the platform calls `Backslash` is the `^`
  key. The label wins over the glyph of the profile and loses to `KeyLabelOverride`, and a layout with no
  label for the key leaves the text of the profile.
- **A layout that the formatter cannot read shows the canonical text.** Without a layout, or for a place that
  the layout does not know, a stroke by position shows `Control+[W]`. `KeyDisplayTextFormatter` shows key
  names and never labels, so its text for a stroke by character parses back to it.
- **A hook never receives a stroke by position.** `GetStrokeText` and `GetKeyText` receive strokes by
  character and the layout, because the base class resolves a position first. The base class keeps the
  overloads of `GetDisplayText` that take no layout and pass `null`.
- **Typed text reads the canonical form.** The label `Z` that an editor shows parses as a stroke by character,
  so a binding by position is typed with its brackets.

### Localized labels

The presets render the English labels of the US layout. A host that localizes the key names puts the localization
behind two delegates of the profile, `KeyLabelOverride` for a key and `ModifierLabelOverride` for a modifier. Each
answers the text, or `null` to keep the built-in label, and the profile references no localization package:

```csharp
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.Localization;

KeyDisplayProfile profile = KeyDisplayProfile.ForCurrentPlatform with
{
    KeyLabelOverride = key => localizer.TryGetValue($"Keys.{key}", out string? label) ? label : null,
    ModifierLabelOverride = modifier => localizer.TryGetValue($"Modifiers.{modifier}", out string? label) ? label : null,
};

var options = new KeyBindingServiceOptions { DisplayTextFormatter = new DesktopKeyDisplayTextFormatter(profile) };
```

- **The delegates are asked at each render**, so the same profile follows a language switch. The service formats its
  display text when it publishes the bindings, so the host calls `ReloadAsync` after `localizer.LoadLanguage`, and the
  shortcut text refreshes with a `BindingsChanged` for all commands.
- **A key or a modifier the localizer lacks keeps the built-in label** when the delegate answers `null`, so a language
  can translate only the keys that differ.
- **The default keeps the US labels**, because the delegates are `null` unless the host sets them.

The same modifiers are named differently by each platform:

| Modifier | `KeyModifiers` | Windows / Linux preset | macOS preset |
|---|---|---|---|
| Control | `Control` | `Ctrl` | `⌃` |
| Shift | `Shift` | `Shift` | `⇧` |
| Alt (Option on macOS) | `Alt` | `Alt` | `⌥` |
| The operating-system key | `Meta` | `Win` (Windows), `Super` (Linux) | `⌘` (Command) |

The numeric keypad's digit and operator keys render as the profile's `NumPadPrefix` followed by the
symbol, so one value relabels them all, for example
`KeyDisplayProfile.Windows with { NumPadPrefix = "Keypad " }`. A `KeyTextOverrides` entry replaces
one key's whole text. macOS uses glyph labels with no modifier separator and a single space between a chord's
strokes.

A formatter that only relabels the keys and modifiers, or changes the order or the separators, derives from
`KeyDisplayTextFormatter` and overrides its text hooks. A formatter that renders through a toolkit converter
overrides `GetStrokeText` and keeps the base's stroke sequencing and uninitialized-stroke guard.

A host that wants localized or toolkit-specific text supplies its own formatter through
`KeyBindingServiceOptions.DisplayTextFormatter`; the WPF package ships `KeyGestureDisplayTextFormatter`.

### Capturing a shortcut

The "define keybinding" box of a shortcut editor feeds each key-down event to a `KeyChordRecorder`. The recorder
ignores an auto-repeat, a press of a modifier alone, an IME event and a key that cannot be bound; it treats Escape
pressed alone as a cancel; and it keeps the other strokes in `Draft`, up to `KeyChord.MaxStrokeCount`. `HeldModifiers`
follows the modifiers held after the latest event, so the box shows the draft followed by the modifiers held for the
next stroke.

```csharp
private readonly KeyChordRecorder _recorder = new();

// Subscribed with captureBox.PreviewKeyDown += HandleCaptureKeyDown on WPF.
private void HandleCaptureKeyDown(object sender, KeyEventArgs e)
{
	if (_recorder.Record(e) is KeyChordRecordOutcome.Canceled)
		CloseCaptureBox();
	else
		ShowDraft(_recorder.Draft, _recorder.HeldModifiers);
}

// The host decides when the chord is complete, such as an Enter button or a pause, then validates and applies it.
private Task<KeyBindingOutcome> CommitAsync(string commandId) => _service.ApplyAsync(commandId, [_recorder.Draft]);
```

`Record(KeyEventArgs)` of `KeyChordRecorderExtensions`, which the adapters ship, reads the press and the held
modifiers of the event and marks the event handled, so no key types into the box, except Tab. The WPF overload also reads
the auto-repeat flag of the event, and the Avalonia overload takes an optional `KeyRepeatGate` because
Avalonia reports none. The recorder itself takes a `KeyPress`, the modifiers and the repeat flag as values, so
a host on another toolkit feeds it from its own events.

The box does not trap the keyboard: Tab and Shift+Tab return `KeyChordRecordOutcome.PassedOn`, the extension leaves the
event unhandled, and the focus moves on. A host on another toolkit leaves the event unhandled on `PassedOn` too. Tab
with Control, Alt or Meta is recorded, so Ctrl+Tab stays bindable. A host that binds plain Tab sets
`KeyChordRecorder.RecordsPlainTab`; the box then holds the focus against Tab, and Escape and the host's own buttons
are the way out.

`StrokeKind` decides which reading of a press the recorder keeps, and an editor sets it from a toggle such as
"bind to the key position". With `KeyStrokeKind.Character`, the default, the recorder keeps the stroke by
character and ignores a press that has no key, such as a dead key. With `KeyStrokeKind.Position` it keeps the
stroke by position, and a press whose key has no place, such as `F5`, records its stroke by character because
no stroke by position could name it.

### Reloading an edited document

A host that watches its settings document calls `ReloadAsync` when the file changes. The service reads the store
again, checks the document as `CreateAsync` does, publishes it as one change and raises `BindingsChanged` with
`AffectsAllCommands`, so the subscribers of the event stay. A document that cannot be applied ends the call as
`KeyBindingOutcome.InvalidOverrides` and leaves the bindings as they were, and so does a store that throws
`InvalidDataException` because it cannot read its document at all, such as a file that is not valid JSON. The reload
writes nothing back. A store that throws any other exception propagates it.

### Skipping an apply that changes nothing

`ApplyAsync` writes an override entry and raises `BindingsChanged` for every accepted set, even one that equals the
current bindings. A host whose binding loop applies the current set again sets
`KeyBindingServiceOptions.SuppressUnchangedApply`. An apply that then changes no binding returns `Succeeded`, writes
nothing and raises nothing, and it leaves no override entry behind even when the set equals the catalog defaults.

## Shortcut editor

A shortcut editor parses the typed text, validates the proposal, applies it, and refreshes the shortcut text
it shows:

```csharp
private void OnShortcutTyped(IKeyBindingService service, string commandId, string typedText)
{
	if (!KeyChord.TryParse(typedText, out KeyChord chord))
	{
		ShowError("The text is not a valid shortcut.");
		return;
	}

	KeyBindingOutcome outcome = service.Validate(commandId, [chord]);

	// Reject, the default policy, refuses a conflict; Replace takes the chord over, so the host asks first.
	if (outcome == KeyBindingOutcome.Conflict && ConfirmTakeOver())
		outcome = await service.ApplyAsync(commandId, [chord], KeyBindingConflictPolicy.Replace);
	else if (outcome == KeyBindingOutcome.Succeeded)
		outcome = await service.ApplyAsync(commandId, [chord]);

	if (outcome != KeyBindingOutcome.Succeeded)
		ShowError($"The shortcut was not applied: {outcome}.");
}

// Subscribed with service.BindingsChanged += HandleBindingsChanged.
private void HandleBindingsChanged(object? sender, BindingsChangedEventArgs e)
{
	foreach (string commandId in _shownCommands)
		_labels[commandId] = _service.GetDisplayText(commandId, fallbackDisplayText: "Unbound");
}
```

- `Validate` changes nothing, and a `Succeeded` outcome means the proposal passes the checks `ApplyAsync` makes
  before it persists; `ApplyAsync` can still return `PersistenceFailed`. A rejection under `Reject` does not say
  whether `Replace` would accept it.
- `ValidateDetailed` returns the same outcome in a `KeyBindingValidationResult`, and for a `Conflict` it names the
  command that owns the chord (`ConflictingCommandId`) and the chord itself, so the editor can ask "take it from
  Undo?". A chord that no single command owns, such as a context-scoped claim that an always-active proposal
  collides with, names no owner.
- A binding by position shows the key that the layout has at its place, so it reads like the same cap bound by
  character. The editor reads `KeyStroke.Kind` and adds a mark of its own, such as the words "key position" that
  [`SampleKeyBindingsWindow`](https://github.com/Nickelony/Toolkit/blob/main/samples/Nickelony.Samples.Wpf/SampleKeyBindingsWindow.cs)
  appends.
- `AddBindingAsync` and `RemoveBindingAsync` of `KeyBindingServiceExtensions`, extension methods of `IKeyBindingService`, add one chord to a command or
  remove one, so the editor needs no read-modify-write of its own. A chord the command already has, or lacks, is a
  `Succeeded` no-op. The two steps are not atomic, so a change between them is overwritten.
- `ApplyAsync`, `ResetAsync`, and `ResetAllAsync` raise `BindingsChanged` after they publish the new bindings, so
  `GetDisplayText` returns the new text inside a handler. A `ResetAsync` of a command with no override and a
  `ResetAllAsync` with no cataloged override to clear change nothing and raise nothing.
- Without a dispatcher, a mutation raises `BindingsChanged` on the thread it continues on: the thread that completes
  the store's task, or the thread pool when the mutation waited behind another one, whatever the store does. A store
  that completes on the thread pool, such as `JsonKeyBindingOverrideStore`, raises the event on the thread pool too. A host whose handler touches the UI passes its
  `IUiDispatcher` as `KeyBindingServiceOptions.Dispatcher`, and the service posts the event to that thread after it
  committed the mutation, so the operation does not wait for the handler.
- `BindingsChangedEventArgs.CommandId` names the command the call targeted.
- `AffectsAllCommands` is `true` after a `ResetAllAsync`, and after an `ApplyAsync` or a `ResetAsync` that leaves another command
  with different bindings: an `ApplyAsync` under `Replace` that took its chord, or a `ResetAsync` or narrowing `ApplyAsync` that
  gives a command back a default the override had shadowed.
- `CommandId` is `null` when `AffectsAllCommands` is `true`, so read `CommandId` only when `AffectsAllCommands` is
  `false`.
- A host that shows several commands' shortcut text re-reads each of them on every event, as the handler above
  does.

The service holds ids and chords, and no title for a command, so an editor joins the rest by id. It lists the
descriptors of the catalog and reads the title and the category of each command from the catalog of
`Nickelony.Toolkit.Commands`, or from a table of its own when the host does not use that package:

```csharp
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.KeyBindings;

foreach (KeyBindingDescriptor binding in catalog.Descriptors)
{
	commands.TryGetDescriptor(binding.CommandId, out CommandDescriptor? command);

	AddRow(
		title: command?.Title ?? binding.CommandId,
		category: command?.Category,
		shortcut: service.GetDisplayText(binding.CommandId, fallbackDisplayText: "Unbound"));
}
```

`SampleKeyBindings` keeps the titles and the categories in a table of its own, and its key bindings window
joins them to the descriptors by `CommandId`.

## End-to-end wiring

The pieces connect in this order, and each one takes the one before it:

1. A `KeyBindingCatalog` holds one `KeyBindingDescriptor` per command, with its default
   bindings.
2. An `IKeyBindingOverrideStore` supplies the saved overrides. The service calls `LoadAsync` once, when it is
   created, and calls `SaveAsync` for each committed change.
3. `KeyBindingService.CreateAsync` takes the catalog, the store, and optional `KeyBindingServiceOptions`.
   The service answers lookups and runs `ApplyAsync`, `ResetAsync`, and `ResetAllAsync`. A host that holds the
   loaded overrides calls `KeyBindingService.Create` instead.
4. `KeyBindingDispatcher` takes the service (any `IKeyBindingResolver`) and a
   `KeyBindingDispatcherHooks` that holds the `CanRunCommand` and `RunCommand` callbacks, each of which
   receives the id of a command.
5. The key-down handler calls the `HandleKeyDown` extension of the WPF or Avalonia adapter with the active
   context token.

```csharp
sealed class EditorHost
{
	// CanRun, Run, and the _editor field belong to the host.
	private readonly KeyBindingDispatcher _dispatcher;

	public static async Task<EditorHost> CreateAsync(
		IReadOnlyList<KeyBindingDescriptor> descriptors,
		IKeyBindingOverrideStore overridesStore)
	{
		var catalog = new KeyBindingCatalog(descriptors);
		KeyBindingService service = await KeyBindingService.CreateAsync(catalog, overridesStore);

		return new EditorHost(service);
	}

	private EditorHost(KeyBindingService service)
	{
		_dispatcher = new KeyBindingDispatcher(
			service,
			new KeyBindingDispatcherHooks(CanRun, Run));
	}

	private void OnEditorKeyDown(object sender, KeyEventArgs e)
	{
		if (_dispatcher.HandleKeyDown(e, _editor.ActiveMode.Token) != KeyStrokeDispatchOutcome.NotHandled)
			e.Handled = true;
	}
}
```

`HandleKeyDown` extends `IKeyBindingDispatcher`, the `Dispatch` member that `KeyBindingDispatcher` and
`KeyBindingDispatcherChain` share, so the same call feeds a single dispatcher or a chain. [`SampleKeyBindings`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Keys/SampleKeyBindings.cs)
is a running version of this wiring.

### AltGr and auto-repeat

The WPF `HandleKeyDown` takes an optional `KeyDownHandlingOptions`, which ignores auto-repeat and AltGr
strokes by default. The Avalonia overload takes an optional `KeyRepeatGate` for auto-repeat, because Avalonia
reports no repeat flag: the gate admits a press once, forgets the key on its release, and forgets every key
when focus leaves its scope, popups of the scope included, or its window is deactivated. A call without a gate
dispatches every repeat. The Avalonia `KeyDownHandlingOptions` has no auto-repeat filter, and each of its
options is on by default.

AltGr types a character on a layout that has one, so its stroke must not run a Ctrl+Alt binding. Each adapter
detects AltGr from what its toolkit reports, and `IgnoreAltGr = false` lets every AltGr press through:

- **WPF** drops a character key pressed while the left Ctrl and the right Alt are down. A letter, a main-row digit
  and OEM punctuation type a character; a chord with the left Alt, the right Ctrl or a key that types none is not
  AltGr. WPF cannot read the layout, so it drops that chord on a layout with no AltGr level too.
- **Avalonia on Windows** drops a press that reports Control and Alt together with a printable `KeySymbol`, which is
  the character the layout types for it. An empty, whitespace or control symbol does not count, so a key without an
  AltGr character and every key of a layout without an AltGr level, such as the US layout, are not AltGr. On a layout
  that has AltGr, Windows reads left Ctrl plus left Alt as AltGr too, and so does the adapter.
- **Avalonia on Linux and macOS** drops nothing, because the X11 and Wayland backends do not report AltGr as Control
  and Alt, and the macOS symbol ignores the Control key, so a symbol would mark a genuine Ctrl+Option chord as AltGr.

A Ctrl+Alt binding on a key that types no character, such as an F-key, reaches the dispatcher on either adapter. The
statement about Linux and macOS follows the Avalonia sources of those backends and has not been run on those systems.

A held key repeats its stroke, and a chord may repeat a stroke, so a held key can complete a chord such as
`Control+K, Control+K`:

- **WPF by default** ignores the repeats, so the first press buffers `Control+K` and the chord waits for a second
  press; `IgnoreAutoRepeat = false` lets the first repeat complete it.
- **Avalonia with a `KeyRepeatGate`** behaves like the WPF default, because the gate admits the press once.
- **Avalonia without a gate** dispatches every repeat, so holding the key runs the command on the first repeat.
  The next repeat starts the chord again, so the command runs on every second event while the key stays down
  (every third for `A, A, A`). Create the gate to avoid it.

An ignored repeat still reaches the focused control unless the host marks it handled, and a control such as a text box
binds gestures of its own, so a held `Control+Z` would run the host command once and the control's undo on every
repeat. `ConsumeRepeatOfConsumedPress` (on by default) prevents it:

- **A repeat of a consumed press reports the press's outcome**, `Dispatched`, `Pending` or `Abandoned`, so the host's
  `!= NotHandled` check marks it handled. The command does not run again and a pending chord does not advance.
- **The repeat of the stroke that completed a chord** reports `Dispatched`, like the press that completed it.
- **A repeat of a press that dispatched nothing** reports `NotHandled`, so a held unbound key still types.
- **A repeat whose stroke differs from the press**, such as one after a modifier changed, reports `NotHandled`.
- **`IgnoreAutoRepeat = false`** dispatches the repeats as presses, and **a call without a `KeyRepeatGate`** on
  Avalonia dispatches them as well, so the option has no effect there.
- **A focus loss forgets the press.** The WPF adapter observes key-down events alone, so it keeps the consumed press of a
  dispatcher until the next press that reaches it, and a key released while another window has the focus raises its
  key-up there. A key held across a window switch would then deliver a repeat that reports the stale outcome. `CancelPendingChordOnFocusLoss(scope)` also forgets the press when the focus leaves
  `scope` or its window is deactivated, as the Avalonia `KeyRepeatGate` resets, so the repeat reaches the control.

Set `ConsumeRepeatOfConsumedPress = false` to receive `NotHandled` for every ignored repeat.

## Connecting to the commands

The key bindings name a command by its id and never run it: the dispatcher calls the two delegates of
`KeyBindingDispatcherHooks`, and the host decides what they do. `Nickelony.Toolkit.KeyBindings` and
`Nickelony.Toolkit.Commands` reference each other in neither direction, because an agent or a script has no
keyboard and a host may run commands of its own. A host that runs its commands through a `CommandRunner`
connects them with one expression, the hooks of the dispatcher:

```csharp
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.KeyBindings;

// commands is the ICommandCatalog of the host, and service is the KeyBindingService built above.
var runner = new CommandRunner(commands);

var dispatcher = new KeyBindingDispatcher(
	service,
	new KeyBindingDispatcherHooks(runner.CanRun, id => runner.Start(new CommandRunRequest(id))));
```

A `CommandId` of a key binding is the id of the command in the runner's catalog. The line gives the host this:

- A stroke that completes a bound chord starts the command with `runner.Start`, which returns at once and
  reports a failure of the command through the `Ran` event, so the key handler never sees one.
- A stroke bound to an id that the catalog of the runner does not hold, or to a command that needs arguments, is not
  consumed, because `runner.CanRun` is `false`.
- The next dispatcher of a chain then gets its turn, and the first stroke of a chord that only such commands can
  complete is not buffered.
- A stroke bound to a command whose [availability check](CommandsGuide.md#availability) names a reason is not consumed
  either. The command declares the check once on its descriptor, and the key, the menu and the palette read the same
  answer.
- A key press appears in `Ran` with the same request as a run from a script or an agent.

`KeyStrokeDispatchOutcome.Dispatched` says that the dispatcher handed the command to `RunCommand`, and not how the run
ended. The check answers whether a run with no arguments can start, and the handler decides what the check could not
know, so a command can still end as `Unavailable` or `Failed` in `Ran`.

A binding names an id and nothing else, so a command that needs arguments is bound through a
[preset](CommandsSurfacesGuide.md#presets).

### The startup check

The ids of the two catalogs are strings that the host writes twice, so a mistyped id binds a key to nothing.
`FindUnknownCommands` takes the ids the host can run and returns each cataloged id with no match, in catalog
order, for a startup check or a test:

```csharp
IReadOnlyList<string> unknown = catalog.FindUnknownCommands(commands.Descriptors.Select(command => command.Id));

if (unknown.Count > 0)
	throw new InvalidOperationException($"No command has the id of these key bindings: {string.Join(", ", unknown)}.");
```

- It checks the catalog of the host, which is written in code.
- It checks a command that has no default binding too, because a user can bind it.
- It compares ordinally, so `Editor.Save` does not match `editor.save`.
- It returns an id that holds whitespace, because `Nickelony.Toolkit.Commands` refuses such an id and no
  command has it.
- It does not read the override file. An override entry whose id has no descriptor is logged as an unknown
  override command and preserved in every snapshot the service writes, and `FindUnknownCommands` does not
  return it.
- It does not tell whether a command can run now.

### A host that keeps an enum

A host whose commands are an enum keeps it. The key bindings and the override file hold strings, so the host
converts at the boundary through an explicit table of literals:

```csharp
enum EditorCommand { None, Save, SaveAll, Undo }

static class EditorCommandIds
{
	private static readonly Dictionary<EditorCommand, string> s_ids = new()
	{
		[EditorCommand.Save] = "editor.save",
		[EditorCommand.SaveAll] = "editor.saveAll",
		[EditorCommand.Undo] = "editor.undo",
	};

	private static readonly Dictionary<string, EditorCommand> s_commands =
		s_ids.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

	public static string IdOf(EditorCommand command) => s_ids[command];

	public static bool TryGetCommand(string id, out EditorCommand command) => s_commands.TryGetValue(id, out command);
}
```

The catalog is built with the ids, and the hooks convert the id back before they call the host:

```csharp
var catalog = new KeyBindingCatalog(
[
	new KeyBindingDescriptor(
		EditorCommandIds.IdOf(EditorCommand.Save),
		KeyBindingRemappingPolicy.Remappable,
		new KeyStroke(KeyCode.S, KeyModifiers.Control)),
]);

KeyBindingService service = await KeyBindingService.CreateAsync(catalog, overridesStore);

var dispatcher = new KeyBindingDispatcher(
	service,
	new KeyBindingDispatcherHooks(
		id => EditorCommandIds.TryGetCommand(id, out EditorCommand command) && CanRun(command),
		id =>
		{
			if (EditorCommandIds.TryGetCommand(id, out EditorCommand command))
				Run(command);
		}));

string shortcut = service.GetDisplayText(EditorCommandIds.IdOf(EditorCommand.Save));
```

The table holds literals and not `ToString()`, because the override file stores the id and `ToString()` is the
name of the member. Renaming a member would change every saved id, and the saved bindings would name commands
that do not exist. With a literal, the rename touches the key of the table and nothing the user saved. A test
of the host that walks `Enum.GetValues<EditorCommand>()` keeps the table complete.

## Dispatch and hosting

- `KeyBindingDispatcher` owns the pending-chord state but not the clock; its own remarks are the
  authoritative outcome contract. The package never times a chord out, so a host that never calls
  `CancelPendingChord` leaves the chord armed until the next stroke.
- A host calls `CancelPendingChord` on Escape, and may add an idle timer of its own. The host owns the timing policy
  because it belongs to the toolkit that raises the key events.
- `CancelPendingChordOnFocusLoss(scope)` of each adapter cancels the pending chord, and on WPF forgets the consumed
  press of the dispatcher, when the focus leaves `scope` or its window is deactivated, so a chord never completes in a place the user did not start it. Focus that moves between two
  elements inside the scope keeps the chord, and the scope leaving the visual tree cancels it. Each adapter also
  counts a popup of the scope as inside, such as a context menu or a flyout whose placement target is in the scope. It
  returns an `IDisposable` that detaches the handlers, and it runs on the UI thread.
- The Avalonia `KeyRepeatGate` applies the opposite rule to a popup: focus that moves into a popup of its scope, such
  as a context menu or a flyout, forgets the held keys, because a key release that goes to a popup never reaches the
  scope. It also forgets a key whose release reaches any element of the application, a popup or another window
  included, so a window with no focused element, which sees no focus loss when its command opens a popup, does not
  take the next press of that key for a repeat.
- `HasPendingChord` and `PendingChord` of a dispatcher or of a chain expose the buffer for a status-bar hint, and `PendingContext` of a dispatcher names the context the buffered chord was started under, so a host with a routing policy of its own abandons a chord whose context has since become inactive.
- One chord resolves to at most one command per active context.
- A host that needs context-specific routing combines the mechanisms. Mutually exclusive modes inside one
  control use one dispatcher and the active context token.
- For panes that can each hold focus, a host composes one service and dispatcher per pane and evaluates them as a
  `KeyBindingDispatcherChain`, which copies and validates its dispatchers when it is built.
- The chain stops at the first dispatcher that dispatches the stroke or starts a chord.
- A stroke that continues a pending chord goes to the dispatcher that started it, so a lower-priority context can
  never steal a chord continuation. The
  [design note](KeyBindingContextDesign.md#3-decisions) says why the chain returns that dispatcher's outcome
  directly and when it abandons a stale buffer.
- A stroke that does not continue the pending chord ends it and is consumed: the call reports `Abandoned`, so the
  stroke is not typed, a command bound to it on its own does not run, and the control's own binding for it does not
  act on half of a chord. `AbandonedChord` of the dispatcher or of the chain holds the dropped combination, wrong
  stroke last, for a status message such as "(Ctrl+K, B) is not a command". The user presses the stroke again
  to use it alone. A context change between two strokes differs, because the dispatcher then drops the buffer and
  dispatches the stroke as a fresh one.
- A condition that can vary independently of a mode - a popup being open, a read-only document - belongs in
  the `CanRunCommand` predicate of `KeyBindingDispatcherHooks`, not in the context token,
  because the token is a single value. [Two commands on one chord](#two-commands-on-one-chord) shows how that
  puts two commands on one chord.
- A command whose predicate returns `false` does not consume the stroke, so the next dispatcher in a chain
  still gets its turn.
- The first stroke of a chord follows the same rule. The dispatcher buffers it only when at least one command
  under that prefix, in the active or the always-active context, passes the predicate, so a chord that cannot run never blocks a
  lower dispatcher's own binding of the stroke.
- The predicate can run for several commands on one stroke, because the dispatcher asks each command under a
  prefix until one passes. Keep it cheap and free of side effects.
- Await `ApplyAsync`, `ResetAsync`, and `ResetAllAsync`; the service runs overlapping calls one at a time, in the
  order they arrive. The remarks of [`IKeyBindingService`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/Bindings/IKeyBindingService.cs)
  state what a mutation publishes, when it raises `BindingsChanged`, and which malformed calls throw instead
  of returning a `KeyBindingOutcome`.

### Two commands on one chord

A catalog binds a chord to at most one command per active context, so it cannot say that `Escape` closes a popup while one
is open and clears the selection otherwise. The package has no `when` expression for this, and no rule that lets the
first command that can run win: the condition is the host's own state, and the dispatcher already asks the host about it.
Give each condition a tier of a `KeyBindingDispatcherChain`, the higher-priority condition first, and gate that tier with
its `CanRunCommand` predicate:

```csharp
// Each tier is a catalog of its own, so binding the same chord in both is no conflict.
var popupTier = new KeyBindingDispatcher(
    popupService,
    new KeyBindingDispatcherHooks(commandId => isPopupOpen, Run));

var editorTier = new KeyBindingDispatcher(
    editorService,
    new KeyBindingDispatcherHooks(commandId => true, Run));

var chain = new KeyBindingDispatcherChain([popupTier, editorTier]);
```

While `isPopupOpen` is `false`, the popup tier does not consume `Escape`, and the editor tier runs its command; while it is
`true`, the popup tier runs first. Each tier keeps its own overrides and conflict analysis, and a shortcut editor shows
the bindings of each tier under the condition that gates it. A host that owns both behaviors can instead bind the chord to
one command whose handler branches on the condition. The
[design note](KeyBindingContextDesign.md#6-rejected-alternatives) says why the package keeps one command per chord and
context.

## Logging

The `logger` parameter of `KeyBindingService.CreateAsync` accepts an optional
`Microsoft.Extensions.Logging.ILogger`; diagnostics are discarded when none is supplied. The package takes its event ids from its block of the [log event
ids](ArchitectureGuide.md#log-event-ids) registry, and each message declares its id and text on the
`LoggerMessage` attribute that produces it, in `KeyBindingMapBuilder`, `KeyBindingOverrideCodec` and
`KeyBindingService`.

A persisted binding of more than `KeyChord.MaxStrokeCount` strokes is skipped whole and logs the `ChordTooLong`
warning, so a corrupt or hostile document cannot build an unbounded chord. A binding that holds a gesture beside another stroke,
or a modifier double tap with modifiers, is skipped whole and logs the `InvalidGesture` warning.
