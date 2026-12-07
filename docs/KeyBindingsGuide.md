# Key bindings guide

`Nickelony.Toolkit.KeyBindings` is the UI-framework-neutral keyboard shortcut system that binds keys to
command ids. It owns the key binding catalog, key bindings, persisted overrides, validation, rebinding, and
key dispatch, and it references no UI toolkit. Its only operating-system check is
`PrimaryModifierProfile.ForCurrentPlatform` and `KeyDisplayProfile.ForCurrentPlatform`, which a host may skip.

Two pages hold the parts of a key binding that a host or a shortcut editor reaches:

- [Hosting key bindings](KeyBindingsHostingGuide.md) owns how a host turns a key press into a command, from
  the key positions it matches to the dispatch and the logging.
- [Saving, showing and editing shortcuts](KeyBindingsCustomizationGuide.md) owns the saved override document,
  the display text of a shortcut and the shortcut editor.

## The key model

- A binding is a `KeyChord`: an ordered sequence of one or more `KeyStroke` values, each carrying its own
  modifiers, so `Control+K, S` is two strokes (three physical key presses).
- A single stroke is a one-stroke chord, so a `KeyStroke` converts implicitly to a `KeyChord` and the
  single-key form is the common case.
- Construction requires at least one initialized stroke, so an empty chord is never built; the `default` value
  is the model's reserved "no chord" chord, and `IsInitialized` reports whether a chord carries strokes.
- A chord may repeat a stroke: `Control+K, Control+K` and `A, A, A` are chords, as in editors that bind them.
- A chord holds at most `KeyChord.MaxStrokes` strokes, so the constructor throws an `ArgumentException`
  for a longer sequence.
- `KeyStroke.ToString()` and `KeyChord.ToString()` render the canonical names (`Control+K, S`) that the
  default formatter renders, for a log line or a debugger, and they are empty for the `default` value. A
  window shows a chord through the host's own formatter.
- `KeyCode` owns its own dense numbering, starting at `1`; the `0` default is not a defined member. The
  numbering is part of the package contract, so a toolkit adapter translates through an explicit table rather
  than an integer cast.
- An adapter maps the keys its toolkit exposes and drops keys outside the model, such as modifier keys, lock
  keys, processing pseudo-keys, and double-byte IME keys.
- The `KeyCodeConversion` of each adapter does the mapping, and its `ToKeyCode` returns `null` for a dropped
  key, so a host that reads keys itself converts them the same way.
- Member names are the canonical serialized names: the physical key by its unshifted US character or position
  (`Slash`, `LeftBracket`, `IntlBackslash`), not the active layout's label.
- `KeyModifiers` is a flags enum. Its modifiers are `Control`, `Shift`, `Alt`, and `Meta`, each a single bit
  in a package-owned mask. They are the model's whole modifier vocabulary, and the display presets map them to
  desktop text.
- A command is named by a string id. The id compares ordinally and is the value a persisted override stores,
  so it stays stable across releases.

## Mouse and modifier gestures

A binding can name a press of a mouse button or the double tap of a modifier. Both are strokes of the key
model, so they bind through the same catalog, service, contexts and conflict rules as a key, persist in the
same override document, and show in the same display text. A gesture is a `KeyCode` member, and
`KeyStroke.IsGesture` tells it from a key:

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

- **A mouse button takes modifiers.**
  `new KeyStroke(KeyCode.MouseLeft, KeyModifiers.Control | KeyModifiers.Alt)` is a click with Control and Alt
  held.
- **A double tap takes no modifiers.** The double tap of a modifier is the modifier alone, so `KeyStroke`
  throws an `ArgumentException` when it gets modifiers with one, and the typed-text parser and the override
  document refuse such a stroke.
- **A gesture is a chord of one stroke.** `KeyChord` refuses a gesture beside another stroke,
  `KeyChord.TryParse` returns `false` for its text, and an override document logs the `InvalidGesture` warning
  and skips a binding that holds one. So a gesture never starts a sequence, and the dispatcher ends a chord in
  progress when a gesture arrives.
- **The rules of keys apply unchanged.** The same gesture in two co-active contexts is a conflict, and in two
  contexts that exclude each other it is legal. A user can rebind a command to a gesture through `ApplyAsync`,
  and `Validate` reports what it would do.
