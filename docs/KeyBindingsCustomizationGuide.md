# Saving, showing and editing shortcuts

This page owns how a host saves its overrides, shows the text of a shortcut and lets the user edit shortcuts;
the [key bindings guide](KeyBindingsGuide.md) owns the key model and the precedence of an override.

## Persistence

The library never reads or writes files. A host passes an `IKeyBindingOverrideStore` to the service:
`LoadAsync` supplies the initial overrides once, when `KeyBindingService.CreateAsync` creates the
service (`KeyBindingService.Create` takes a document the host already holds instead), and `SaveAsync` receives
every committed mutation as a snapshot to persist.

Both members are asynchronous, so a store can write through a file, a network or a database without blocking
the input thread. The service runs one mutation at a time, so a store never sees two saves at once and needs
no lock of its own. A host takes one of these stores, or implements the interface over a settings object of its
own:

- `InMemoryKeyBindingOverrideStore` keeps the last saved snapshot until the process ends, and its `GetOverrides`
  method returns it. Any thread may call it, because each save replaces the snapshot as a whole.
- `JsonKeyBindingOverrideStore` of `Nickelony.Toolkit.Settings.KeyBindings` keeps the overrides in a JSON file,
  which it replaces atomically and never overwrites while it cannot read it, as the
  [settings guide](SettingsGuide.md#adapters) says.

The service keeps its own copy of the runtime state, so the instances the store returns and receives are never
mutated by the library, and the file format stays a host decision. A store over a settings object of the host
looks like this:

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

The model is serialization-ready for both formats with one vocabulary. `KeyBindingOverrides.CurrentVersion` is
the schema version this package writes, and the service reads that version and the one before it, which stores
the modifiers of a stroke as a number. A document with any other version, such as the one before that, is rejected
rather than tolerated:
`KeyBindingService.CreateAsync` and `Create` throw `InvalidDataException`, which they throw for every other overrides
document that cannot be used as well.

The version rose when the modifiers became names, because a reader of an earlier build cannot read a name into its
number and refuses the whole document, so a reader that knows the version refuses the document by it and says why.
The samples below show the version as an example value, so read it from `CurrentVersion` instead of copying it.

XML uses the `Version` attribute, `<Command>` elements, `<Binding>` elements that hold one or more `<Stroke>`
elements, and the `Id`/`Key`/`Modifiers` attributes:

```xml
<KeyBindingOverrides Version="5">
  <Command Id="Save">
    <Binding>
      <Stroke Key="K" Modifiers="Control" />
      <Stroke Key="S" Modifiers="Control" />
    </Binding>
  </Command>
</KeyBindingOverrides>
```

JSON uses the members `version`, `commands`, `id`, `bindings`, `strokes`, `key`, and `modifiers`:

```json
{
  "version": 5,
  "commands": [
    {
      "id": "Save",
      "bindings": [
        { "strokes": [ { "key": "K", "modifiers": "Control" }, { "key": "S", "modifiers": "Control" } ] }
      ]
    }
  ]
}
```

Either format, or both, can be used. A binding nests its strokes because a binding is an ordered chord.

`Modifiers` holds the names of the `KeyModifiers` flags joined by `, `, such as `Control, Shift`, and nothing for no
modifier, so a user who edits the file needs no bit arithmetic. The service writes `Control`, `Shift`, `Alt`, `Meta`
in that order. Loading reads the names `Alt`, `Control`, `Shift` and `Meta` exactly as spelled, in any order, and no
other word, a number included: a stroke with one is skipped with a diagnostic, like an invalid key name, so the
numbering of `KeyModifiers` is no part of the format. Only a document of the version before stores the flag number
(`2` for `Control`) in both formats. The service reads that number as the flags it names and the next write stores
names. A JSON number is no string, so `JsonKeyBindingOverrideStore` rewrites it as text before the document type reads
the file, and a plain `JsonSerializer` call refuses such a file whole.

Loading accepts only exact canonical `KeyCode` member names: numeric strings and foreign alias names such as
`Oem1`, `Next`, or `Snapshot` are ignored. A stroke that cannot be parsed is skipped with a diagnostic, and a
binding with a skipped stroke is skipped whole, because a chord with a missing stroke is not the declared
chord. An entry whose bindings are all skipped falls back to its command's catalog defaults, unlike an entry
with an empty binding list, which unbinds the command.

A binding may repeat a stroke: two identical `<Stroke>` elements, or two identical entries of `strokes`, load
as the chord `Control+K, Control+K`.

A stroke by position stores its member name in brackets, so `{ "key": "[W]", "modifiers": "Control" }` and
`<Stroke Key="[W]" Modifiers="Control" />` are the document forms of `Control+[W]`, and a main-row digit stores
`[D1]`. The reading is strict: a bracket, the exact member name of a key of the position set, and a bracket. A
name that brackets any other key is skipped with the diagnostic of an invalid key name, and its binding with
it.

Entries whose command id is not cataloged are ignored with a log entry and are preserved in the snapshots the
service writes. A mutation is refused when it would introduce a claim that collides with a preserved entry,
because a later run that catalogs the command would then reject the document; the writer therefore never
produces a document the loader refuses.

`Entries` and its nested collections are mutable `List<T>` properties with public setters so the model can
round-trip through `System.Xml.Serialization` and `System.Text.Json`; this is the deliberate exception to the
package rule that a public payload collection is typed `IReadOnlyList<T>`. A `KeyBindingOverrideEntry` holds
`KeyBindingOverrideChord` bindings, and a chord holds `KeyBindingOverrideStroke` strokes, each with a
`KeyName` and a `Modifiers` text. The entry types live in the
`Nickelony.Toolkit.KeyBindings.OverrideEntries` namespace, which code that reads or edits an entry imports.

`ApplyAsync`, `ResetAsync`, and `ResetAllAsync` await `SaveAsync` before they publish the rebuilt maps, so the
next key-down uses the new bindings. When `SaveAsync` returns `false`, the call returns
`KeyBindingOutcome.PersistenceFailed` and publishes nothing. A canceled token ends the call as
`KeyBindingOutcome.Canceled`, also when the store throws `OperationCanceledException`, and changes nothing.

The service persists before it publishes, so a store that writes the snapshot and then throws leaves the
persisted document ahead of the runtime state; that divergence is not repaired and is reconciled the next time
the service is created. A store that must not diverge makes `SaveAsync` atomic and reports failure by
returning `false`.

## Display text

`KeyBindingService` renders display text through an `IKeyDisplayTextFormatter`. The package default is
`KeyDisplayTextFormatter`, which renders the canonical member names (`Control+Shift+S`, `Meta+Enter`, `Slash`)
and carries no desktop conventions, so every host gets predictable text until it opts in.

It renders the modifier order `Control`, `Shift`, `Alt`, `Meta` with `+` between modifiers, joins a chord's
stroke texts with `, `, and joins a command's several bindings with ` / ` in stored order.

`DesktopKeyDisplayTextFormatter` renders the text of a `KeyDisplayProfile` and carries no toolkit dependency.
A host assigns `new DesktopKeyDisplayTextFormatter(profile)` to
`KeyBindingServiceOptions.DisplayTextFormatter`, with the display profile of the platform it picked for its
catalog. The presets carry no operating-system check, because the host chooses the platform.

`KeyDisplayProfile.Default` renders the neutral labels (`Control`, `Meta`, `NumPad `), and a host can adjust
one label from a preset (`KeyDisplayProfile.Windows with { MetaLabel = "Cmd" }`). The members of
`KeyDisplayProfile` document the values each accepts and how profiles compare. The numeric keypad is where
`Default` and `KeyDisplayTextFormatter` differ: the formatter renders the member name (`NumPad0`, `Add`), and
a profile renders its `NumPadPrefix` and the symbol (`NumPad 0`, `NumPad +`).

### Positions and labels

`IKeyDisplayTextFormatter` takes the `KeyLayout?` that the service reads from its layout source, and the
formatter shows what the user presses:

- **A stroke by position shows what its key shows.** The formatter resolves it to the stroke by character of
  the key that the layout gives its place, so `Control+[W]` shows `Ctrl+Z` on AZERTY and `Ctrl+W` on QWERTZ. A
  menu item therefore names the key to press, not a place that the user must translate.
- **A letter and a main-row digit show their key name under every layout.** `[1]` on AZERTY shows `Ctrl+1`, as
  `Ctrl+1` by character does, and the cap that carries `&` is not named.
- **A punctuation key shows the label of its cap.** `DesktopKeyDisplayTextFormatter` shows `Alt+^` for the
  binding `Alt+Backslash` on a German layout, where the key that the platform calls `Backslash` is the `^`
  key. The label wins over the glyph of the profile and loses to `GetKeyLabelOverride`, and a layout with no
  label for the key leaves the text of the profile.
- **A layout that the formatter cannot read shows the canonical text.** Without a layout, or for a place that
  the layout does not know, a stroke by position shows `Control+[W]`. `KeyDisplayTextFormatter` shows key
  names and never labels, so its text for a stroke by character parses back to it.
- **A hook never receives a stroke by position.** `GetStrokeText` and `GetKeyText` receive strokes by
  character and the layout, because the base class resolves a position first. The base class keeps the
  overloads of `GetDisplayText` that take no layout and pass `null`.
- **Typed text reads the canonical form.** The label `Z` that an editor shows parses as a stroke by character,
  so a binding by position is typed with its brackets.

### Names of a language

A `KeyNameProfile` holds the words of one language for the modifiers and the named keys. A host sets it as the
`Names` of the display profile, and the formatter and the parser of that profile read it, so a German interface
shows `Strg+Umschalt+Entf` where the presets write `Ctrl+Shift+Delete`, and the text reads back:

```csharp
using System.Globalization;
using Nickelony.Toolkit.KeyBindings;

KeyDisplayProfile profile = KeyDisplayProfile.Windows with { Names = KeyNameProfile.ForCulture(new CultureInfo("de-DE")) };

var options = new KeyBindingServiceOptions { DisplayTextFormatter = new DesktopKeyDisplayTextFormatter(profile) };
KeyTextParser parser = profile.CreateParser();   // reads Strg+Umschalt+Entf, and Ctrl+Shift+Delete as well
```

- **The host picks the language, and no ambient culture does.** `KeyNameProfile.ForCulture` takes the culture of
  the interface that the host chose, and `ForLanguage` takes a language tag such as `Localizer.LanguageTag`. Both map
  `de-AT` and `de-CH` to German as well, and answer `KeyNameProfile.Neutral`, which names nothing, for a language the
  package has no names for, such as English. A minor release may add a language, which changes the text of a host
  that passes it. The package has German, French, Spanish, Italian and Polish. `CurrentCulture` of a thread is a
  regional format and no interface language, so no formatter reads it to pick words.
- **The order that settles a key.** The `GetKeyLabelOverride`, then the cap label of a punctuation key from the layout,
  then a `KeyTextOverrides` entry, then the keypad prefix, then the name, then the member name. An entry gives way
  to the name when its text is a neutral English word of that key: its member name (ignoring spaces and case),
  `Esc`, `Return`, `Del` or `Forward Delete`. A glyph, a punctuation character and a word that the host chose stay.
- **The order that settles a modifier.** The `GetModifierLabelOverride`, then the label, which gives way to the name when
  it is `Control`, `Ctrl`, `Shift`, `Alt`, `Meta`, `Win` or `Super`. The two word lists are part of the contract:
  adding a word changes the text of a host. A host that keeps a neutral word sets a label override, which always wins.
- **The built-in names are Windows words.** The macOS preset keeps its glyphs and its own words (`⌘`, `Delete`), and
  takes a name only for a key whose text is a neutral word or that it does not spell. Its text for Backspace,
  `Delete`, is no neutral word of that key, so a macOS host that wants a consistent text writes its own
  `KeyNameProfile` and also gives Backspace a `KeyTextOverrides` entry or a `GetKeyLabelOverride`.
- **Only a name that Windows uses in the language is listed.** The tables leave out the arrow keys in every
  language, `Esc` (French Windows writes `Échap`), the page keys and `Home` in French, `Enter` and `Space` in Spanish,
  the page keys, `Space` and `Backspace` in Italian, `Print Screen` in every language but German, the Windows key,
  and each modifier that the language spells as the neutral word. A host adds a name through its own
  `KeyNameProfile`, a label override, or the names of the keyboard, as below.
- **The names are for display and typed input.** `KeyStroke.ToString`, the override codec and every saved form
  write the canonical names, so a settings file reads the same in every language, and a change of language
  rewrites nothing.
- **The words of a gesture stay.** `Click`, `Double Shift` and the other words of a gesture belong to the display
  profile, and only the modifier in front of a gesture takes the name.

Two `KeyNameProfile` values with the same names are equal, and so are two display profiles that differ in nothing
else, which lets a host compare the profile it built with the one it has.

A profile keeps the language it was given, and a formatter keeps its profile. A host that follows a language switch
without a new service asks the profile at each render instead, as the next section does for its own localizer, with
`KeyNameProfile.ForLanguage(localizer.LanguageTag)` inside the two delegates. A delegate beats the macOS glyphs, so
German `Strg` then replaces the control glyph.

The names of the keyboard are another source. `ReadKeyNames()` of the `KeyLayoutSource` of the WPF and Avalonia
adapters reads, on Windows, the names that `GetKeyNameText` gives the modifiers and the keys of the layout of the
source's own thread:

```csharp
KeyNameProfile names = source.ReadKeyNames();   // on the UI thread that created the source

KeyDisplayProfile profile = KeyDisplayProfile.Windows with { Names = names };
```

- **The names are the layout's own.** Windows answers each key in the case and the spelling that its layout has, so a
  German layout gives `STRG`, `UMSCHALT`, `ENTF` and `BILD-NACH-OBEN`, a French one gives `MAJ` and `SUPPR`, and a US
  one gives `Ctrl` and `Delete`. The profile keeps them verbatim, and the parser matches without regard to case.
- **It is a snapshot of one thread.** Windows names a key for the layout of the calling thread, so the call answers
  on the thread that created the source and throws `InvalidOperationException` on another, so a layout that names
  nothing is never mistaken for a wrong thread. `Changed` can fire on another thread, so a handler moves to the UI
  thread first, reads the names again and builds a new profile.
- **It degrades to the display profile.** Where the source reads no layout of the system, such as Avalonia off
  Windows, and when the system names no key, the result is `KeyNameProfile.Neutral`, and that source throws on no thread. A key that the layout leaves
  unnamed, or names with the text of another key, keeps the text of the profile.
- **The WPF formatter takes names too.** `new KeyGestureDisplayTextFormatter().WithNames(names)` writes them over
  WPF's text, in WPF's order of modifiers (Ctrl, Alt, Windows, Shift).
- **The service does not follow a layout switch by itself yet.** `DisplayTextFormatter` is fixed when the service is
  created. A host that wants the words of the keyboard after a switch passes the service a formatter of its own that
  forwards to a `DesktopKeyDisplayTextFormatter` it replaces on the UI thread after `Changed`, and then calls
  `ReloadAsync` so the shortcut text refreshes. The published `KeyLayout` does not carry the names yet.

### Localized labels

The presets render the English labels of the US layout, and the names above translate the words of five languages.
A host that localizes the key names in another way puts the localization behind two delegates of the profile,
`GetKeyLabelOverride` for a key and `GetModifierLabelOverride` for a modifier. Each answers the text, or `null` to keep the
built-in label, and the profile references no localization package:

```csharp
using Nickelony.Toolkit.KeyBindings;
using Nickelony.Toolkit.Localization;

KeyDisplayProfile profile = KeyDisplayProfile.ForCurrentPlatform with
{
    GetKeyLabelOverride = key => localizer.TryGetValue($"Keys.{key}", out string? label) ? label : null,
    GetModifierLabelOverride = modifier => localizer.TryGetValue($"Modifiers.{modifier}", out string? label) ? label : null,
};

var options = new KeyBindingServiceOptions { DisplayTextFormatter = new DesktopKeyDisplayTextFormatter(profile) };
```

- **The delegates are asked at each render**, so the same profile follows a language switch. The service
  formats its display text when it publishes the bindings, so the host calls `ReloadAsync` after
  `localizer.LoadLanguage`, and the shortcut text refreshes with a `BindingsChanged` for all commands.
- **A key or a modifier the localizer lacks keeps the built-in label** when the delegate answers `null`, so a
  language can translate only the keys that differ.
- **The default keeps the US labels**, because the delegates are `null` unless the host sets them.

The same modifiers are named differently by each platform:

| Modifier | `KeyModifiers` | Windows / Linux preset | macOS preset |
|---|---|---|---|
| Control | `Control` | `Ctrl` | `⌃` |
| Shift | `Shift` | `Shift` | `⇧` |
| Alt (Option on macOS) | `Alt` | `Alt` | `⌥` |
| The operating-system key | `Meta` | `Win` (Windows), `Super` (Linux) | `⌘` (Command) |

The numeric keypad's digit and operator keys render as the profile's `NumPadPrefix` followed by the symbol, so
one value relabels them all, for example `KeyDisplayProfile.Windows with { NumPadPrefix = "Keypad " }`. A
`KeyTextOverrides` entry replaces one key's whole text. macOS uses glyph labels with no modifier separator and
a single space between a chord's strokes.

A formatter that only relabels the keys and modifiers, or changes the order or the separators, derives from
`KeyDisplayTextFormatter` and overrides its text hooks. A formatter that renders through a toolkit converter
overrides `GetStrokeText` and keeps the base's stroke sequencing and uninitialized-stroke guard.

A host that wants localized or toolkit-specific text supplies its own formatter through
`KeyBindingServiceOptions.DisplayTextFormatter`; the WPF package ships `KeyGestureDisplayTextFormatter`, which writes
the words of its culture over the text of WPF's converters, because those return the same text for every culture.

### Capturing a shortcut

The "define keybinding" box of a shortcut editor feeds each key-down event to a `KeyChordRecorder`. The
recorder ignores an auto-repeat, a press of a modifier alone, an IME event and a key that cannot be bound; it
treats Escape pressed alone as a cancel; and it keeps the other strokes in `Draft`, up to
`KeyChord.MaxStrokes`. `HeldModifiers` follows the modifiers held after the latest event, so the box shows
the draft followed by the modifiers held for the next stroke.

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
modifiers of the event and marks the event handled, so no key types into the box, except Tab. The WPF overload
also reads the auto-repeat flag of the event, and the Avalonia overload takes an optional `KeyRepeatGate`
because Avalonia reports none. The recorder itself takes a `KeyPress`, the modifiers and the repeat flag as
values, so a host on another toolkit feeds it from its own events.

The box does not trap the keyboard: Tab and Shift+Tab return `KeyChordRecordOutcome.PassedOn`, the extension
leaves the event unhandled, and the focus moves on. A host on another toolkit leaves the event unhandled on
`PassedOn` too. Tab with Control, Alt or Meta is recorded, so Ctrl+Tab stays bindable. A host that binds plain
Tab sets `KeyChordRecorder.RecordPlainTab`; the box then holds the focus against Tab, and Escape and the
host's own buttons are the way out.

`StrokeKind` decides which reading of a press the recorder keeps, and an editor sets it from a toggle such as
"bind to the key position". With `KeyStrokeKind.Character`, the default, the recorder keeps the stroke by
character and ignores a press that has no key, such as an IME-processed press. With `KeyStrokeKind.Position` it keeps the
stroke by position, and a press whose key has no place, such as `F5`, records its stroke by character because
no stroke by position could name it.

### Reloading an edited document

A host that watches its settings document calls `ReloadAsync` when the file changes. The service reads the
store again, checks the document as `CreateAsync` does, publishes it as one change and raises
`BindingsChanged` with `AffectsAllCommands`, so the subscribers of the event stay. A document that cannot be
applied ends the call as `KeyBindingOutcome.InvalidOverrides` and leaves the bindings as they were, and so
does a store that throws `InvalidDataException` because it cannot read its document at all, such as a file
that is not valid JSON. The service logs the reason of either once as a warning. The reload writes nothing back. A store
that throws any other exception propagates it, such as the `IOException` of a file that is locked now.

### Skipping an apply that changes nothing

`ApplyAsync` writes an override entry and raises `BindingsChanged` for every accepted set, even one that
equals the current bindings. A host whose binding loop applies the current set again sets
`KeyBindingServiceOptions.SuppressUnchangedApply`. An apply that then changes no binding returns `Succeeded`,
writes nothing and raises nothing, and it leaves no override entry behind even when the set equals the catalog
defaults.

## Shortcut editor

A shortcut editor parses the typed text, validates the proposal, applies it, and refreshes the shortcut text
it shows:

```csharp
private async void OnShortcutTyped(IKeyBindingService service, string commandId, string typedText)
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
		_labels[commandId] = _service.GetShortcutText(commandId, fallbackText: "Unbound");
}
```

- `Validate` changes nothing, and a `Succeeded` outcome means the proposal passes the checks `ApplyAsync`
  makes before it persists; `ApplyAsync` can still return `PersistenceFailed`. A rejection under `Reject` does
  not say whether `Replace` would accept it.
- `ValidateDetailed` returns the same outcome in a `KeyBindingValidationResult`, and for a `Conflict` it names
  the command that owns the chord (`ConflictingCommandId`) and the chord itself, so the editor can ask "take
  it from Undo?". A chord that no single command owns, such as a context-scoped claim that an always-active
  proposal collides with, names no owner.
- A binding by position shows the key that the layout has at its place, so it reads like the same cap bound by
  character. The editor reads `KeyStroke.Kind` and adds a mark of its own, such as the words "key position"
  that
  [`SampleKeyBindingsWindow`](https://github.com/Nickelony/Toolkit/blob/main/samples/Nickelony.Samples.Wpf/SampleKeyBindingsWindow.cs)
  appends.
- `AddBindingAsync` and `RemoveBindingAsync` of `KeyBindingServiceExtensions`, extension methods of
  `IKeyBindingService`, add one chord to a command or remove one, so the editor needs no read-modify-write of
  its own. A chord the command already has, or lacks, is a `Succeeded` no-op. The two steps are not atomic, so
  a change between them is overwritten.
- `ApplyAsync`, `ResetAsync`, and `ResetAllAsync` raise `BindingsChanged` after they publish the new bindings,
  so `GetShortcutText` returns the new text inside a handler. A `ResetAsync` of a command with no override and
  a `ResetAllAsync` with no cataloged override to clear change nothing and raise nothing.
- **Without a dispatcher, the event comes on the continuing thread.** A mutation raises `BindingsChanged` on
  the thread it continues on: the thread that completes the store's task, or the thread pool when the mutation
  waited behind another one, whatever the store does. A store that completes on the thread pool, such as
  `JsonKeyBindingOverrideStore`, raises the event on the thread pool too.
- **A host whose handler touches the UI passes a dispatcher.** It passes its `IUiDispatcher` as
  `KeyBindingServiceOptions.Dispatcher`, and the service posts the event to that thread after it committed the
  mutation, so the operation does not wait for the handler.
- **A handler that throws goes where the trigger sends the exception.** Without a dispatcher, an exception after a
  mutation propagates to the operation after the state was committed, so a caller that sees it must not retry the
  change, and one after a change of the keyboard layout is logged and contained, because nothing awaits that work. With
  a dispatcher, the exception reaches the unhandled-exception path of the dispatcher. Propagating to the raiser is the
  usual rule of an event, so the service does not contain the handlers of a mutation.
- **Without a dispatcher, the handlers run inside the turn of the mutation.** The service runs one mutation at a
  time and raises the event before the turn ends, so a handler may start another mutation but must not wait for it
  synchronously. The turn ends after the handlers returned, so a second mutation cannot publish before the handlers
  of the first one ran.
- `BindingsChangedEventArgs.CommandId` names the command the call targeted.
- `AffectsAllCommands` is `true` after a `ResetAllAsync`, and after an `ApplyAsync` or a `ResetAsync` that
  leaves another command with different bindings: an `ApplyAsync` under `Replace` that took its chord, or a
  `ResetAsync` or narrowing `ApplyAsync` that gives a command back a default the override had shadowed.
- `CommandId` is `null` when `AffectsAllCommands` is `true`, so read `CommandId` only when
  `AffectsAllCommands` is `false`.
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
		shortcut: service.GetShortcutText(binding.CommandId, fallbackText: "Unbound"));
}
```

`SampleKeyBindings` keeps no titles of its own. Its
[`SampleKeyBindingsWindow`](https://github.com/Nickelony/Toolkit/blob/main/samples/Nickelony.Samples.Wpf/SampleKeyBindingsWindow.cs)
shows each title from the command catalog of its workbench, looked up by `CommandId`, and no category.
