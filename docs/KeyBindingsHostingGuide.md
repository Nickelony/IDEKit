# Hosting key bindings

This page owns how a host turns a key press into a command, from the key positions it matches through to the
dispatch and the logging; the [key bindings guide](KeyBindingsGuide.md) owns the model and the rules of a
binding.

## Key positions

A stroke names its key by character or by position, so a shortcut named after a letter follows the keyboard
layout, and a spatial one, such as WASD, stays under the same fingers. The [key position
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
  the punctuation keys of the main block and `IntlBackslash`.
- **The constructor refuses any other key.** It refuses a function key, an arrow, Enter, a keypad key, a media
  key and a gesture, because those are the same key on every layout, so a position would be a second spelling
  of one binding. `Oem8`, `AbntC1` and `AbntC2` have no position either, as they sit at no place of the US
  block.
- **Equality compares the kind.** `Control+W` and `Control+[W]` are two strokes, and a chord may mix kinds,
  such as `Control+K, [W]`.
- **The text wraps a position in brackets.** `Control+[W]`, `[1]` and `Alt+[LeftBracket]` are what `ToString`
  writes and `KeyStroke.TryParse` reads.
- **Only a whole canonical name counts inside the brackets.** A label of a display profile or an alias never
  counts, so `[Comma]` is a position and `[,]` is not. The numeral of a main-row digit and its member name
  read as one key, and case is ignored.
- **A key press carries both readings.** A `KeyPress` holds the key that the layout reported, the position and
  the modifiers of one input event, and `IKeyBindingDispatcher.Dispatch` takes it.
- **A stroke converts to a press.** A `KeyStroke` converts to a press implicitly, so a host that dispatches a
  stroke compiles as it did. A press may have a position and no key, as the press of an IME-processed key
  does, so a binding by position can still name it.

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
  `KeyBindingLayoutCollision` names two commands and their two chords. The query changes nothing and raises
  nothing, and an editor shows each result as a warning, so a user who switches layouts sees which bindings
  now compete.
- **A layout change rewrites nothing.** A stored binding keeps its kind, and a pair that a new layout makes
  collide is refused only when a user proposes it.

### Reading a press in an adapter

Each adapter's `HandleKeyDown` converts the event with `ToKeyPress`, so a host that calls it writes no
conversion code, and a host that dispatches its own events calls `ToKeyPress` itself.

- **WPF reads the place from the scan code.** WPF reports a virtual key and no scan code, so the adapter takes
  the scan code from the keyboard message that WPF is routing.
- **WPF derives the scan code for an unmatched event** from the virtual key under the layout of the UI thread,
  for an event that no message started.
- **An extended scan code names no place.** The arrow keys have extended scan codes. A scan code outside the
  position set names no place either.
- **Avalonia reads `KeyEventArgs.PhysicalKey`.** It follows the W3C codes whatever the layout, and
  `PhysicalKey.None`, `IntlRo` and `IntlYen` name no place.
- **An IME press carries the place alone.** It has no key of the model, so only a binding by position names
  it. It dispatches only while a modifier other than Shift is held, because an unmodified key during a
  composition belongs to the IME.
- **The press of a dead key is an ordinary press.** The French circumflex (`VK_OEM_6`), the German circumflex
  (`VK_OEM_5`) and acute (`VK_OEM_6`), and the US-International grave and tilde (`VK_OEM_3`), quote and double
  quote (`VK_OEM_7`) and Shift+6 (`VK_6`) arrive with their own key, so a binding by character names them.
- **WPF marks the keys pressed while an accent is pending.** After a dead key that nothing consumed, WPF
  reports every key as `Key.DeadCharProcessed` until a key types a character, and the real key is
  `KeyEventArgs.DeadCharProcessedKey`. That covers the key that completes the accent and the keys that type
  nothing, such as F5, the arrows, Delete and Escape. `GetPressedKey` returns the key behind the mark, as it
  returns `SystemKey` for `Key.System`, and `ToKeyStroke`, `ToKeyPress`, `HandleKeyDown`, the chord recorder
  and the double-tap detector read the key that way, so such a press reads with its key and its place. A host
  that tests a key itself, such as an Escape that cancels a pending chord, calls `GetPressedKey` instead of
  reading `e.Key`.
- **A binding that consumes such a key leaves the accent pending.** The host marks the event handled,
  `TranslateMessage` does not run for it, and the accent stays, so the next character typed may still receive
  it. A key that no binding names is left alone, so the accent composes with it as before.
- **Avalonia needs no counterpart.** On Windows it reports the virtual key of a dead key as
  `KeyEventArgs.Key`. On X11 no dead keysym maps to a key, so the lookup takes the key that another configured
  layout gives the place, or else the US QWERTY key of the place. That key can differ from the key that Windows
  reports for the layout, a binding by position matches on both, and an input method may take the dead key before
  any key event arrives. Neither backend raises `DeadCharProcessed`. Whether the macOS backend ever raises it is
  not verified.
- **`KeyLayoutSource` supplies the layout.** Create one on the UI thread over the window that routes the key
  presses, pass it as `KeyBindingServiceOptions.LayoutSource`, and dispose it with the window.
- **Windows reads the layout from the operating system.** On Windows the adapters read the layout of the UI
  thread from the operating system, and read it again when its handle changes.
- **macOS and Linux learn the layout from presses.** The Avalonia source learns the layout from the unmodified
  presses of its window. A place it has not seen answers `null`, so `Validate` and `GetLayoutCollisions` know
  only the places pressed so far, and a label it learned reaches a menu at its next rebuild.
- **A host can create the service before its window.** The service takes its source at creation, so a host
  that creates it before the window, as
  [`SampleKeyBindings`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Keys/SampleKeyBindings.cs)
  does, passes a `DeferredKeyLayoutSource` and attaches the `KeyLayoutSource` once the window exists. `Current` is
  US QWERTY until then, `Attach` returns a handle that detaches the source and does not dispose it, and `Changed`
  is raised when a source is attached or detached and whenever the attached source raises it, so the service builds
  its shortcut text again. A subscriber of `Changed` that throws is contained and goes to the `reportFault` of the
  constructor, so `Attach` still returns its handle and the disposal of the handle does not throw.

## End-to-end wiring

The pieces connect in this order, and each one takes the one before it:

1. A `KeyBindingCatalog` holds one `KeyBindingDescriptor` per command, with its default bindings.
2. An `IKeyBindingOverrideStore` supplies the saved overrides. The service calls `LoadAsync` once, when it is
   created, and calls `SaveAsync` for each committed change.
3. `KeyBindingService.CreateAsync` takes the catalog, the store, and optional `KeyBindingServiceOptions`. The
   service answers lookups and runs `ApplyAsync`, `ResetAsync`, and `ResetAllAsync`. A host that holds the
   loaded overrides calls `KeyBindingService.Create` instead.
4. `KeyBindingDispatcher` takes the service (any `IKeyBindingResolver`) and a `KeyBindingDispatcherHooks` that
   holds the `CanRunCommand` and `RunCommand` callbacks, each of which receives the id of a command.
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
`KeyBindingDispatcherChain` share, so the same call feeds a single dispatcher or a chain.
[`SampleKeyBindings`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Keys/SampleKeyBindings.cs)
is a running version of this wiring.

### AltGr and auto-repeat

The WPF `HandleKeyDown` takes an optional `KeyDownHandlingOptions`, which ignores auto-repeat and AltGr
strokes by default. The Avalonia overload takes an optional `KeyRepeatGate` for auto-repeat, because Avalonia
reports no repeat flag. The Avalonia `KeyDownHandlingOptions` has no auto-repeat filter, and each of its
options is on by default.

The gate admits a press once, forgets the key on its release, and forgets every key when focus leaves its
scope, popups of the scope included, or its window is deactivated. A call without a gate dispatches every
repeat.

AltGr types a character on a layout that has one, so its stroke must not run a Ctrl+Alt binding. Each adapter
detects AltGr from what its toolkit reports, and `IgnoreAltGr = false` lets every AltGr press through:

- **WPF** drops a character key pressed while the left Ctrl and the right Alt are down. A letter, a main-row
  digit and OEM punctuation type a character, so a chord with the left Alt, the right Ctrl or a key that types
  none is not AltGr. WPF cannot read the layout, so it drops that chord on a layout with no AltGr level too.
- **Avalonia on Windows** drops a press that reports Control and Alt with a printable `KeySymbol`, the
  character the layout types for it. A symbol that is empty, whitespace or a control character does not count,
  so a key without an AltGr character, and every key of a layout without an AltGr level such as the US layout,
  is not AltGr. On a layout with AltGr, Windows reads left Ctrl plus left Alt as AltGr too, and so does the
  adapter.
- **Avalonia on Linux and macOS** drops nothing, because the X11 and Wayland backends do not report AltGr as
  Control and Alt, and the macOS symbol ignores the Control key, so a symbol would mark a genuine Ctrl+Option
  chord as AltGr.

A Ctrl+Alt binding on a key that types no character, such as an F-key, reaches the dispatcher on either
adapter. The statement about Linux and macOS follows the Avalonia sources of those backends and has not been
run on those systems.

A held key repeats its stroke, and a chord may repeat a stroke, so a held key can complete a chord such as
`Control+K, Control+K`:

- **WPF by default** ignores the repeats, so the first press buffers `Control+K` and the chord waits for a
  second press; `IgnoreAutoRepeat = false` lets the first repeat complete it.
- **Avalonia with a `KeyRepeatGate`** behaves like the WPF default, because the gate admits the press once.
- **Avalonia without a gate** dispatches every repeat, so holding the key runs the command on the first
  repeat. The next repeat starts the chord again, so the command runs on every second event while the key
  stays down (every third for `A, A, A`). Create the gate to avoid it.

An ignored repeat still reaches the focused control unless the host marks it handled, and a control such as a
text box binds gestures of its own, so a held `Control+Z` would run the host command once and the control's
undo on every repeat. `ConsumeRepeatOfConsumedPress` (on by default) prevents it:

- **A repeat of a consumed press reports the press's outcome**, `Dispatched`, `Pending` or `Abandoned`, so the
  host's `!= NotHandled` check marks it handled. The command does not run again and a pending chord does not
  advance.
- **The repeat of the stroke that completed a chord** reports `Dispatched`, like the press that completed it.
- **A repeat of a press that dispatched nothing** reports `NotHandled`, so a held unbound key still types.
- **A repeat whose stroke differs from the press**, such as one after a modifier changed, reports
  `NotHandled`.
- **`IgnoreAutoRepeat = false`** dispatches the repeats as presses, and **a call without a `KeyRepeatGate`**
  on Avalonia dispatches them as well, so the option has no effect there.

The WPF adapter observes key-down events alone, so it keeps the consumed press of a dispatcher until the next
press that reaches it. A key released while another window has the focus raises its key-up there, and a key
held across a window switch would then deliver a repeat that reports the stale outcome.
`CancelPendingChordOnFocusLoss(scope)` also forgets the press when the focus leaves `scope` or its window is
deactivated, as the Avalonia `KeyRepeatGate` resets, so the repeat reaches the control.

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

The `CommandId` of a key binding is the id of a command in the runner's catalog, so the line gives the host
this:

- A stroke that completes a bound chord starts the command with `runner.Start`, which returns at once and
  reports a failure of the command through the `CommandRunCompleted` event, so the key handler never sees one.
- A stroke bound to an id that the catalog of the runner does not hold, or to a command that needs arguments,
  is not consumed, because `runner.CanRun` is `false`.
- The next dispatcher of a chain then gets its turn, and the first stroke of a chord that only such commands
  can complete is not buffered.
- A stroke bound to a command whose [availability check](CommandsGuide.md#availability) names a reason is not
  consumed either. The command declares the check once on its descriptor, and the key, the menu and the
  palette read the same answer.
- A stroke bound to a command that its context does not support ([`WithSupport`](CommandsGuide.md#unsupported-commands-are-hidden))
  is not consumed either, because `runner.CanRun` is `false` for it, as for a dimmed one. The menus hide that command and the
  key does not run it.
- A key press appears in `CommandRunCompleted` with the same request as a run from a script or an agent.

`KeyStrokeDispatchOutcome.Dispatched` says that the dispatcher handed the command to `RunCommand`, and not how
the run ended. The check answers whether a run with no arguments can start, and the handler decides what the
check could not know, so a command can still end as `Unavailable` or `Failed` in `CommandRunCompleted`.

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

- It checks the host's catalog, which is written in code.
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

string shortcut = service.GetShortcutText(EditorCommandIds.IdOf(EditorCommand.Save));
```

The table holds literals and not `ToString()`, because the override file stores the id and `ToString()` is the
name of the member. Renaming a member would change every saved id, and the saved bindings would name commands
that do not exist. With a literal, the rename touches the key of the table and nothing the user saved. A test
of the host that walks `Enum.GetValues<EditorCommand>()` keeps the table complete.

## Dispatch and hosting

- `KeyBindingDispatcher` owns the pending-chord state but not the clock, and its remarks state the outcome
  contract. The package never times a chord out, so a host that never calls `CancelPendingChord` leaves the
  chord armed until the next stroke.
- A host calls `CancelPendingChord` on Escape, and may add an idle timer of its own. The host owns the timing
  policy because it belongs to the toolkit that raises the key events.
- **`CancelPendingChordOnFocusLoss` cancels a chord when focus leaves.**
  `CancelPendingChordOnFocusLoss(scope)` of each adapter cancels the pending chord, and on WPF forgets the
  consumed press of the dispatcher, when the focus leaves `scope` or its window is deactivated. So a chord
  never completes in a place the user did not start it. Focus that moves between two elements inside the scope
  keeps the chord, and the scope leaving the visual tree cancels it.
- **A popup of the scope counts as inside.** Each adapter counts a popup of the scope as inside, such as a
  context menu or a flyout whose placement target is in the scope. The method returns an `IDisposable` that
  detaches the handlers, and it runs on the UI thread.
- **The repeat gate treats a popup as outside.** Unlike the chord, the Avalonia `KeyRepeatGate` forgets the
  held keys when focus moves into a popup of its scope, such as a context menu or a flyout, because a key
  release that goes to a popup never reaches the scope.
- **The repeat gate forgets a key on any release.** It also forgets a key whose release reaches any element of
  the application, a popup or another window included. So a window with no focused element, which sees no
  focus loss when its command opens a popup, does not mistake the next press of that key for a repeat.
- **`PendingChord` and `PendingContext` expose the buffer.** `HasPendingChord` and `PendingChord` of a
  dispatcher or a chain expose the buffer for a status-bar hint. `PendingContext` names the context the
  buffered chord was started under, so a host with a routing policy of its own can abandon a chord whose
  context has become inactive.
- One chord resolves to at most one command per active context.
- A host that needs context-specific routing combines the mechanisms. Mutually exclusive modes inside one
  control use one dispatcher and the active context token.
- For panes that can each hold focus, a host composes one service and dispatcher per pane and evaluates them
  as a `KeyBindingDispatcherChain`, which copies and validates its dispatchers when it is built.
- The chain stops at the first dispatcher that dispatches the stroke or starts a chord.
- A stroke that continues a pending chord goes to the dispatcher that started it, so a lower-priority context
  can never steal a chord continuation. The [context-token design](KeyBindingContextDesign.md#3-decisions)
  says why the chain returns that dispatcher's outcome directly and when it abandons a stale buffer.
- **A wrong stroke ends the chord.** A stroke that does not continue the pending chord is consumed: the call
  reports `Abandoned`, so the stroke is not typed, a command bound to it on its own does not run, and the
  control's own binding for it does not act on half of a chord.
- **`AbandonedChord` names the dropped chord.** `AbandonedChord` of the dispatcher or of the chain holds the
  dropped combination, wrong stroke last, for a status message such as "(Ctrl+K, B) is not a command". The
  user presses the stroke again to use it alone.
- **A context change starts a fresh chord.** Between two strokes it differs, because the dispatcher drops the
  buffer and dispatches the stroke as a fresh one.
- A condition that can vary independently of a mode, such as a popup being open or a read-only document,
  belongs in the `CanRunCommand` predicate of `KeyBindingDispatcherHooks`, not in the context token, because
  the token is a single value. [Two commands on one chord](#two-commands-on-one-chord) shows how that puts two
  commands on one chord.
- A command whose predicate returns `false` does not consume the stroke, so the next dispatcher in a chain
  still gets its turn.
- The first stroke of a chord follows the same rule. The dispatcher buffers it only when at least one command
  under that prefix, in the active or the always-active context, passes the predicate, so a chord that cannot
  run never blocks a lower dispatcher's own binding of the stroke.
- The predicate can run for several commands on one stroke, because the dispatcher asks each command under a
  prefix until one passes. Keep it cheap and free of side effects.
- Await `ApplyAsync`, `ResetAsync`, and `ResetAllAsync`; the service runs overlapping calls one at a time, in
  the order they arrive. The remarks of
  [`IKeyBindingService`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/Bindings/IKeyBindingService.cs)
  state what a mutation publishes, when it raises `BindingsChanged`, and which malformed calls throw instead
  of returning a `KeyBindingOutcome`.

### Two commands on one chord

A catalog binds a chord to at most one command per active context, so it cannot say that `Escape` closes a
popup while one is open and clears the selection otherwise. The package has no `when` expression and no
first-command-wins rule, because the condition is the host's own state, which the dispatcher already asks the
host about. Give each condition a tier of a `KeyBindingDispatcherChain`, the higher-priority condition first,
and gate that tier with its `CanRunCommand` predicate:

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

While `isPopupOpen` is `false`, the popup tier does not consume `Escape`, and the editor tier runs its
command; while it is `true`, the popup tier runs first. Each tier keeps its own overrides and conflict
analysis, and a shortcut editor shows the bindings of each tier under the condition that gates it. A host that
owns both behaviors can instead bind the chord to one command whose handler branches on the condition. The
[context-token design](KeyBindingContextDesign.md#6-rejected-alternatives) says why the package keeps one
command per chord and context.

## Logging

The `logger` parameter of `KeyBindingService.CreateAsync` accepts an optional
`Microsoft.Extensions.Logging.ILogger`; diagnostics are discarded when none is supplied. The package takes its
event ids from its block of the [log event ids](ArchitectureGuide.md#log-event-ids) registry, and each message
declares its id and text on the `LoggerMessage` attribute that produces it, in `KeyBindingMapBuilder`,
`KeyBindingOverrideCodec` and `KeyBindingService`.

A persisted binding of more than `KeyChord.MaxStrokes` strokes is skipped whole and logs the
`ChordTooLong` warning, so a corrupt or hostile document cannot build an unbounded chord. A binding that holds
a gesture beside another stroke, or a modifier double tap with modifiers, is skipped whole and logs the
`InvalidGesture` warning.