- **Keymap presets stay host data.** The package names no command, so a host that offers a keymap (a set of
  keys and clicks for its own command ids) ships it as defaults of its descriptors or as an override document.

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

- **A press converts as the adapter says.** `ToKeyStroke` of `MouseButtonEventArgs` (WPF) and of
  `PointerPressedEventArgs` (Avalonia) names the button that went down and the modifiers held.
- **The left button counts its clicks.** It is `MouseLeft` for the first click, `MouseLeftDouble` for the
  second of a quick double click, and none for a third. The other buttons report their own code whatever the
  count, and a touch or a pen is no mouse press.
- **A host can mark a dispatched press handled.** `HandleMouseDown` and `HandlePointerPressed` dispatch the
  converted stroke. A host that dispatches in the tunneling phase marks the event handled for `Dispatched`
  when the control under the pointer must not act on the press.
- **A command at the pointer dispatches as the press bubbles.** The control must place the caret first, and
  the runner starts a command at once on the thread of its dispatcher, so such a host dispatches as the press
  bubbles, as the sample does.
- **A double tap is two clean taps.** `ModifierDoubleTapDetector` raises the stroke at the second release when
  both releases come within `MaxTapInterval` (half a second by default) and nothing came between the taps: no other
  key, no mouse press and no second modifier.
- **A modifier used with another input is no tap.** `Shift+A` and `Shift+Click` are no tap, so typing capitals
  cannot raise `ShiftDoubleTap`.
- **The host feeds the detector every input.** Feed it every key event of the window, handled or not, and
  every mouse press through `HandleOtherInput`. Every key event also tells it which modifiers are held, so a
  release that a popup swallowed, as the popup of Ctrl+G does, leaves no modifier stuck.
- **The detector is not thread-safe**, because the host feeds it from its input thread.
- **The display text names the gesture as the platform does.** The Windows and Linux presets write `Click`,
  `Middle Click`, `Double Click` and `Double Shift`, the macOS preset writes `⇧⇧` and `⌘Click`, and the
  neutral profile writes the member names. `KeyDisplayProfile.CreateParser` reads every text back.
  `KeyGestureDisplayTextFormatter` of the WPF package, which renders strokes through WPF key gestures, writes
  a gesture with the Windows text.
- **A gesture has no key.** `KeyCodeConversion.ToWpfKey` throws for it, and `KeyCodeConversion.ToKeyCode`
  never returns it. `KeyCodeConversion.ToModifier` converts either side of a modifier key to the modifier, for
  a host that feeds the detector itself.

## Typed input

`KeyChord.TryParse` and `KeyStroke.TryParse` read text a user typed, so a shortcut editor can turn input into
a chord and render it back with the configured formatter.

- A stroke is a `KeyCode` member name with optional modifiers joined by `+`; strokes are separated by a space,
  a tab, or a comma, and a run of separators (a double space, a trailing comma) is tolerated.
- Matching is case-insensitive and whitespace around `+` is ignored; a repeated modifier is tolerated, and a
  modifier must precede the key.
- The modifiers accept the member names, the `ctrl` alias for `Control`, and the aliases `cmd`, `command`,
  `super`, `win`, and `windows` for `Meta`. The main-row digits are accepted as `0`-`9` and `D0`-`D9`. Aliases
  are accepted for typed input only and are never emitted.
- Text that names no key, names two keys in one stroke, or orders a modifier after the key is invalid. A chord
  may repeat a stroke, so `Ctrl+K Ctrl+K` and `A A A` parse, but text of more than `KeyChord.MaxStrokes`
  strokes does not.

The grammar is a superset of the output of `KeyDisplayTextFormatter.Default`, so `Control+K, S` round-trips
through its `GetDisplayText` and back. It is an input grammar only: the persisted override format keeps its
own strict parser, so tolerating typed input does not loosen what a stored document may contain.

### Reading the words of a language

`KeyStroke.TryParse` and `KeyChord.TryParse` take a `KeyNameProfile` too, and read its names in addition to the
canonical ones, so a user of a German interface can type `Strg+Umschalt+S` into a shortcut box:

```csharp
KeyNameProfile german = KeyNameProfile.ForCulture(new CultureInfo("de-DE"));

KeyChord.TryParse("Strg+K Strg+S", german, out KeyChord chord);         // Control+K, Control+S
KeyStroke.TryParse("Ctrl+Umschalt+Entf", german, out KeyStroke stroke);   // both spellings can mix
```

- **The value is the same in every language.** A stroke or a chord that is read from the words of a language
  equals the one read from the canonical names, and `ToString`, the override codec and every saved form write the
  canonical names.
- **A language without names reads the canonical grammar only.** The neutral profile adds nothing, and the words of
  another language are refused, so `Strg+S` is no stroke for the French names.
- **Typed input is the canonical grammar plus the words.** The text that a display profile writes, such as `Esc`,
  `Num 5` or `Strg+;`, reads back through `profile.CreateParser()`, which reads the `Names` of the profile, the text
  the profile writes without them, and the canonical names. `KeyTextParser.WithNames` adds names to any parser.

### Reading the text of a profile

A `DesktopKeyDisplayTextFormatter` renders keypad keys as `NumPad 0` or `Num 0`, a platform profile renders
`Esc` and `/`, and the macOS profile joins glyph modifiers without a separator (`⇧⌘Z`).
`KeyDisplayProfile.CreateParser` returns a `KeyTextParser` that reads that text, so a shortcut editor can feed
the displayed text back:

```csharp
KeyTextParser parser = KeyDisplayProfile.MacOS.CreateParser();

parser.TryParseStroke("⇧⌘Z", out KeyStroke stroke);     // Shift+Meta+Z
parser.TryParseChord("⌘K ⌘S", out KeyChord chord);       // two strokes, though the separator is a space
```

- **The profile adds to the canonical grammar.** A parser over a profile reads the profile's labels and the
  canonical names, and a label of the profile wins where both spell the same text: the macOS `Delete` is the
  Backspace key there, while the canonical `Delete` is the Delete key.
- **One text names one key.** `CreateParser` throws `InvalidOperationException` and names both keys when two
  keys render the same text without regard to case, such as the keypad zero and the main-row zero when the
  keypad prefix is empty. The same holds for two modifiers. The text could not read back as either, so the
  profile is the defect.
- **A label may hold a space.** `Num 0`, `Page Up` and `Forward Delete` are single keys, so the parser tries
  each label that fits and keeps the reading that consumes the whole text. A key whose label is a separator,
  such as the comma of a platform profile, is read as a key where a stroke is expected.
- **A glyph needs no separator, a word does.** `⌘S` is one stroke, and `Ctrl+S` needs its `+`.
- **A host changes the alias set without a package change.** `WithModifierAlias`, `WithoutModifierAlias`,
  `WithKeyAlias` and `WithoutKeyAlias` return a copy, so
  `KeyTextParser.Canonical.WithModifierAlias("option", KeyModifiers.Alt)` reads `Option+S` and
  `KeyTextParser.Canonical.WithoutModifierAlias("win")` stops reading `Win+S`.
- **`KeyStroke.TryParse` and `KeyChord.TryParse` are the canonical case.** They call
  `KeyTextParser.Canonical`, so their grammar is the one listed above.

A parser reads the labels of its profile when `CreateParser` creates it, so a host whose labels follow a
language creates it again after a language switch.

## Commands and platform defaults

The key bindings of a command are described by a `KeyBindingDescriptor`: its `CommandId`, a
`KeyBindingRemappingPolicy`, its default bindings, and an optional context token. The descriptor carries no
display text: a command palette, a menu or a tooltip shows the title and the category that the host keeps for
the command, joined to the descriptor by `CommandId`. The catalog rejects a `CommandId` that two descriptors
share, and the descriptor rejects an empty or whitespace-only id.

A host authors a primary default binding once and resolves it against the platform's primary shortcut modifier
- Control on Windows and Linux, Command (`Meta`) on macOS - through a `PrimaryModifierProfile`. The host picks
that profile for the catalog and a `KeyDisplayProfile` of the same platform for the display formatter:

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

