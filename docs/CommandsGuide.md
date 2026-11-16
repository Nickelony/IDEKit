# Commands guide

`Nickelony.Toolkit.Commands` names the operations of an application once, so a key, a menu, a palette entry, a
script and an AI agent all run the same command. A command has an id, a record for its arguments and a value for
its answer, and a runner reports how each run ended instead of throwing. This guide owns the rules a host follows
when it writes commands, and what breaks when it ignores one.

These are not WPF or Avalonia commands. A UI command object can wrap a run, but the operation lives in the catalog,
where every surface finds it. The package references `Nickelony.Toolkit.AsyncCoordination` for the dispatcher contract
and `Nickelony.Toolkit.Operations` for the progress of a run, so a host with no editor takes it as it is.

## Example

```csharp
using System.ComponentModel;
using Nickelony.Toolkit.Commands;

var selection = new List<int> { 4, 5 };

CommandDescriptor rotate = CommandDescriptor
    .Create<RotateRoomsArguments, RoomList>(
        "rooms.rotate",
        CommandKind.Action,
        (arguments, context, cancellationToken) =>
        {
            IReadOnlyList<int> rooms = arguments.Rooms ?? selection;

            if (rooms.Count == 0)
                throw new CommandUnavailableException("No rooms are selected. Pass 'rooms' or select a room.");

            return Task.FromResult(new RoomList(rooms));
        }
    )
    .WithTitle("Rotate rooms")
    .WithCategory("Rooms")
    .WithDescription("Turns the given rooms, or the selected ones, by quarter turns. Prefer it to moving the rooms one at a time.")
    .WithAvailability(() => selection.Count == 0 ? "No rooms are selected. Select a room." : null);

CommandDescriptor clockwise = CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new RotateRoomsArguments(-1));

var runner = new CommandRunner(new CommandCatalog([rotate, clockwise]));

Console.WriteLine(rotate.ParameterSchema);

CommandRunResult result = await runner.RunAsync(CommandRunRequest.Create("rooms.rotate", new RotateRoomsArguments(1, [12, 13])));

Console.WriteLine($"{result.Outcome} {result.Value}"); // Completed {"rooms":[12,13]}

public sealed record RotateRoomsArguments(
    [property: Description("Quarter turns. A negative value turns clockwise.")] int QuarterTurns,
    [property: Description("Room ids. Omit to use the selected rooms.")] IReadOnlyList<int>? Rooms = null
);

public sealed record RoomList(IReadOnlyList<int> Rooms);
```

`Create` names the command and gives its handler, which receives the bound record, a context and the caller's
token. `WithTitle` and `WithCategory` add the text that a palette or a shortcut editor shows, `WithDescription` the text
that an agent reads, and `WithAvailability` the question a key or a menu asks before it runs the command. The runner returns
the answer as JSON in `Value`, and the schema printed above is generated from the record. The code blocks of this guide
continue this program and share its variables. A `using` line of a later block belongs at the top of the file and a
type of a later block at the bottom, as C# requires of a program that starts with statements.

```json
{"type":"object","properties":{"quarterTurns":{"type":"integer","description":"Quarter turns. A negative value turns clockwise."},"rooms":{"type":["array","null"],"items":{"type":"integer"},"default":null,"description":"Room ids. Omit to use the selected rooms."}},"required":["quarterTurns"],"additionalProperties":false}
```

## One command, many surfaces

Every surface builds a `CommandRunRequest` and gives it to the runner:

| Surface | What the host sends |
| --- | --- |
| Key, menu, palette | The id of a preset: `rooms.rotateClockwise`. |
| Agent | The id `rooms.rotate` and the arguments as a JSON object. |
| Text | The id, a space and the arguments on one line: `rooms.rotate {"rooms":[12,13],"quarterTurns":-1}`. |
| Script | A script host, such as a Lua one, can build the same request from a table. The package ships no script binding, and the [script tool](#batch-commands-with-a-script) of the agent bridge builds the request from a Lua table. |

```csharp
using System.Text.Json;

CommandRunRequest fromKey = new("rooms.rotateClockwise");

using JsonDocument agentArguments = JsonDocument.Parse("""{"rooms":[12,13],"quarterTurns":-1}""");
CommandRunRequest fromAgent = new("rooms.rotate", agentArguments.RootElement);

CommandRunRequest.TryParse("""rooms.rotate {"rooms":[12,13],"quarterTurns":-1}""", out CommandRunRequest? fromText, out _);

Console.WriteLine(fromAgent == fromText); // True
```

This package ships no agent bridge. [`Nickelony.Toolkit.Commands.Mcp`](#the-agent-bridge) serves the commands of a runner
to an AI agent as far as a rule of the host exposes them, and refuses interactive commands and presets whatever the rule says.

## The rules of a command

Each rule is part of the contract between a host and its commands, and each says what breaks when a host ignores it.

### A dialog collects, then the command runs

A command never opens a dialog. A dialog, a palette prompt or the tool call of an agent collects the arguments, and
then the host runs the command with them.

A command that opens a window waits for a click that a script, an agent and a replay never make, so the run hangs
there. The recorded request does not describe the run either, because the answers lived in the window.

A command that still needs a person is `Interactive`, either because it waits for a click or because it must not run
unattended. The kind says that someone must be present, and a bridge for agents refuses it. Moving the window out of
the command turns it into a dialog that runs an `Action` command.

### Targets are parameters

The record names every target, such as the ids of the rooms to rotate, and the selection only fills an omitted
target. An explicit target always wins over the selection. The handler of the example above reads
`arguments.Rooms ?? selection`, and the default `= null` in the record is what lets a caller omit `Rooms`.

A member without a default value is `required` in the schema, even when its type is nullable. `IReadOnlyList<int>? Rooms`
without `= null` still has to be sent, as `null` at the least.

```csharp
async Task<CommandRunResult> RunText(string text) =>
    CommandRunRequest.TryParse(text, out CommandRunRequest? request, out string? error)
        ? await runner.RunAsync(request)
        : new CommandRunResult(CommandRunOutcome.InvalidArguments, message: error);

CommandRunResult bySelection = await RunText("""rooms.rotate {"quarterTurns":1}""");
Console.WriteLine(bySelection.Value); // {"rooms":[4,5]}

selection.Clear();

CommandRunResult nothing = await RunText("""rooms.rotate {"quarterTurns":1}""");
Console.WriteLine($"{nothing.Outcome}: {nothing.Message}"); // Unavailable: No rooms are selected. Pass 'rooms' or select a room.
```

A command that reads only the selection cannot be told which rooms to rotate. An agent has no selection to set, a
recorded request replays against whatever is selected later, and a preset cannot fix the target.

### A command returns data

The handler returns a value that serializes, such as the ids of the rooms it created, so a caller sees what it
changed. The answer is written with the rules of the arguments: camelCase names, enums as strings, and the declared
type of the handler. A `null` answer gives a `Value` of JSON kind null, while a command that returns nothing gives no
`Value` at all.

A command with nothing to say, such as one that opens a window for a person, uses `CreateWithoutResult`, which refuses
the kind `Query` because a query answers with data. A command that produces binary output attaches it through the
`CommandContext` that its handler receives, so a viewport capture can return an image:

```csharp
byte[] png = [0x89, 0x50, 0x4E, 0x47];
var windows = new List<string>();

CommandDescriptor capture = CommandDescriptor.Create<CaptureInfo>(
    "view.capture",
    CommandKind.Query,
    (context, cancellationToken) =>
    {
        context.Attach("viewport.png", "image/png", png);

        return Task.FromResult(new CaptureInfo(640, 480));
    }
);

CommandDescriptor settings = CommandDescriptor.CreateWithoutResult(
    "window.settings",
    CommandKind.Interactive,
    (context, cancellationToken) =>
    {
        windows.Add("settings");

        return Task.CompletedTask;
    }
);

var viewRunner = new CommandRunner(new CommandCatalog([capture, settings]));

CommandRunResult shot = await viewRunner.RunAsync(new CommandRunRequest("view.capture"));
CommandRunResult shown = await viewRunner.RunAsync(new CommandRunRequest("window.settings"));

Console.WriteLine($"{shot.Value} {shot.Attachments[0].MediaType}"); // {"width":640,"height":480} image/png
Console.WriteLine(shown.Value is null);                              // True

public sealed record CaptureInfo(int Width, int Height);
```

A command that answers only with success leaves an agent to read the state again to learn what happened. The
context keeps the memory it is given, so a handler does not reuse the buffer, and a run keeps its attachments only
when it completes.

A host reads an answer back with `ReadValue<T>()`, which applies the rules that wrote it. A default `Deserialize` reads a
member the answer lacks as zero and says nothing, while `ReadValue` throws a `JsonException`. A `CommandRunResult`
compares by reference, so a host compares `Outcome` and the raw text of `Value`, as the replay below does.

```csharp
CaptureInfo? info = shot.ReadValue<CaptureInfo>();

Console.WriteLine(info?.Width); // 640
```

### Unavailable says why

A command that cannot run now throws `CommandUnavailableException` with a reason that says what to change, such as
the message of the example above. The run ends as `Unavailable`, and the caller reads the reason from `Message`. A reason
that comes from a failure, such as a refused write, keeps the failure as the inner exception, and the result reports it as
`Exception`.

A handler that rejects an argument which bound, such as the id of a room the level lacks, throws
`CommandInvalidArgumentsException` with a reason that names the argument and says what to pass. The run ends as
`InvalidArguments` and the caller reads the reason from `Message`, as for an argument that does not bind. Any other
exception a handler throws ends the run as `Failed`, which tells the caller of a defect of the host.

| Outcome | The run ended because | The caller |
| --- | --- | --- |
| `Completed` | The handler returned. `Value` holds its answer. | Reads the answer. |
| `Canceled` | The caller's token was canceled before the handler started or while it ran. | Asked for it. |
| `Unavailable` | The state the command needs is missing, the availability check names a reason, or the dispatcher refused the work. `Message` says why. | Changes the state and tries again. |
| `NotFound` | The catalog holds no command with the id. | Fixes the id. |
| `InvalidArguments` | The arguments do not bind, or the handler rejected one that bound. `Message` names the field. | Fixes the arguments. |
| `Failed` | The handler threw, or the answer or the undo step failed. `Exception` holds the cause. | Reports a defect. |

`Unknown` is the zero value, so a result built without an outcome never reads as `Completed`; no run ends as it.

```csharp
Console.WriteLine((await RunText("rooms.spin")).Outcome);                                      // NotFound
Console.WriteLine((await RunText("""rooms.rotate {"quarterTurns":"x"}""")).Outcome);           // InvalidArguments
Console.WriteLine((await RunText("""rooms.rotate {"quarterTurns":1,"room":[2]}""")).Message);  // Invalid argument 'room': ...
```

A missing selection reported as an `InvalidOperationException` ends as `Failed`, which an agent reads as a defect in
the host and cannot act on. Like every outcome enum, `CommandRunOutcome` can grow, so a `switch` over it keeps a
default branch ([growth routes](ArchitectureGuide.md#growth-routes)).

### Availability

A key, a menu item and the palette send a request with no arguments, and none of them can ask why it failed. A command
declares the question they ask once, on its descriptor, with `WithAvailability`. The check returns `null` when a run
with no arguments can start and the reason when it cannot, as the example above does for the selection:

```csharp
selection.Clear();

Console.WriteLine(runner.CanRun("rooms.rotateClockwise"));  // False
Console.WriteLine(clockwise.GetUnavailableReason());        // No rooms are selected. Select a room.

CommandRunResult keyResult = await runner.RunAsync(new CommandRunRequest("rooms.rotateClockwise"));

Console.WriteLine($"{keyResult.Outcome}: {keyResult.Message}");  // Unavailable: No rooms are selected. Select a room.
```

The check answers that question and no other:

- A run that sends no arguments, or a JSON `null`, asks the check on the dispatcher thread before the undo step opens. A
  reason ends the run as `Unavailable` with no undo step and no handler, and a check that throws ends it as `Failed`.
- A run that sends arguments skips the check, and the handler decides, because only the handler can tell whether the
  arguments name something that exists.
- `CommandRunner.CanRun(id)` is `true` when the catalog holds the command, a request without arguments binds and the
  check names no reason. A check that throws counts as `true`, so the run starts and reports the fault through `Ran`.
- A preset has the check of its target.
- A key press and a palette listing ask the check, so it reads state and does no work.

### Reads are commands

A command of kind `Query` reads state and changes nothing. The rooms, the sectors and the objects that an agent needs
to see are `Query` commands, so it can check what it changed.

A run of a `Query` opens no undo step. A query that changes state therefore escapes the undo history.

A query answers with a bounded record, because an agent reads the answer into its context. The sample's
[query commands](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleQueries.cs) read a
document, its selection and its diagnostics: each takes the document as an optional path, cuts a long text or a long list
to a parameter with a default, and sets a flag when it cut.

### One run is one undo step

`CommandRunnerOptions.UndoGroupFactory` opens the undo group of a run. The runner calls it with the descriptor that
the request named, which for a preset is the preset, and it disposes the group it returns when the run ends. The order
of one run is:

1. The runner binds the arguments. A run that cannot bind, or whose command is missing, ends here and opens no step.
2. A request without arguments asks the [availability check](#availability). A reason ends the run as `Unavailable`, and
   a check that throws ends it as `Failed`. Neither opens a step.
3. The factory opens the step, for an `Action` or `Interactive` command. A factory that returns `null` opts the command
   out, and a factory that throws ends the run as `Failed` before the handler starts.
4. The handler runs.
5. The runner disposes the group once, whatever the outcome, and then raises `Ran`.

```csharp
using Nickelony.Toolkit.AsyncCoordination.Threading;

// Runs on the UI thread of a host with a message pump: the constructor throws on a thread
// without a synchronization context.
IUiDispatcher dispatcher = new SynchronizationContextDispatcher();

var steps = new List<string>();

var uiRunner = new CommandRunner(
    new CommandCatalog([rotate]),
    new CommandRunnerOptions
    {
        Dispatcher = dispatcher,
        UndoGroupFactory = descriptor =>
        {
            steps.Add($"open {descriptor.Id}");

            return new UndoStep(() => steps.Add($"close {descriptor.Id}"));
        },
    }
);

uiRunner.Ran += (_, e) => steps.Add($"ran {e.Result.Outcome}");

await uiRunner.RunAsync(CommandRunRequest.Create("rooms.rotate", new RotateRoomsArguments(1, [7])));

Console.WriteLine(string.Join(", ", steps)); // open rooms.rotate, close rooms.rotate, ran Completed

public sealed class UndoStep(Action close) : IDisposable
{
    public void Dispose() => close();
}
```

`dispatcher` is the `IUiDispatcher` of the host. A WPF or Avalonia host passes `UiDispatcher.FromCurrent()` from
`Nickelony.Toolkit.AsyncCoordination.Wpf` or `Nickelony.Toolkit.AsyncCoordination.Avalonia`, created on the UI thread,
and a host with a pump of its own passes the `SynchronizationContextDispatcher` of the example, created on the thread
that runs the pump. A console program has no pump, so the example throws `InvalidOperationException` there.

The step covers failure and cancellation. The changes a handler made before it failed or was canceled belong to the
step, so the user can undo them. A host that wants a command to be atomic rolls back inside the handler. A group that
throws from `Dispose` turns the run into `Failed`, because the step cannot be trusted, and when the run had already
failed, the exception is an `AggregateException` of both faults.

A host that keeps [undo histories](UndoGuide.md) passes `UndoCommandSet.CreateGroup` of
[`Nickelony.Toolkit.Undo.Commands`](UndoGuide.md#the-command-bridge) here, or `BeginGroup` of its `UndoTracker`, so one
command is one undo of everything it records: the typing it makes, the
[workspace edits](DocumentViewsGuide.md#undoing-an-edit-across-files) it applies across files, renames included, and the
operations of a tree. The command that undoes a step opens no group itself.

Without the factory, each edit of a command pushes an undo step of its own, and one command takes several undos to
revert. The runner holds no queue, so overlapping runs open overlapping steps, and a queue in the runner would
deadlock an interactive handler that waits for a dialog which runs an action. A host whose undo history cannot overlap
serializes the calls it makes itself. The [agent bridge](#one-action-at-a-time) serializes its own, and a key press or a
menu click during an agent's action still overlaps it.

The [undo guide](UndoGuide.md#the-command-bridge) describes the package that supplies the factory and registers the undo
and redo commands.

### One run at a time

A command that two runs must not share, such as a build or a process, is declared with `WithSingleRun`. While a run of it
is under way, the runner ends another request for it as `Unavailable` and starts no handler, with the message
`'Build level' is already running.`. The claim ends when the run does, before `Ran` is raised, so a subscriber of `Ran`
can start the command again.

```csharp
var gate = new TaskCompletionSource();

CommandDescriptor build = CommandDescriptor
    .CreateWithoutResult("level.build", CommandKind.Action, async (context, cancellationToken) => await gate.Task)
    .WithTitle("Build level")
    .WithSingleRun();

var buildRunner = new CommandRunner(new CommandCatalog([build]));

Task<CommandRunResult> first = buildRunner.RunAsync(new CommandRunRequest("level.build"));

Console.WriteLine(buildRunner.GetUnavailableReason("level.build")); // 'Build level' is already running.
Console.WriteLine((await buildRunner.RunAsync(new CommandRunRequest("level.build"))).Outcome); // Unavailable

gate.SetResult();
await first;
```

- `CommandRunner.GetUnavailableReason` returns that sentence while the run is under way, and `CanRun` is `false`, so a menu
  item and a palette entry show the command busy. The runner raises `StateChanged` for the command when the claim starts and
  when it ends.
- The setting is per descriptor. A preset does not take it from its target, and a request under a former id counts as a run
  of the command.
- A run that is canceled, fails or never starts releases the claim. The setting limits the runs of one runner and not those of
  another.

## Presets

Keys, menus and the palette cannot ask for an argument, so they run commands that need none. `CommandDescriptor.Preset`
gives one of them a target with its arguments filled in:

- The preset has the kind and the availability check of its target, and it runs the handler of its target whether or
  not the catalog lists the target. It has no title, category or description until it is given one.
- The preset takes no arguments, so its schema is an empty object. A request that sends a member, or a value that is no
  object, gets `InvalidArguments`, as it does for a command with no arguments.
- The arguments record must be the one the target takes. A preset of a preset, and a preset of a command with no
  arguments, are refused when the descriptor is created.
- The preset keeps the arguments out of key bindings, so a saved binding names an id and nothing else.

`RunsWithoutArguments` tells whether a request without arguments binds. It is `true` for a preset, for a command that
takes no arguments and for one whose record gives every member a default, and a palette lists exactly those commands.
`CommandRunner.CanRun` adds the availability check, so it is `true` for exactly the commands a key can start now. A key
hook that asks it lets the stroke of any other command fall through, where a key bound to a command that needs arguments
would get `InvalidArguments` on every press. The key path is `runner.Start`, which starts the command and returns:

```csharp
selection.Add(8);

runner.Ran += (_, e) => Console.WriteLine($"{e.Request} -> {e.Result.Outcome}");

runner.Start(new CommandRunRequest("rooms.rotateClockwise")); // rooms.rotateClockwise -> Completed
```

## Renaming and finding commands

A request, a key binding and a recent entry keep the id of a command, so a rename that drops the old id strands them.
`WithFormerIds` lists the ids a command answered to, and `CommandCatalog` resolves each of them to the command:

```csharp
CommandDescriptor renamed = rotate.WithFormerIds("level.rotateRooms").WithSearchAliases("spin rooms", "turn rooms");

var renamedRunner = new CommandRunner(new CommandCatalog([renamed]));

CommandRunResult old = await renamedRunner.RunAsync(CommandRunRequest.Create("level.rotateRooms", new RotateRoomsArguments(1, [3])));

Console.WriteLine($"{old.Outcome} {renamed.Id}"); // Completed rooms.rotate
```

- **A former id resolves wherever the catalog does.** `RunAsync`, `CanRun`, a replay of a recorded request and the agent bridge
  find the command by it, and a rule that hides the command hides it under its former ids too. A list shows the current id
  only, and `Ran` reports the request as sent.
- **A catalog refuses an ambiguous id.** The constructor, and `MutableCommandCatalog.Register`, throw when a former id is
  the id of another command or a former id of one. A host that implements `ICommandCatalog` resolves former ids the same way.
- **Stored data follows the rename.** [Key binding overrides](KeyBindingsGuide.md#former-command-ids) and the recent entries of
  the [command palette](QuickPickGuide.md#the-command-palette) keep working under the old id, so the host never rewrites a
  user's files.
- **Search aliases are other names a person may type.** `WithSearchAliases` adds words that the palette and the `filter` of the
  agent bridge's `list_commands` match after the title and the category. An alias is shown nowhere.

## Commands that come and go

A host that loads scripts or plugins registers their commands while it runs. `MutableCommandCatalog` takes a batch of
commands and returns a handle that removes exactly that batch, so a contributor that disposes its handle leaves every
other command in place:

```csharp
var catalog = new MutableCommandCatalog();
var runner = new CommandRunner(catalog);

CommandDescriptor format = CommandDescriptor.CreateWithoutResult("acme.format", CommandKind.Action, (_, _) => Task.CompletedTask);

IDisposable plugin = catalog.Register([format], contributor: "acme"); // "acme.format" is listed and runs

plugin.Dispose(); // "acme.format" is gone; disposing again does nothing
```

- **The list is a snapshot.** `Descriptors` never changes after a caller got it, and each change swaps in a new
  list, so a menu or an agent that reads it on another thread sees a complete list.
- **The event comes after the change.** `CommandsChanged` is raised after the new list is visible, outside the
  catalog's lock and on the thread that registered or disposed, so a UI-bound subscriber marshals the call. A
  subscriber that throws changes nothing: the later subscribers run, the change returns its handle, and the exception
  goes to the `reportFault` callback of the constructor. The `CommandsChangedEventArgs` carry `AddedIds`,
  `RemovedIds`, `ReplacedIds` and the `Contributor` that was given to `Register`, which is `null` when none was. Two
  threads that change the catalog at once can raise their events in either order, so a subscriber that needs the
  current state reads `Descriptors`.
- **A clash throws and changes nothing.** `Register` applies the rules of `CommandCatalog`: it throws
  `ArgumentException` for an id that is in the catalog or twice in the batch, and for a former id that is the id or
  a former id of another command.
- **A fixed catalog stays fixed.** `CommandCatalog` is the right choice for a host whose commands are known when it
  starts. A host with other needs implements `INotifyingCommandCatalog` itself and raises `CommandsChanged` with
  the same meaning.

### Ids of a contributor

The catalog holds one flat set of ids, compared ordinally, so several contributors share it by convention:

- **A contributor prefixes the ids of its commands with its own id.** The plugin `acme` registers `acme.format`, not
  `format`, so no two contributors collide and a person reading a request or a key binding file sees whose command it
  is.
- **A localization file name is a contributor id without dots.** `Localizer` ends the file name at the first dot of a
  key, as the [localization guide](LocalizationGuide.md#files-and-keys) explains, so the strings of `acme.tools`
  live in the file `acmetools`.
- **Quick-pick prefixes and context tokens are global.** A prefix picks a [mode](QuickPickGuide.md#modes) for the
  whole controller, which refuses two modes with one prefix, and a [context token](KeyBindingsGuide.md#contexts)
  names a state of the whole host, so a contributor chooses values that no other contributor uses.
- **A former id counts for collisions.** A command answers to its former ids
  ([renaming](#renaming-and-finding-commands)), so a contributor that registers an id which another command once
  had is refused like one that registers a current id.

## Titles that follow the state

A command that names its effect by the state of the host, such as Pin Tab and Unpin Tab, gives `WithContextTitle` a function
that returns the title for the state now, or `null` for the plain `Title`:

```csharp
bool pinned = false;

CommandDescriptor pin = CommandDescriptor
    .CreateWithoutResult("tab.pin", CommandKind.Action, (context, cancellationToken) => Task.CompletedTask)
    .WithTitle("Pin tab")
    .WithContextTitle(() => pinned ? "Unpin tab" : null);

Console.WriteLine(pin.GetContextTitle() ?? pin.Title); // Pin tab

pinned = true;

Console.WriteLine(pin.GetContextTitle() ?? pin.Title); // Unpin tab
```

A menu item and a palette entry show the context title, and the host calls `CommandRunner.RaiseStateChanged` when the answer
changes, as for the availability check. A title hook that translates titles reads the English text from `GetContextTitle`
and looks it up. The agent bridge and the operation tracker use `Title`, because they read no state of the user interface.

## Menus and toolbars

A menu item and a toolbar button run a command with no arguments, so a descriptor carries what they show beyond the
title, and `Nickelony.Toolkit.Commands.Surface` turns a catalog into the menus and toolbars:

```csharp
using Nickelony.Toolkit.Commands.Surface;

bool wrapped = false;

CommandDescriptor wrap = CommandDescriptor
    .CreateWithoutResult("view.wordWrap", CommandKind.Action, (context, cancellationToken) => Task.CompletedTask)
    .WithTitle("Word wrap")
    .WithAccessKey('W')
    .WithMenuPlacement("View/Text", beginsGroup: true)
    .WithToolbarPlacement("Main")
    .WithIcon("wrap")
    .WithChecked(() => wrapped);

var menuRunner = new CommandRunner(new CommandCatalog([wrap]));
using var surface = new CommandSurface(menuRunner);

SurfaceCommand item = (SurfaceCommand)((SurfaceMenu)surface.Menus[0].Entries[0]).Entries[0];

Console.WriteLine($"{item.HeaderText} {item.IsChecked}"); // _Word wrap False

wrapped = true;
menuRunner.RaiseStateChanged("view.wordWrap");

Console.WriteLine(item.IsChecked); // True
```

- **Placement names a menu path or a toolbar.** `WithMenuPlacement("View/Text")` lists the command in the `Text` submenu
  of the `View` menu, and `beginsGroup` puts a separator before it unless it is the first entry. Menus, submenus and
  toolbars appear in the order the catalog first names them, and a command with no placement is in none of them.
- **A command that needs arguments cannot be placed.** A menu item sends none, so `WithMenuPlacement` and
  `WithToolbarPlacement` refuse it; a preset of it is placed instead.
- **The title stays plain text.** `WithAccessKey` names one letter or digit of it, and the surface marks its first
  occurrence with an underscore in `HeaderText`, which a WPF or an Avalonia header displays as an access key. A title
  that lacks the character carries no mark.
- **The icon is a key.** `WithIcon` stores the host's key, and the icon factory that the host gives the emitter turns it
  into an image, so the library reads no resource.
- **The checked state and the availability are polled.** `WithChecked` and `WithAvailability` are functions of the host,
  so nothing tells a menu that they changed. The host calls `CommandRunner.RaiseStateChanged` with the id of the command,
  or without one when any may have changed; `StateChanged` is raised on the dispatcher thread when the runner has one.
  The WPF and Avalonia emitters also refresh the surface when a menu opens.
- **The shortcut and the translated title are hooks.** `CommandSurfaceHooks.GetShortcutText` takes the display text of the
  host's key bindings, as the palette does, so `Commands` and `KeyBindings` still reference neither the other. The host
  calls `CommandSurface.Refresh` when a binding or the language changes, and `Rebuild` for the menu headers.
- **A catalog that changes implements `INotifyingCommandCatalog`.** The surface rebuilds and raises `Rebuilt` after the
  catalog raises `CommandsChanged`, and an emitter writes its controls again. The rebuild runs on the dispatcher thread
  of the runner when it has one, whichever thread changed the catalog, and a fault of it goes to the `reportFault`
  callback of the surface.
  [`MutableCommandCatalog`](#commands-that-come-and-go) is the implementation for a host that registers commands at
  run time.

`Nickelony.Toolkit.Commands.Surface.Wpf` and `Nickelony.Toolkit.Commands.Surface.Avalonia` write the model as controls from
one shared source: `CommandSurfaceEmitter.CreateMenu(surface)` returns the menu bar and
`CreateToolbar(surface, "Main")` a toolbar. A menu item binds to the `ICommand` of its command, which starts the
command on the runner and follows its availability. A checked item shows the state of the command and reports it to
automation as its toggle state, in WPF and Avalonia. The control toggles itself on a click, and the surface writes the state
of the command back, so the check mark follows the host.

### Context menus

A context menu lists the commands a host names for the moment it opens, so it is built from ids and not from placements.
`CommandSurfaceEmitter.CreateContextMenu` takes a function that returns the entries, and writes the menu again each time it
opens. The model behind it is `CommandSurface.CreateContextMenu`:

```csharp
IReadOnlyList<ContextMenuEntry> entries =
[
    "view.wordWrap",
    ContextMenuEntry.Separator,
    ContextMenuEntry.ForSubmenu("File", ["view.wordWrap"], accessKey: 'F'),
];

using SurfaceContextMenu open = surface.CreateContextMenu(entries);

Console.WriteLine(open.Entries.Count); // 3
```

In a WPF or Avalonia host the call is `control.ContextMenu = CommandSurfaceEmitter.CreateContextMenu(surface, () => entries)`.
The control then opens the menu on a right click and on the menu key, which is the behavior of the toolkit for any context menu
(Shift+F10 where the toolkit and the platform map it). The rules are these:

- **A command is listed by id.** An id of the catalog or a former id of a command lists it, a command with no placement is
  listed too, and an unknown id or a command that needs arguments throws an `ArgumentException`.
- **A separator never comes first, last or twice in a row.** `CreateContextMenu` drops it, and drops a submenu left with no
  entry, so a host that leaves some commands out for its state needs no bookkeeping for the separators between them.
- **An empty list does not open the menu.**
- **Each opening reads the state again.** The titles, the shortcuts, the availability and the check marks are those of that
  moment, and the surface follows the commands of the open menu until it closes. A closed menu holds nothing of the surface.

### The native menu bar

macOS draws the menu bar itself, and a Linux desktop may draw a global menu. `NativeMenuEmitter.Attach` in
`Nickelony.Toolkit.Commands.Surface.Avalonia` writes the menus of a surface into a `NativeMenu` that the host owns, and the host
assigns it with `NativeMenu.SetMenu`:

```csharp
var nativeMenu = new NativeMenu();

using IDisposable subscription = NativeMenuEmitter.Attach(
    nativeMenu,
    surface,
    new NativeMenuOptions { GetGesture = id => gestures.GetValueOrDefault(id) });

NativeMenu.SetMenu(window, nativeMenu);
```

- **The host keeps one native menu.** macOS refuses a second native menu for one window, so a rebuilt surface is written again
  into the same object.
- **An item has no access key.** The text is the plain title with each underscore doubled, because the platform reads a lone
  underscore as a mark.
- **The shortcut is a gesture.** The platform draws the key gesture of an item, such as `Cmd+S`, and not the display text of the
  key bindings, so `NativeMenuOptions.GetGesture` maps a command id to the `KeyGesture` of its first binding.
- **The platform asks before it shows a menu.** The emitter refreshes the surface then, so a state the host changed without
  a notice is read.

A menu or a toolbar follows the surface from its creation until it leaves its window, because the surface and its
commands outlive a window and would otherwise keep the closed window alive through the handlers of the controls. A
control that is shown again is written from the surface at once, and a control that was never shown follows the
surface until it is.

## Arguments and the schema

The arguments arrive as JSON and bind to the record with one set of rules, which the schema describes:

| Rule | Effect |
| --- | --- |
| Member names are camelCase and match without regard to case. | `QuarterTurns` and `quarterTurns` both bind. |
| A number is a JSON number. | `"3"` for an `int` is refused. |
| An enum is a camel-case string. | `0` and an unknown name are refused. |
| A member the record lacks is an error. | A misspelled optional name fails instead of falling back to its default. |
| A non-nullable member refuses `null`. | `{"quarterTurns":null}` fails. |
| A constructor parameter without a default is required. | `{}` fails and names `quarterTurns`. |
| A constructor that throws an `ArgumentException` refuses the value. | The run ends as `InvalidArguments` with the message of the exception. |

Arguments that are no JSON object, such as an array, end as `InvalidArguments`. The text after the field name in the
`Message` of the result is the wording of the serializer, which names the .NET type of the record. The
[agent bridge](#what-an-agent-sees) words an unknown member itself. The arguments type must serialize as a JSON object, so `Create` throws an
`ArgumentException` for a number, a string or a list.

`ParameterSchema` is a JSON Schema object that the package generates from the record on first read, so it cannot
drift from the code:

- A `[Description]` on a member, on a positional record parameter or on the record becomes a `description`. A parameter
  needs no `property:` target, and a description on both the property and its parameter takes the one on the property.
- A command with no arguments and a preset give an object with no members.
- A member with a converter of its own reads as an unconstrained schema that keeps its description.

`ResultSchema` is the same kind of schema for the answer of a command, generated from its result type, and it is
`null` for a command that answers with nothing. A preset has the schemas of its target.

The package binds through reflection by default, so that path does not trim or run under native AOT. The overloads of
`CommandDescriptor.Create` that take a `JsonTypeInfo<TArguments>` and a `JsonTypeInfo<TResult>` from a source-generated
`JsonSerializerContext` bind, serialize and generate the schemas through that context instead. The options of the
context then decide the rules, so it sets the ones the reflection path sets: camel-case names that match without
regard to case, strict numbers, an error for an unmapped member, nullable annotations, required constructor
parameters and string enums with camel-case names. The package depends on a newer `System.Text.Json` than the `net8.0`
runtime ships, because the schema generator is not in that runtime, and no other package of the repository takes the
dependency.

## Threads and the dispatcher

`CommandRunnerOptions.Dispatcher` decides which thread runs a handler:

- With a dispatcher, the handler starts on the dispatcher thread whichever thread calls, so a bridge can call from
  any thread. The answer is serialized and the undo step closed on that thread too, while the arguments bind on the
  calling thread.
- Without one, the handler starts on the calling thread, and the task of `RunAsync` is already complete when a handler
  that never awaits returns, so a caller that cannot await reads the result at once.
- A handler continues wherever its own awaits resume.
- A caller on the dispatcher thread runs inline and must not block that thread on the returned task, because the run may
  need the thread again to close its undo step.
- `Start` on the dispatcher thread, or on a runner without a dispatcher, has run a handler that never awaits when it
  returns. From another thread it returns once the work is queued, so code that needs the effect awaits `RunAsync`.
- A dispatcher that refuses the work, as one does while it shuts down, ends the run as `Unavailable` and starts no handler.

Cancellation belongs to the caller. A token canceled before the call gives `Canceled` even for an unknown id, and one
canceled while the handler runs gives `Canceled` when the handler observes it. A handler that throws
`OperationCanceledException` while the caller's token is not canceled ends as `Failed`, because a timeout of its own is
not a cancellation by the caller. `Start` passes no token.

## Ran: the single history

`CommandRunner.Ran` is raised once for every run of `Start` and `RunAsync`, whatever the outcome, with the request and
the result. It is the log panel, the macro recorder and the audit trail of the runner from one event, and it is the
only place where a key press can see a failure, because `Start` returns nothing.

- The event is raised after the result is final and the undo step closed, and before the task of `RunAsync` completes.
- With a dispatcher it is raised on the dispatcher thread, also for a run that ends before its handler starts. If the
  dispatcher refuses that visit, or the runner has none, it is raised on the thread that finished the run.
- A subscriber that throws changes no result and reaches no caller. The runner contains the exception, hands it to
  `CommandRunnerOptions.ReportFault` when the host set one, and goes on to the next subscriber.
- Subscribers can run on several threads at once when there is no dispatcher, because runs overlap.

## Started and operations

`CommandRunner.Started` is raised once for every run whose command was found and whose arguments bound, immediately before
its handler starts, and a run that ends earlier raises `Ran` alone. With a dispatcher it is raised in the same visit
that starts the handler. A subscriber that throws is contained as for `Ran`.

`CommandRunnerOptions.Operations` takes an `OperationTracker`. The runner then begins a cancelable operation for each
such run, titled with the command title or its id, and `StartedEventArgs.OperationId` names it. A cancel request of
the tracker cancels the token of the run, and the operation ends with the run: completed, canceled, or failed with the
message of the result. The [operations guide](OperationsGuide.md) owns the tracker.

### Report progress

A handler that runs long reports how far it is through its `CommandContext`:

```csharp
CommandDescriptor.Create<CompileResult>("level.compile", CommandKind.Action, async (context, cancellationToken) =>
{
    context.Report(0.25, "Compiling the rooms.");
    // ...
    context.Report(1, "Writing the level.");

    return result;
});
```

The fraction runs from 0 to 1 and is clamped, and `null` means that the amount of work is unknown. A message of `null` keeps
the previous status line. Each report goes to two places:

- **The operation of the tracker.** With `CommandRunnerOptions.Operations`, a report sets the progress and the status line of
  the operation, so a progress bar of the host follows the run.
- **The caller of the run.** `CommandRunner.RunWithProgressAsync` takes an `IProgress<CommandProgress>` that receives each
  report on the thread that made it. The agent bridge passes the progress of the call it serves.

A listener that throws never reaches the handler. A report with no listener costs nothing.

## The text form and replay

A request prints with `ToString()` and parses back with `CommandRunRequest.TryParse`. The text is the id alone, or
the id, a space and the arguments as compact JSON.

- The text is one line. The arguments are ASCII, because the JSON escapes every control and non-ASCII character, so a
  string with spaces, quotes or line breaks survives a log file.
- A request id holds no whitespace and no control character, and prints as it is, so a non-ASCII id stays
  readable. The id of a descriptor is also at most `CommandDescriptor.MaxIdLength` characters long, which parsing
  does not check. `CommandDescriptor.IsValidId` checks a string against both rules, and `Create` and the MCP bridge
  apply it.
- `TryParse` never throws for text. It fails with a sentence that a person can read for an empty text, a second line,
  arguments that are not exactly one JSON value, and anything after that value. It ignores whitespace around the text.
- It accepts any JSON value as the arguments, because the runner reports the arguments that are no object.
- Two requests are equal when they print the same text. Whitespace in the source JSON does not matter, and member order does.

A replay parses the recorded text and runs the request against a fresh catalog:

```csharp
selection.Clear();
selection.AddRange([4, 5]);

var recorded = new List<RanEventArgs>();
runner.Ran += (_, e) => recorded.Add(e);

await RunText("""rooms.rotate {"quarterTurns": 1}""");
await RunText("rooms.rotateClockwise");
await RunText("rooms.spin");

CommandRunner fresh = new(new CommandCatalog([rotate, clockwise]));

foreach (RanEventArgs entry in recorded)
{
    string line = entry.Request.ToString();

    if (!CommandRunRequest.TryParse(line, out CommandRunRequest? again, out _))
        continue;

    CommandRunResult replay = await fresh.RunAsync(again);
    bool same = replay.Outcome == entry.Result.Outcome && replay.Value?.GetRawText() == entry.Result.Value?.GetRawText();

    Console.WriteLine($"{line} -> {same}"); // rooms.spin -> True: the replay of a missing command is a missing command
}
```

The replay has the same outcome, the same `Value` as JSON text and the same `Message`. The `Exception` of a failed run
and the `Attachments` of a run have no text form, so a replay rebuilds both: the type of the exception and the name and
media type of each attachment match, and the instance and the bytes do not.

## The agent bridge

`Nickelony.Toolkit.Commands.Mcp` lets a local AI agent list, describe and run the commands of a running application.
It is an [MCP](https://modelcontextprotocol.io) server that offers the tools of
[What an agent sees](#what-an-agent-sees), and it stays off until the host starts it. The host decides which
commands an agent reaches, and `Start` demands the decision: it takes a rule with no default, so reaching every
command is a visible `_ => true` in the host's code and never an accident.

```csharp
using Nickelony.Toolkit.Commands.Mcp;

var agentRunner = new CommandRunner(new CommandCatalog([rotate, clockwise, capture, settings]), new CommandRunnerOptions { Dispatcher = dispatcher });

agentRunner.Ran += (_, e) => Console.WriteLine($"agent: {e.Request} -> {e.Result.Outcome}");

await using CommandMcpServer bridge = CommandMcpServer.Start(
    "my-app",
    agentRunner,
    command => command.Id.StartsWith("rooms.", StringComparison.Ordinal),
    new CommandMcpServerOptions { Instructions = "Room ids start at 1." }
);
```

An agent reaches the catalog of the runner, narrowed by the rule. The kind cannot make that decision, because a kind says
whether a command needs a person and not whether an agent may run it. The rule has these properties:

- It runs on a bridge thread, once per listed command and once per description or run, so it reads no UI state and
  stays cheap.
- A command it rejects is `NotFound` in the list, in a description and in a run, with the text of a command that does
  not exist, so an agent cannot probe for the ids a host hides.
- The logger passed to `Start` records an attempt to reach a rejected command as a warning.
- A rule that throws ends the call as `Failed`, so the command stays out of reach.

The runner is the host's own, so its dispatcher puts a handler on the UI thread and its undo factory opens the step.
`Ran` reports the runs of the agent among those of every other surface of that runner, and a host that wants a trail of
the agent alone gives the bridge a runner of its own, as above. A host offers the bridge as a setting that is off until
the user turns it on.

### What an agent sees

| Tool | What it does |
| --- | --- |
| `list_commands` | Lists `id \| kind \| title \| category \| description`, one command per line, 100 at a time. A dash means none, and a description is cut at 200 characters. `filter` keeps the commands whose text, description and search aliases included, holds every word, and `offset` reads the next page. |
| `describe_command` | Returns the kind, the title, the category, the whole description, the JSON Schema of the arguments and, for a command that answers with data, the JSON Schema of the answer under `result`. `id` reads one command. `ids` reads up to 50 and answers a JSON array in the order asked, where an id that is unknown or refused has `error` and `message` members in place of the description. |
| `run_command` | Runs the command `id` with the JSON object `arguments` and returns the answer as JSON text. |
| `query_command` | Runs the command `id` the same way, but only when its kind is `Query`. The tool is annotated read-only, so a client can allow it without allowing `run_command`. An `Action` answers `Refused` and names `run_command`. |

An MCP client lists the tools at run time, so a later release can add a tool, as the
[growth routes](ArchitectureGuide.md#growth-routes) say.

A call with a key that the schema of the tool does not list, such as `argument` for `arguments`, is an
`InvalidArguments` error that names the keys the tool takes, and it echoes at most the first five unknown keys. A call
with an `id` longer than `CommandDescriptor.MaxIdLength` is an `InvalidArguments` error that names that limit. Neither
call runs anything. The keys of a tool match case-sensitively, unlike the names of command arguments.

A cell of the list holds the text of the host on one line: line breaks and runs of whitespace become one space and a
`|` becomes `/`, so a title or a description cannot split a row or add a column.

A completed run returns its `Value` as text, or `Completed.` for a command that answers nothing, and then one content
block for each attachment: an image or audio block for an `image/` or `audio/` media type, and an embedded blob for
any other. An attachment goes out as base64, a third larger than its bytes, and a model service refuses an image above 5
MB of base64, so `CommandMcpServerOptions.MaxAttachmentBytes` bounds one attachment, below that limit by default (`null`
sets no bound).

A run with a larger attachment has already run, and the agent gets a `TooLarge` error that names the
limit and none of its attachments, so a command that captures an image takes a size argument and keeps below the bound
itself. The text of an answer has a bound too, `CommandMcpServerOptions.MaxTextBytes`, which counts the UTF-8 bytes of
the JSON and answers `TooLarge` the same way, so a command that can answer much takes a filter or a page argument.

Every other outcome is a tool error whose text starts with the outcome, so an agent tells a missing command
from an unavailable one and from arguments that do not bind:

```text
NotFound: No command has the id 'rooms.spin'. Use list_commands to find an id.
Unavailable: No rooms are selected. Pass 'rooms' or select a room.
```

An argument that the command lacks is named together with the arguments it takes, read from its `ParameterSchema`, and
the .NET type of the host stays out of the answer. The names match without regard to case, as binding does. The bridge
reads the top level only, so an unknown member of a nested record keeps the wording of the serializer, and so does the
`Message` of the runner's result:

```text
InvalidArguments: The command 'rooms.rotate' has no argument 'room'. It takes: quarterTurns, rooms. Use describe_command to read the schema of the arguments.
```

The text of an answer is written for an agent and may change in a minor release. The first word of an error is the
stable part: `NotFound`, `InvalidArguments`, `Unavailable`, `Canceled`, `Failed`, `Refused` or `TooLarge`.

The bridge refuses `Interactive` commands and presets even when the rule exposes them. `list_commands` omits them, and
`describe_command`, `run_command` and `query_command` answer `Refused` with the reason, without starting the command, and so does a
run that the host's approval refuses ([Ask the person first](#ask-the-person-first)). An interactive
command needs a person who is not there, and a preset hides arguments that the agent can pass to the command itself, so
the refusal of a preset names that command (`CommandDescriptor.PresetTargetId`) when the agent can run it. A
`Query` stays available, because an agent reads one to see what it changed.

A refusal and a missing id start no run, so `Ran` does not report them, and the logger records a refusal as a warning.
The rule comes first: a command it rejects is `NotFound` whatever its kind.

### Describe what a command does

`list_commands` shows an agent the id, the kind, the title, the category and the start of the description, and the agent
chooses from that. It reads no schema to choose, because the listing would generate every schema. A command an agent
can reach therefore carries a `WithDescription` text that says what it does and when to prefer it over a similar
command. A `[Description]` on the arguments record describes the arguments and appears only in the schema, so it is no
substitute, and a command created with `Create<TResult>`, with `CreateWithoutResult` or as a preset has no record to
carry one.

An agent chooses by what it reads and obeys it, so the description of a command whose misuse does harm says so. The
sample's `edit.replaceText` calls itself the safe way to edit, and `edit.replaceRange` points at it.

### Progress of a call

A client that sends a progress token with a `run_command` or `query_command` call receives MCP progress notifications
before the answer, so it knows that the command works and a client that gives up on silence keeps waiting:

- **The reports of the handler.** Each `CommandContext.Report` goes out as a notification with the message. A fraction is a
  percentage of 100 (the `Total` of the notification), and a report without one leaves the `Total` out until a report gives
  one. The protocol wants each value to rise, so a report that does not rise goes out as the next value above the last.
- **The wait for the person.** While a call waits for `ApproveAsync`, a notice that names the command and the bound of
  `ApprovalTimeout` goes out at once and again every 10 seconds. A command that is already allowed sends none.
- **The wait for the turn.** While an `Action` waits for the action before it, a notice goes out at once and again every
  10 seconds. A command that runs at once sends none.
- **The order.** Every notification leaves before the answer of the call.

A client that sends no progress token gets no notification.

### Watch the agents

The server raises three events, each on a thread-pool thread, so a handler that shows anything marshals to its UI thread.
`AgentConnected` and `AgentDisconnected` carry the number of the session in an `AgentConnectedEventArgs` and an
`AgentDisconnectedEventArgs`, the same number in both, so a host shows that an agent is attached and tells the user when it
leaves. `AcceptLoopStopped` carries the exception in an `AcceptLoopStoppedEventArgs` when the accept loop ended after an
unexpected error and not by a disposal. The server object then still looks running and is disposable, but no agent can
connect, so a host disposes it and starts another. The audit trail of the runs stays `CommandRunner.Ran`.

### One action at a time

The bridge runs one command that changes state at a time across all sessions, so one run stays one undo step. A second
`Action` waits for the first, reporting that it waits at each interval to a client that sent a progress token, and a
call canceled while it waits answers `Canceled`. A `Query` never waits, so an agent reads while an action works. The
runner holds no queue, so a key press or a menu click during an agent's action still overlaps it.

### Stop the bridge

Disposing the `CommandMcpServer` stops accepting agents, ends the sessions, cancels the token of every command
that an agent started, and waits for the accept loop and the sessions. `CommandMcpServerOptions.ShutdownGrace`
bounds the whole wait: five seconds by default, and from a tick to one day. A host that must exit quickly
shortens it, and a host whose commands cancel slowly lengthens it. A handler that ignores its token keeps
running after the wait, the bridge does not reach it, and the logger of `Start` records a warning that a
session was still running a command.

A session runs until its pipe is closed, its `AgentDisconnected` handler returned and it logged its last line.
A disposal that finishes within the grace therefore leaves no session running, starts none and logs nothing
afterwards, and a handler of `AgentDisconnected` must not wait for the disposal of its server, because the
disposal waits for the handler.

### Ask the person first

Without an approval, any client that connects runs every command the rule exposes. A host that wants a person to decide
sets `CommandMcpServerOptions.ApproveAsync`, a callback that receives a `CommandMcpApprovalRequest` (the command, the
arguments of the call and the name the client gave itself) and returns a `CommandMcpApprovalDecision`: `Refuse`,
`AllowOnce` or `AllowForSession`:

```csharp
var options = new CommandMcpServerOptions
{
    ApproveAsync = async (request, cancellationToken) =>
    {
        // The dialog is the host's own. It shows the title of the command and the client's claimed name, and the person decides.
        return await ShowApprovalDialogAsync(request.Command.Title ?? request.Command.Id, request.ClientName, cancellationToken)
            ? CommandMcpApprovalDecision.AllowForSession
            : CommandMcpApprovalDecision.Refuse;
    },
    ApprovalTimeout = TimeSpan.FromMinutes(1),
};
```

The policy is fixed, so an agent can expect it:

- **Only `run_command` and `query_command` ask.** `list_commands` and `describe_command` change nothing and never ask. A
  command that the rule rejects, an interactive command, a preset and an `Action` sent to `query_command` are refused before
  any question, so the person never sees them. An allowance covers a command whichever of the two tools runs it.
- **A command is asked once for each session.** An `AllowForSession` holds until the agent disconnects and covers every
  later call for that command, with any arguments. Each session keeps its own allowances. An `AllowOnce` lets the calls
  that waited for that question run when their arguments equal those the person saw, and is not remembered, so the
  next call asks again. A script of `run_script` is asked once for each command call, because its question grants the
  run that follows it.
- **Concurrent calls share a question.** A call for a command that is already being asked waits for that answer, and the
  callback runs once. The arguments the callback sees are those of the call that raised the question. A call with
  other arguments that waited for an `AllowOnce` answer asks for itself, because the person did not see its arguments.
- **A refusal holds the question back for a short time.** A `Refuse` ends the call as `Refused`, and the same command
  in the same session answers `Refused` without a question until `RefusalCooldown` has passed, so an agent that
  retries at once raises one dialog and not one for each call. The answer names the seconds that remain. Another
  command and another session are asked as before, and `TimeSpan.Zero` turns the cooldown off.
- **A missing answer and a fault are never remembered.** An answer that does not arrive within `ApprovalTimeout` and a
  callback that throws end the call as `Refused`, and the next call for the command asks again. The text says so, and
  a thrown exception never reaches the agent.
- **The wait is bounded even for a callback that ignores its token.** The token is canceled at the bound, when every call
  that waits for the answer is canceled and when the session ends, so a dialog can close itself.
- **The question comes before the turn of the actions.** A question nobody answers holds no other agent's action back.
- **The server instructions name the policy**, the bound and the cooldown, so an agent waits for the person and does
  not retry at once.

The callback starts on the thread that runs the handlers of the runner (`CommandRunner.InvokeOnHandlerThreadAsync`),
where a host shows its dialog; a runner without a dispatcher has it called on a bridge thread. It never runs twice
at once, because the sessions share one turn. A question that arrives while a dialog is open waits for it for at
most `ApprovalTimeout`, and then has the whole bound for its own answer. A dialog that ignores its token and closes
late keeps the turn until it returns, so the person never sees two questions over each other. The callback shows
`ClientName` as the claim of the client and never as proof of who asks: the client chooses it, and the bridge only
cuts it to one short line.

### The editor commands

`Nickelony.CodeKit.Editor.Commands` creates the commands of a code editor for the catalog of a runner, so an
agent reads what the person sees, moves around the open documents, reads the problems and the symbols of the
workspace, and proposes a change for the person to review:

```csharp
var hooks = new EditorCommandHooks
{
    OpenDocumentAsync = ShowDocumentAsync,
    ReadTextAsync = ReadTextAsync,
    ReadDiagnosticsAsync = ReadDiagnosticsAsync,
    ReviewChangeAsync = ShowReviewAsync,
};

var options = new EditorCommandOptions { WorkspaceRoots = [folder] };

IReadOnlyList<CommandDescriptor> editorCommands = EditorCommandFactory.CreateCommands(context, hooks, options);
```

| Command | Kind | What it does |
| --- | --- | --- |
| `editor.getContext` | `Query` | Reads the [editor context](EditorGuide.md#editor-context): the active document, its selection and the lines on screen, and the open documents with their versions and diagnostics. |
| `editor.openDocument` | `Action` | Shows a document and makes it the active one; the answer is its caret. |
| `editor.goTo` | `Action` | Moves the caret to a line and a character and scrolls it into view. |
| `editor.select` | `Action` | Selects a range, with the caret at its end, and scrolls it into view. |
| `editor.revealLine` | `Action` | Scrolls a line into view and leaves the caret and the selection. |
| `editor.runCommand` | `Action` | Runs an editor command by its id; it exists only when the host gives `RunEditorCommandAsync`, which decides the ids. |
| `editor.getDiagnostics` | `Query` | Reads the diagnostics of a document, open or not, with the document version they were computed for; it needs `ReadDiagnosticsAsync`. |
| `editor.getWorkspaceDiagnostics` | `Query` | Reads the diagnostics of every document that has some, grouped by document; it needs `ReadWorkspaceDiagnosticsAsync`. |
| `editor.getDocumentSymbols` | `Query` | Lists the symbols of a document as a tree with the range of each and the identifier of its kind, such as `Function`; it needs `GetDocumentSymbolProvider` and `ReadTextAsync`. |
| `editor.searchWorkspaceSymbols` | `Query` | Searches the symbols of the workspace by name across the providers of `GetWorkspaceSymbolProviders`, and resolves the range of each answer. |
| `editor.proposeChange` | `Action` | Proposes edits for the person to review and waits until the review closes; it needs `ReviewChangeAsync` and `ReadTextAsync`. |

- **Positions are zero-based**, characters count UTF-16 code units and the end of a range is exclusive. A
  position outside the document is an `InvalidArguments` error that names the bounds, because a miscounted
  line would otherwise act on the wrong text.
- **A path outside the workspace folders is refused** before the host sees it, and a relative path starts at
  the first folder. A path is a local path, a `file` URI, or a URI of a scheme that `DocumentSchemes` lists
  (`untitled` by default), and any other scheme is refused, so no text reaches a hook as a document that the
  folders did not test. A text of one letter and a colon is a drive and so a local path: `C:..` is resolved
  against the first folder and tested like `src/a.cs`. A document of a listed scheme is no file, so the folders
  cannot bound it, and the host accepts it in `OpenDocumentAsync`. `editor.getContext` leaves out an open document
  outside the folders too, so the host sets them once and needs no second rule on the context service.
- **The folder check follows no link.** It compares the text of paths, so a path inside a folder reaches what a
  symbolic link or a junction inside the folder points to, even outside it. A host whose folders hold such links keeps
  their targets out of its hooks.
- **The handlers touch the editors**, so the runner needs a dispatcher of the thread that owns them.
- **`editor.runCommand` runs outside the approval.** The bridge asks the person about `editor.runCommand` and not about
  the id it names, and the nested run is not a call of the bridge, so it neither asks nor waits for the turn of the
  actions. `RunEditorCommandAsync` answers `false` for every id that the approval of that one command should not
  cover: the sample lists the editing commands that the person can undo and refuses the ones that close, revert,
  save or delete.
- **A command exists only when the host gives its hook**, so a host offers what its editor can answer. A hook that
  needs the text of a document throws from `CreateCommands` when `ReadTextAsync` is missing: the symbol provider and
  the review both work on the text.
- **A diagnostics answer names the document version.** An empty list reads the same before and after the analysis of
  an edit has finished, so the answer carries the version the host computed it for, and a caller compares it with the
  version of its edit before it trusts the list. A host whose source states the version of the text it
  analyzed, as the language-server provider does, answers that version, which can be older than the edit
  while the server has not seen it yet. The version is absent for a document that is not open. With
  `GetDocumentVersionAsync`, `editor.getContext` names the version of each open document and `editor.proposeChange`
  names the version after the accepted hunks, in the numbering of the diagnostics, so an agent that used no edit
  command of the host still has a version to compare.
- **An edit names its text, not an offset.** The old text of each edit of `editor.proposeChange` must occur once in
  the document as the edits before it left it, because an offset that is wrong but in range damages the file with no
  error. A text that occurs no time or more than once ends the call as `Unavailable` before any review opens, and the
  text of a document with CRLF terminators is edited as LF text and goes back to CRLF.
- **The call returns when the person has decided.** The answer counts the hunks accepted, rejected and left
  undecided for each document, and a host that cannot show a review leaves the command out. The command reports
  that it waits when the review opens and every 10 seconds after, so a client that gave up on silence keeps waiting.
- **A review holds the turn of the actions.** The bridge runs one action at a time, so every other action from every
  agent waits until the review closes, which can take minutes. Such a call reports that it waits for another action,
  at the same interval, to a client that sent a progress token.

### Add a tool

`CommandMcpServerOptions.ExtraTools` takes `CommandMcpToolDescriptor` values: a name, a description and an input schema
that an agent reads, and a handler. The bridge lists them after its own tools, and a bridge without one lists the tools
it always listed. The handler receives a `CommandMcpToolRequest` with the arguments of the call, the commands the agent
can reach (`GetCommands`), and `RunCommandAsync`, which runs a command through the policy of `run_command`: the rule that
exposes it, the refusal of interactive commands and presets, the approval of the person, and the turn of the actions. The
answer is a `CommandMcpToolResult`, which carries text and an error flag. The attachments of a run do not reach the handler.
A client that sent a progress token receives the waiting notices of those commands, as it does for `run_command`.
`EnsureApprovedAsync` asks the person about a command without running it, so a tool that bounds its own time asks first,
with its clock stopped, and then runs the command.

### Batch commands with a script

An agent that needs forty commands makes forty calls, each of which costs a round trip and some context.
`Nickelony.Toolkit.Commands.Mcp.Lua` adds a `run_script` tool that takes a Lua script instead:

```csharp
new CommandMcpServerOptions { ExtraTools = [LuaScriptToolFactory.Create()] }
```

The script sees the table `commands`, which holds a function for each command the agent can reach, keyed by its id:
`commands["rooms.list"]({ level = 1 })` returns the answer as a Lua value, and a failure raises an error that starts with
its outcome and that `pcall` catches. The script returns its result with `return`, and the tool sends it as JSON. A table
with only the keys 1 to n is a JSON array, any other table is an object, and an empty table is an empty object.

- **Each call is a run.** It raises `CommandRunner.Ran`, asks the approval of the person, and waits for its turn among
  the actions, so a script cannot do what `run_command` could not. The time that a script waits for the person is not
  part of its `Timeout`.
- **The interpreter is sandboxed.** It opens the basic, string, table, math and bit libraries and removes `print`,
  `dofile`, `loadfile`, `require` and `collectgarbage`.
- **A script is bounded.** `LuaScriptToolOptions` caps what a script costs, and the tool answers with the bound that
  the script passed:
  - **Time.** `Timeout` ends the script inside the interpreter, which checks it between instructions, and inside the
    pattern functions. The tool replaces `string.find`, `match`, `gmatch` and `gsub` with ones that follow Lua 5.2 and
    check the time while they backtrack, because the functions of the interpreter do not. The tool cancels the commands
    in flight too. A command ends when its handler honors its token, and it is the one call that the tool cannot cut
    short.
  - **Commands.** `MaxCommandCount` raises a Lua error that the script can catch, so a loop that calls a command
    cannot run for good.
  - **Memory.** `MaxMemoryBytes` bounds how far the managed heap grows while the script runs. The interpreter counts no
    allocation, so the tool samples the heap every few instructions, and a script that passes the bound ends with
    `Failed`. `string.rep`, `table.concat` and `string.gsub` refuse a result above a fraction of the bound with a Lua
    error, before they allocate it.
  - **JSON.** `MaxJsonBytes` bounds the text of the arguments of a command and of the result. The conversion counts the
    bytes as it writes, so a table that holds another table twice ends the script with an error and never builds the
    text.

### Connecting an agent

An agent starts an MCP server as a process and speaks to it over standard input and output, and a running desktop
application cannot be started that way. The host's own executable relays instead: started with a flag, it connects to
the application before it creates a window.

```csharp
if (args.Contains("--mcp-relay"))
    return CommandMcpRelay.RunAsync("my-app").GetAwaiter().GetResult();
```

The entry point blocks on the relay because an STA `Main`, which a WPF host needs, cannot be `async`.

Put the check first in the entry point, and keep the rest of the entry point in a method of its own. The runtime loads the
types that a method names when it compiles the method, so a relay that shares a method with the window code loads the UI
libraries before it connects. A single-instance test that comes first would bring the running window to the front and exit,
and the agent would get no connection.

The configuration of the agent names the executable and the flag:

```json
{ "mcpServers": { "my-app": { "command": "C:\\Program Files\\MyApp\\MyApp.exe", "args": ["--mcp-relay"] } } }
```

The pipe name derives from the application name, which holds at most 24 letters, digits, `.`, `-` or `_`, and from
the current user, so the configuration is static: it holds no port and no token, and it does not change between runs.

Agents read their configuration from different places, so a host does not hand-write each entry.
`CommandMcpAgentSnippetFactory.Create` writes the setup text of every common agent from the running bridge, with the
name the bridge serves, so a settings page or a log shows text that the agent accepts as it is:

```csharp
foreach (CommandMcpAgentSnippet snippet in CommandMcpAgentSnippetFactory.Create(bridge))
    Console.WriteLine($"{snippet.Agent} - {snippet.Target}\n{snippet.Text}\n");
```

A snippet holds the agent, where its text goes (a terminal, or a file such as `.mcp.json`), a `Language` of `shell`,
`json` or `toml` for highlighting, and the text. The entry that Claude Code reads from `.mcp.json` is the JSON above,
and the entry that Codex reads from `~/.codex/config.toml` is:

```toml
[mcp_servers.my-app]
command = "C:\\Program Files\\MyApp\\MyApp.exe"
args = ["--mcp-relay"]
```

`CommandMcpAgentSnippetOptions` changes what the text names:

- **`Executable`** is the running executable, or the application host beside the program when it runs through
  `dotnet`. An installed application names its installed path when it runs from elsewhere.
- **`RelayArguments`** is `--mcp-relay` and must match the flag that the entry point checks. The list may be empty for
  a host that relays without a flag.
- **`Shell`** is a `CommandMcpShellKind`, `Posix`, `PowerShell` or `CommandPrompt`, that picks the quoting of the
  command lines. It defaults to PowerShell on Windows and a POSIX shell elsewhere, and a word is quoted only when the
  shell would split it.

An agent may change its configuration format, so a client that rejects an entry sends the person to the documentation
of the agent. Gemini CLI asks for a server name without an underscore, so a bridge name with `_` is a poor fit for it.
The set of agents grows with the package, so a host shows what `Create` returns and never a fixed set.

The relay waits five seconds for the application, then exits with code 1 and one sentence on standard error that
says the application is not running, its bridge is off, or every connection is in use. Each agent gets a session of
its own, up to eight at once, and an agent that disconnects cancels the commands it left running. A second running
instance of the application needs its own name and flag, such as `my-app-2`, because `Start` throws an `IOException`
for a name that another process serves.

An agent reads text better than it counts it, and an offset that is wrong but in range damages a file with no error.
Give a command that edits a document a text to find that must occur exactly once, as
[`edit.replaceText`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleEdits.cs)
of the samples does, and take an optional version so an edit fails when the document changed after the agent read it.

### Threat model

- **Who can connect.** Processes that run as the current user.
  - On Windows the pipe allows the user of the process token and denies network logons. The pipe is owned by the default
    owner of the token, which is the Administrators group for an elevated administrator, so an elevated and an
    unelevated process of one user do not reach each other, and another administrator has no rule to connect.
  - On Linux and macOS the runtime closes each connection whose peer is another user.
  - The relay checks the pipe's owner, so it refuses a pipe that another user created first.
- **What they reach.** The `Query` and `Action` commands that the rule exposes, with the arguments their handlers
  accept, and nothing else: no file, no shell and no other process. A handler that takes a path or a script is the
  host's to restrict, because the agent supplies the argument. The workspace folders of the editor commands compare
  the text of paths and follow no link.
- **What a failure tells it.** A run that fails answers with the message of the exception, and so does a catalog or a
  rule that throws. The agent reads that message and never a stack trace, so a handler keeps a path, a connection
  string and other private data out of the message of an exception it throws.
- **What steers an agent.** An agent obeys what it reads, and a document, a command answer or a description can tell it
  to run something. A narrow reach is the defense, because a hostile text can ask only for what the rule exposes.
- **What asks first.** With `ApproveAsync` set, a person answers for each command before the agent runs it for the first
  time in a session, and a missing answer is never remembered while a refusal is remembered only for a short
  cooldown ([Ask the person first](#ask-the-person-first)). The approval names a command and not a call, so it does not limit the
  arguments, and a client name is a claim: an approval is as good as the dialog's text and the person reading it. A
  command whose handler runs other commands through the runner, such as `editor.runCommand`, carries the approval to
  each of them, so its handler limits the commands it runs ([the editor commands](#the-editor-commands)).
- **What stops the rest.** The bridge does not exist until `Start`. It opens no TCP port, so a web page or a remote
  machine cannot reach it. The pipe refuses other users, and on Windows an elevated host and an
  unelevated client of the same user do not reach each other. The bridge refuses interactive commands and presets.
- **What it does not stop.** A process of the same user, such as malware, can connect and run what an agent can, and
  a token would not change that, because the same user can read the file that holds it. An approval changes who decides
  but not who can connect: a person who approves a command for a malicious client allows it.
- **What to do about it.** Keep a command that must not run unattended out of the rule, or declare it `Interactive`.

## What stays out

- `Nickelony.Toolkit.Commands` and `Nickelony.Toolkit.KeyBindings` reference each other in neither direction, and a
  repository guard keeps it, as the [architecture guide](ArchitectureGuide.md#families) lists. Agents and scripts have
  no keyboard, and a host may run commands of its own. The
  [key bindings guide](KeyBindingsGuide.md#connecting-to-the-commands) shows the one line that connects them.
- The package ships no agent bridge, no script runner and no undo history. The dispatcher and the undo factory of
  `CommandRunnerOptions` are the seams where the host supplies the thread and the history, and
  [`Nickelony.Toolkit.Commands.Mcp`](#the-agent-bridge) is the agent bridge.
- The package ships no command palette. `Nickelony.Toolkit.QuickPick.Commands` lists a catalog in a quick pick, and the
  [quick pick guide](QuickPickGuide.md#the-command-palette) describes it.
- `CommandCatalog` is immutable. A host whose commands change while it runs uses
  [`MutableCommandCatalog`](#commands-that-come-and-go), or implements `ICommandCatalog` and synchronizes it itself,
  because the runner reads it on the thread of its caller and the bridge on pool threads. The runner looks the
  command up once per run. A catalog that a menu follows implements `INotifyingCommandCatalog` too.