The `Windows` and `Linux` presets of `PrimaryModifierProfile` name Control and its `MacOS` preset names Meta.
`Stroke` builds a `<primary>+<key>` stroke with any additional modifiers combined in. The `Windows`, `Linux`
and `MacOS` presets of `KeyDisplayProfile` carry the display text of their platform, and its `Default` carries
the canonical neutral labels. The presets carry no operating-system check, so the platform choice stays with
the host: `ForCurrentPlatform` picks the preset of the running system, and a host that targets another
platform names its preset in both profiles.

A binding that is not primary-relative is declared with an ordinary `KeyStroke` or `KeyChord`, so a genuine
Control shortcut on macOS is expressed unambiguously.

A command palette lists the commands of a `Nickelony.Toolkit.Commands` catalog and shows the shortcut of each
one that this service holds. The palette package references no key-binding package, so the host passes the
shortcut as a delegate by command id, and a command with no binding shows none:

```csharp
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.QuickPick.Commands;

// runner is the CommandRunner of the host, which the keys and the menus share, so the palette runs a command in the same
// single-run state, on the same dispatcher and into the same event history. service is the KeyBindingService built above.
var palette = new CommandQuickPickProvider(
    runner,
    new CommandQuickPickHooks { GetShortcutText = descriptor => service.GetShortcutText(descriptor.Id) });
```

The [quick pick palette guide](QuickPickPaletteGuide.md#the-command-palette) says which commands the palette
lists and how it runs one.

## Overrides, precedence, and contexts

### Overrides and precedence

An override entry replaces its command's catalog defaults; an empty binding list explicitly unbinds the
command.

An override binding takes precedence over another command's catalog default for the same chord in the
override's context. The default stays stored but is shadowed until the override is removed, and `ResetAsync`
and `ResetAllAsync` remove overrides, which restores it. `GetBindings` reports the bindings that currently
dispatch to a command, so a shadowed default is omitted while its shadowing override exists in that context.

An override may shadow only a remappable command's default, and the [context rules](#contexts) limit which
contexts it shadows the default in. A loaded document obeys the same rules, including when a preserved entry's
command becomes cataloged, so a document can never win a chord the catalog refuses to give it.

`KeyBindingService.CreateAsync` throws `InvalidDataException` when a loaded document cannot be applied:

- The document has two entries for one command.
- The document binds a chord that an unremappable command owns.
- The document binds a chord that would displace a context-scoped default and leave its command unreachable.
- The document binds the same chord to two commands in co-active contexts.
- Two chords in a co-active context make one a strict prefix of the other.

`KeyBindingService.Create` checks a document the same way, with the same `InvalidDataException`, and never calls
the store, so it also serves a host that composes the service synchronously, such as a dependency-injection factory,
with a document it read through a path of its own. A host that lets users hand-edit the document recovers from a
rejection with it: the service starts from an empty document with the catalog defaults, and every later rebinding
still saves through the store it was given:

```csharp
KeyBindingService service;

try
{
	service = await KeyBindingService.CreateAsync(catalog, store);
}
catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
{
	log.Warning(exception.Message);
	service = KeyBindingService.Create(catalog, store, new KeyBindingOverrides());
}
```

A store that refuses to replace a document it could not read, as `JsonKeyBindingOverrideStore` does, answers
those saves with `PersistenceFailed` until the user fixes the file, which the [settings
guide](SettingsGuide.md#adapters) owns.

`Validate` returns the `KeyBindingOutcome` for a proposed binding set without changing state. `ApplyAsync`
stores the set as an override, persists it through the overrides store, and publishes the rebuilt runtime
maps. Under the default `KeyBindingConflictPolicy.Reject`, any conflict is refused.

`KeyBindingConflictPolicy.Replace` lets the proposal take precedence over remappable commands. A conflicting
catalog default is shadowed when the proposal spells every conflicting chord of its owner as the owner does, and a
conflicting binding is removed from the other command's stored override entry, which is deleted when it empties. A
default that collides only through the keyboard layout, such as `Ctrl+W` against `Ctrl+[Z]`, is no shadow: its owner
gets an override entry without its conflicting chords, so resetting the proposing command does not give them back.
A conflict with a `HostManaged` or `HostReserved` command is rejected under either policy.

`HostManaged` lets a host supply a per-installation binding through persisted settings while users may not
rebind it, so a loaded override is honored even though a proposal is refused. `HostReserved` commands are
fully host-owned and additionally ignore every loaded override.

`ResetAsync` removes one command's override and `ResetAllAsync` removes every cataloged command's. Neither
takes a conflict policy, but each validates the state it produces:

- A restored default that collides with another command's binding or with a preserved entry is refused as
  `Conflict` (or `PrefixConflict`), and the state does not change.
- A restored default that another command's override legally shadows is restored and stays shadowed, so the
  reset reports `Succeeded` and the command can end up with no dispatching binding.

A chord that is a strict prefix of another bound chord is a declaration error rather than a competing claim:
the shorter chord always resolves first, so the longer one could never dispatch. That is reported as
`KeyBindingOutcome.PrefixConflict`, and `Replace` deliberately does not resolve it. Silently removing the
other command's binding to "fix" it would be wrong.

An unbound stroke shared as the prefix of several chords is legal: that is the point of chords. A repeated
stroke follows the same rules by position: with `Control+K, Control+K` bound, `Control+K` alone is a prefix of
it, so binding `Control+K` to a command is a `PrefixConflict`, while `Control+K, S` beside it is legal. `A, A`
and `A, A, A` conflict for the same reason.

### Former command ids

An override stores the id of its command, so renaming a command would strand the keys a user chose. A
descriptor lists the ids the command had before, and the service reads the override entry of a former id as
the entry of the current id:

```csharp
var renamed = new KeyBindingCatalog(
[
    new KeyBindingDescriptor("editor.save", KeyBindingRemappingPolicy.Remappable, primary.Stroke(KeyCode.S))
    {
        FormerCommandIds = ["file.save"],
    },
]);
```

- **The entry moves when the document loads.** `KeyBindingService.CreateAsync`, `Create` and `ReloadAsync`
  rename the entries they read, so a user's `file.save` override binds `editor.save` at once. The next save
  writes it under `editor.save`. The document the host passed stays as it was, and the store keeps the old id
  until that save.
- **The current id wins.** When a document holds an entry for the current id and one for a former id, the
  service takes the current one, and among former ids the first one the descriptor lists.
- **An unknown id stays unknown.** An entry that names neither an id nor a former id is still preserved with
  the warning of an unknown command.
- **Calls take the current id.** `GetBindings`, `ApplyAsync` and the other members find a command by its
  current id only, so a call under a former id is `KeyBindingOutcome.UnknownCommand`.
- **The catalog refuses an ambiguous id.** The constructor throws when a former id is the id of another
  command or a former id of one.
  [`CommandDescriptor.FormerIds`](CommandsSurfacesGuide.md#renaming-and-finding-commands) lists the same ids
  on the command side, and the host declares both because `Commands` and `KeyBindings` reference neither the
  other.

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

A second command can bind `E` in `"texture"` mode, so one catalog, one service and one dispatcher serve both
modes, and the host passes the token of its active mode with each stroke.

- `null` is the only always-active token, which is the default and where bindings shared by every mode belong,
  for example `Ctrl+S`. An empty or whitespace-only token cannot be declared (the catalog rejects it), so a
  lookup with one resolves only the always-active bindings.
- The host guarantees that at most one token is active at a time, and publishes it when it dispatches a
  stroke. A host with no contexts passes `null` everywhere.
- `Contexts` lists the declared tokens, so the host can fail fast on a typo instead of silently falling back
  to the always-active bindings. The comparison is ordinal.
- Two bindings conflict when their contexts can be active at the same time: the same token, or either `null`.
  The same chord may therefore be bound in geometry mode and in texture mode, while a catalog that declares
  one chord for a context-scoped and an always-active command is rejected.

A lookup probes the active token first and the always-active context second, and an override follows that
order: a context-scoped override shadows a remappable always-active default only in its own context, and an
always-active override never displaces a context-scoped binding. The [context-token
design](KeyBindingContextDesign.md#22-precedence-and-lookup) states the rule and why.

The strokes buffered at the start of a chord belong to the context it was started in, so a token change
between strokes abandons the buffer and the next stroke starts a fresh chord.

The full model, its conflict table, and the rejected alternatives are in the [context-token
design](KeyBindingContextDesign.md).
