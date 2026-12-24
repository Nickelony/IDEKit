# Commands guide

`Nickelony.Toolkit.Commands` names the operations of an application once, so a key, a menu, a palette entry, a
script, and an AI agent all run the same command. A command has an id, a record for its arguments and a value
for its answer, and a runner reports how each run ended instead of throwing. This page owns the rules a host
follows when it writes commands, and what breaks when it ignores one.

The commands are not WPF or Avalonia objects. A UI command object can wrap a run, but the operation lives in
the catalog, where every surface finds it. The package references `Nickelony.Toolkit.AsyncCoordination` for
the dispatcher contract and `Nickelony.Toolkit.OperationTracking` for the progress of a run, so a host with no editor
can take it as it is.

Three pages hold the parts of a command that a surface or an agent reaches:

- [Menus, presets and dynamic commands](CommandsSurfacesGuide.md) owns how keys, menus and toolbars reach a
  command, from its presets to the commands that come and go.
- [Agent bridge](CommandsAgentBridgeGuide.md) owns the MCP server that serves the commands to an AI agent,
  with its approval, its shutdown, its connection, and its threat model.
- [Agent tools](CommandsAgentToolsGuide.md) owns the tools that an agent sees, the editor commands, the way a
  host adds a tool, and the Lua script tool.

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
token. `WithTitle` and `WithCategory` add the text that a palette or a shortcut editor shows,
`WithDescription` adds the text that an agent reads, and `WithAvailability` supplies the question that a key
or a menu asks before it runs the command. The runner returns the answer as JSON in `Value`.

The code blocks of the four pages of the commands guide continue this program, so a block reads `rotate`,
`selection` and `runner` as this example declares them. A `using` line of a later block belongs at the top of
the file, and a type of a later block belongs at the bottom, as C# requires of a program that starts with
statements.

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
| Script | A script host, such as a Lua one, builds the same request from a table. The package ships no script binding, and the [Lua script tool](CommandsAgentToolsGuide.md#batch-commands-with-a-script) of the agent bridge does so for Lua. |

```csharp
using System.Text.Json;

CommandRunRequest fromKey = new("rooms.rotateClockwise");

using JsonDocument agentArguments = JsonDocument.Parse("""{"rooms":[12,13],"quarterTurns":-1}""");
CommandRunRequest fromAgent = new("rooms.rotate", agentArguments.RootElement);

CommandRunRequest.TryParse("""rooms.rotate {"rooms":[12,13],"quarterTurns":-1}""", out CommandRunRequest? fromText, out _);

Console.WriteLine(fromAgent == fromText); // True
```

The [`Nickelony.Toolkit.Commands.Mcp`](CommandsAgentBridgeGuide.md#the-agent-bridge) package serves the
commands of a runner to an AI agent, as far as a rule of the host exposes them, and it refuses interactive
commands and presets whatever the rule says.

## The rules of a command

Each rule is part of the contract between a host and its commands, and each says what breaks when a host ignores it.

### A dialog collects, then the command runs

A command that a script, an agent or a replay can run never opens a dialog. A dialog, a palette prompt or the tool call
of an agent collects the arguments, and then the host runs the command with them.

A command that opens a window waits for a click that a script, an agent and a replay never make, so the run hangs
there. The recorded request does not describe the run either, because the answers lived in the window. A command of kind
`Interactive`, which the next paragraph describes, is the exception.

A command that still needs the user is `Interactive`, either because it waits for a click or because it must not run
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

A command with nothing to say, such as one that opens a window for the user, uses `CreateWithoutResult`, which refuses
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

A command that answers only with success leaves an agent to read the state again to learn what changed. The
context keeps the memory it is given, so a handler must not reuse the buffer, and a run keeps its attachments
only when it completes.

A host reads an answer back with `ReadValue<T>()`, which applies the rules that wrote it. A default
`JsonSerializer.Deserialize` reads a member the answer lacks as its default, so it can return a wrong answer
without failing. `ReadValue` throws a `JsonException` when the answer does not match the type.

A `CommandRunResult` compares by reference, so a host compares `Outcome` and the raw text of `Value`, as the
replay below does.

```csharp
CaptureInfo? info = shot.ReadValue<CaptureInfo>();

Console.WriteLine(info?.Width); // 640
```

### Unavailable says why

A command that cannot run now throws `CommandUnavailableException` with a reason that says what to change, such as
the message of the example above. The run ends as `Unavailable`, and the caller reads the reason from `Message`. A reason
that comes from a failure, such as a refused write, keeps the failure as the inner exception, and the result reports it as
`Exception`.

A handler that rejects an argument that bound, such as the id of a room the level lacks, throws
`CommandInvalidArgumentsException` with a reason that names the argument and says what to pass. The run ends
as `InvalidArguments`, and the caller reads the reason from `Message`, as for an argument that does not bind.
Any other exception a handler throws ends the run as `Failed`, which tells the caller that the host has a
defect.

| Outcome | The run ended because | The caller |
| --- | --- | --- |
| `Completed` | The handler returned. `Value` holds its answer. | Reads the answer. |
| `Canceled` | The caller's token, or a cancel request of the runner's `OperationTracker`, canceled the run before the handler started or while it ran. | Asked for it. |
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

> [!WARNING]
> A handler that reports a missing selection as an `InvalidOperationException` ends the run as `Failed`, which
> an agent reads as a defect of the host and cannot act on. Throw `CommandUnavailableException` with a reason
> instead.

Like every outcome enum, `CommandRunOutcome` can grow, so a `switch` over it keeps a default branch ([growth
routes](ArchitectureEvolutionGuide.md#growth-routes)).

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

- A run that sends no arguments, a JSON `null`, or `{}` for a command whose schema has no members, asks the check
  before the undo step opens, on the dispatcher thread when the runner has one. A reason ends the run as
  `Unavailable` with no undo step and no handler, and a check that throws ends it as `Failed`.
- A run that sends arguments skips the check, and the handler decides, because only the handler can tell whether the
  arguments name something that exists.
- `CommandRunner.CanRun(id)` is `true` when the catalog holds the command, a request without arguments binds and the
  check names no reason. A check that throws counts as `true`, so the run starts and reports the fault through `CommandRunCompleted`.
- A command with `WithAnswerWhenUnavailable` runs its handler whatever the check says. The surfaces still dim
  it. The undo command does this: its handler can find what an editor held back, or answers that there is
  nothing to undo.
- A preset has the check of its target.
- A key press and a palette listing ask the check, so the check must read state and do no work.

### Unsupported commands are hidden

A command is in one of three states for a surface, as in Visual Studio Code, where a `when` clause hides a command that
the current document can never run:

| State | Meaning | Menu and toolbar | Palette | Key |
| --- | --- | --- | --- | --- |
| Available | A run with no arguments can start now. | Enabled. | Listed. | Runs. |
| Unavailable for now | Nothing is selected, nothing is left to undo. `WithAvailability` names the reason. | Shown dimmed, with the reason. | Listed dimmed. | Not consumed. |
| Unsupported | The document or context can never run it, such as Expand Selection for a language with no selection-range provider. `WithSupport` says so. | Hidden. | Left out. | Not consumed. |

`WithSupport` takes a function that answers `true` while the context can run the command at all:

```csharp
CommandDescriptor expand = CommandDescriptor
    .CreateWithoutResult("selection.expand", CommandKind.Action, (context, cancellationToken) => Task.CompletedTask)
    .WithTitle("Expand Selection")
    .WithMenuPlacement("Selection")
    .WithSupport(() => activeLanguage.HasSelectionRanges);

Console.WriteLine(runner.IsSupported("selection.expand")); // False for a language with none
Console.WriteLine(runner.CanRun("selection.expand"));      // False, so a key does not run it
```

- A command with no support check is supported. `CommandRunner.IsSupported(id)` is `false` for an unsupported command
  and for an id that the catalog lacks, and a check that throws counts as `true`, so the run starts and reports the
  fault.
- `CanRun` is `false` for an unsupported command, and `GetUnavailableReason` names a sentence that says so, so a key
  that asks `CanRun` does not consume the stroke. A run with no arguments ends as `Unavailable` with no undo step and no
  handler, as for a reason.
- A request with no arguments, a JSON `null` and an empty object `{}` for a command whose schema has no members, such as
  a command with no arguments or a preset, ask both checks. A request with real arguments skips them, and the handler
  decides, so an empty object for a command with members is arguments.
- `CommandRunner.GetAvailabilityState(id)` reads the support, `CanRun` and the reason in one pass, so a surface that
  refreshes every command on each menu opening asks each host check once for each command and not once for each
  question.
- The check runs on the dispatcher thread and must stay cheap. The host calls `CommandRunner.RaiseCommandStateChanged`
  when its answer changes, such as when another document comes to the front, and a surface hides or shows the item then,
  with no rebuild. The [surfaces guide](CommandsSurfacesGuide.md#unsupported-commands-and-their-separators) says how a
  menu keeps its separators.
- A preset has the support check of its target.

### Reads are commands

A command of kind `Query` reads state and changes nothing. The rooms, the sectors and the objects that an
agent needs to see are `Query` commands, so an agent can check what it changed.

> [!WARNING]
> A query that changes state escapes the undo history, because a run of a `Query` opens no undo step.

A query answers with a bounded record, because an agent reads the answer into its context. The sample's [query
commands](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleQueries.cs),
`document.read` and `selection.read`, each take the document as an optional path. Each cuts a long text to a
parameter with a default, and it sets a flag when it cuts.

### One run is one undo step

`CommandRunnerOptions.BeginUndoGroup` opens the undo group of a run. The runner calls it with the descriptor that
the request named, which for a preset is the preset, and it disposes the group it returns when the run ends. The order
of one run is:

1. The runner binds the arguments. A run that cannot bind, or whose command is missing, ends here and opens no step.
2. A request without arguments asks the [support check](#unsupported-commands-are-hidden) and then the
   [availability check](#availability), unless the command answers when it is unavailable. An unsupported
   command or a reason ends the run as `Unavailable`, and a check that throws ends it as `Failed`. None opens
   a step.
3. `BeginUndoGroup` opens the step, for an `Action` or `Interactive` command. A function that returns `null` opts the command
   out, and a function that throws ends the run as `Failed` before the handler starts.
4. The handler runs.
5. The runner disposes the group once, whatever the outcome, and then raises `CommandRunCompleted`.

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
        BeginUndoGroup = descriptor =>
        {
            steps.Add($"open {descriptor.Id}");

            return new LoggedGroup(() => steps.Add($"close {descriptor.Id}"));
        },
    }
);

uiRunner.CommandRunCompleted += (_, e) => steps.Add($"ran {e.Result.Outcome}");

await uiRunner.RunAsync(CommandRunRequest.Create("rooms.rotate", new RotateRoomsArguments(1, [7])));

Console.WriteLine(string.Join(", ", steps)); // open rooms.rotate, close rooms.rotate, ran Completed

public sealed class LoggedGroup(Action close) : IDisposable
{
    public void Dispose() => close();
}
```

`dispatcher` is the `IUiDispatcher` of the host. A WPF or Avalonia host passes `UiDispatcher.FromCurrent()` from
`Nickelony.Toolkit.AsyncCoordination.Wpf` or `Nickelony.Toolkit.AsyncCoordination.Avalonia`, created on the UI thread,
and a host with a pump of its own passes the `SynchronizationContextDispatcher` of the example, created on the thread
that runs the pump. A console program has no pump, so the example throws `InvalidOperationException` there.

The step covers failure and cancellation. The changes a handler made before it failed or was canceled belong
to the step, so the user can undo them. A host that wants a command to be atomic rolls back inside the
handler, as [taking a group back](UndoAuthorsGuide.md#taking-a-group-back) shows for the undo histories. A
group that throws from `Dispose` turns the run into `Failed`, because the step cannot be trusted, and when the
result already carries an exception, the exception is an `AggregateException` of both faults.

A host that keeps [undo histories](UndoGuide.md) passes `UndoCommandSet.BeginGroup` of
[`Nickelony.Toolkit.Undo.Commands`](UndoGuide.md#the-command-bridge) here, or `BeginGroup` of its `UndoTracker`, so one
command is one undo of everything it records: the typing it makes, the
[workspace edits](DocumentViewsEditsGuide.md#undoing-an-edit-across-files) it applies across files, renames included, and the
operations of a tree. The command that undoes a step opens no group itself.

Without `BeginUndoGroup`, each edit of a command pushes an undo step of its own, and one command takes several
undos to revert. The runner holds no queue, so overlapping runs open overlapping steps, and a queue in the
runner would deadlock an interactive handler that waits for a dialog that runs an action. A host whose undo
history cannot overlap serializes the calls it makes itself. The [agent
bridge](CommandsAgentBridgeGuide.md#one-action-at-a-time) serializes its own, and a key press or a menu click
during an agent's action still overlaps it.

The [undo guide](UndoGuide.md#the-command-bridge) describes the package that supplies the function and creates the undo
and redo commands.

### One run at a time

A command that two runs must not share, such as a build or a process, is declared with `WithSingleRun`. While a run of it
is under way, the runner ends another request for it as `Unavailable` and starts no handler, with the message
`'Build level' is already running.`. The claim ends when the run does, before `CommandRunCompleted` is raised, so a subscriber of `CommandRunCompleted`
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
  item and a palette entry show the command busy. The runner raises `CommandStateChanged` for the command when the claim starts and
  when it ends.
- The setting is per descriptor. A preset does not take it from its target, and a request under a former id counts as a run
  of the command.
- A run that is canceled, fails or never starts releases the claim. The setting limits the runs of one runner and not those of
  another.

### Batches and previews

`CommandRunner.RunBatchAsync` runs a list of requests in order as one undo step that is kept whole or not at all. The
first run that does not complete ends the batch, the runner takes back the runs before it, and the result names the
run that failed. A preview runs every request and then takes the batch back, so the caller reads what each run answered,
and no command needs a dry run of its own.

```csharp
var batchRunner = new CommandRunner(
    catalog,
    new CommandRunnerOptions { BeginUndoGroup = undoCommands.BeginGroup, BeginBatchUndo = undoCommands.BeginBatch }
);

CommandBatchResult preview = await batchRunner.RunBatchAsync(
    new CommandBatchRequest([CommandRunRequest.Create("rooms.rotate", new RotateRoomsArguments(1, [7])), new CommandRunRequest("rooms.list")])
    {
        Preview = true,
    }
);

Console.WriteLine($"{preview.Outcome} {preview.Revert} {preview.Runs[1].Value}"); // Completed Reverted {"rooms":[...]}
```

- **The host supplies the step.** `CommandRunnerOptions.BeginBatchUndo` opens an `ICommandUndoHandle` named by the title of
  the batch, which the runner disposes to keep the batch and reverts to take it back. A runner without it, or without
  `BeginUndoGroup`, refuses every batch as `Unavailable`, and `SupportsBatches` tells a surface so. `UndoCommandSet.BeginBatch` of
  [`Nickelony.Toolkit.Undo.Commands`](UndoGuide.md#the-command-bridge) is the function for an undo tracker. A step that
  refuses the revert and takes nothing back throws `CommandUndoRefusedException`, and a step that takes back only the
  changes it still holds throws `CommandUndoIncompleteException`.
- **The step takes no places when it begins,** because the runner knows only the title. A command in a batch
  takes the [places](UndoAuthorsGuide.md#taking-places-before-a-change) that it changes with `TryBeginGroup`
  and throws when someone holds one, which takes the batch back. A command that waits with `BeginGroupAsync`
  passes a token with a time limit, or two batches that each wait for a place of the other never end.
- **Nothing runs when a request is wrong.** Every request must name a command whose arguments bind before the first run starts.
- **Each run is a run.** It raises `CommandRunStarted` and `CommandRunCompleted`, with `CommandRunCompletedEventArgs.Batch`
  set. A completed run of a batch is not final: the `CommandBatchResult` says whether the batch was kept or taken back.
- **A run must join the step.** An action whose `BeginUndoGroup` returns `null`, such as an undo, ends as `Unavailable`
  inside a batch, because its change would stay out of the step.
- **A query reads the state the runs before it left,** and has nothing to take back.
- **A preview undoes only the step.** A change outside the undo history, such as a saved file, stays, so a command with
  such an effect does not belong in a preview. A save inside the batch wrote the changes, so after the revert, the
  history of `Nickelony.Toolkit.Undo` reads dirty until the next save. A kept batch reads as saved when nothing changed
  after the save.
- **`CommandBatchResult.Revert` says how the runs were taken back.** It is `None` when the runner tried no revert, as
  for a kept batch, and `Reverted` only when the step took back every change.
- **A revert never undoes over a newer step.** When another flow, such as the user, changed what the step had changed
  while the batch ran, the revert is refused: nothing is taken back, and the step keeps what it holds as it keeps a kept
  batch. The result is `Failed` with `Revert` set to `Refused`, and the message says that nothing was taken back. A
  revert that fails in another way sets `Failed`, and the message says the changes may remain.
- **A revert never claims what it did not take back.** A failed undo of another flow sets a barrier, and a barrier or a
  clear of a history drops the part of the step on that history, while the document keeps those changes. A revert that
  then runs takes back the rest, and the result is `Failed` with `Revert` set to `Incomplete`, even when nothing was
  left to take back. The message says what stays with no step to undo. A drop followed by a refusal still answers
  `Refused`, and its message names the part that a barrier or a clear left with no step to undo.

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

Arguments that are no JSON object, such as an array, end as `InvalidArguments`. The text after the field name
in the `Message` of the result is the wording of the serializer, which names the .NET type of the record. The
bridge words an unknown member itself, as the [agent tools](CommandsAgentToolsGuide.md#what-an-agent-sees)
page describes. The arguments type must serialize as a JSON object, so `Create` throws an `ArgumentException`
for a number, a string or a list.

`ParameterSchema` is a JSON Schema object that the package generates from the record on first read, so it cannot
drift from the code:

- A `[Description]` on a member, on a positional record parameter or on the record becomes a `description`. A parameter
  needs no `property:` target, and a description on both the property and its parameter takes the one on the property.
- A command with no arguments and a preset give an object with no members.
- A member with a converter of its own reads as an unconstrained schema that keeps its description.

`ResultSchema` is generated from the result type of a command, and it is `null` for a command that answers
with nothing. A preset has the result schema of its target.

The package binds through reflection by default, so that path does not trim or run under native AOT. The
overloads of `CommandDescriptor.Create` that take a `JsonTypeInfo<TArguments>` and a `JsonTypeInfo<TResult>`
from a source-generated `JsonSerializerContext` bind, serialize and generate the schemas through that context
instead.

The options of the context then decide the rules, so the context must set the same ones as the reflection
path: camel-case names that match without regard to case, strict numbers, an error for an unmapped member,
nullable annotations, required constructor parameters and string enums with camel-case names.

The package depends on a newer `System.Text.Json` than the `net8.0` runtime ships, because the schema
generator is not in that runtime, and no other package takes that dependency.

## Threads and the dispatcher

`CommandRunnerOptions.Dispatcher` decides which thread runs a handler:

- With a dispatcher, the handler starts on the dispatcher thread whichever thread calls, so a bridge can call from
  any thread. The answer is serialized and the undo step closed on that thread too, while the arguments bind on the
  calling thread.
- Without one, the handler starts on the calling thread, and the task of `RunAsync` is already complete when a
  handler that never awaits returns, so a caller that cannot await can read the result at once.
- A handler continues wherever its own awaits resume.
- A caller on the dispatcher thread runs inline and must not block that thread on the returned task, because the run may
  need the thread again to close its undo step.
- `Start` on the dispatcher thread, or on a runner without a dispatcher, has run a handler that never awaits
  by the time it returns. From another thread it returns once the work is queued, so code that needs the
  effect awaits `RunAsync`.
- A dispatcher that refuses the work, as one does while it shuts down, ends the run as `Unavailable` and starts no handler.
- `InvokeOnHandlerThreadAsync` runs a callback on the handler thread and reports its exception through the returned task. It
  takes a token: one that is canceled before the callback runs skips it and cancels the task, with or without a dispatcher.
  `PostToHandlerThread` queues one behind the turn that is running and returns at once, so it reports nothing: an
  exception of the callback reaches the unhandled-exception path of the dispatcher, and on a runner without a dispatcher
  the callback runs at once and its exception reaches the caller. A callback that must not throw contains its own faults.

Cancellation belongs to the caller, and to the progress surface when the runner has an `OperationTracker`: the token of
the handler is linked to the tracked operation, so a cancel request of the tracker ends the run as `Canceled` like the
caller's token does. A token canceled before the call gives `Canceled` even for an unknown id, and one
canceled while the handler runs gives `Canceled` when the handler observes it. A handler that throws
`OperationCanceledException` while neither the caller's token nor the operation is canceled ends as `Failed`, because a
timeout of its own is not a cancellation by the caller. `Start` passes no token.

## CommandRunCompleted: the single history

`CommandRunner.CommandRunCompleted` is raised once for every run of `Start` and `RunAsync`, whatever the outcome, with the
request and the result. One event serves the log panel, the macro recorder and the audit trail, and it is the
only place where a key press can see a failure, because `Start` returns nothing.

- The event is raised after the result is final and the undo step closed, and before the task of `RunAsync` completes.
- With a dispatcher it is raised on the dispatcher thread, also for a run that ends before its handler starts.
  If the dispatcher refuses that visit, or the runner has no dispatcher, it is raised on the thread that
  finished the run.
- A subscriber that throws changes no result and reaches no caller. The runner contains the exception, hands it to
  `CommandRunnerOptions.ReportFault` when the host set one, and goes on to the next subscriber.
- Subscribers can run on several threads at once when there is no dispatcher, because runs overlap.

## CommandRunStarted and operations

`CommandRunner.CommandRunStarted` is raised once for every run whose command was found and whose arguments bound. It
comes before the availability check and the undo step, which follow in the same visit, so a run without
arguments that the check refuses raises `CommandRunStarted` and then `CommandRunCompleted`. A run that ends before the runner starts it,
such as an unknown command, a busy single run or a canceled token, raises `CommandRunCompleted` alone. With a dispatcher it is
raised in the same visit that starts the handler, and a subscriber that throws is contained as for `CommandRunCompleted`.

`CommandRunnerOptions.OperationTracker` takes an `OperationTracker`. The runner then begins a cancelable operation
for each such run, titled with the command title or its id, and `CommandRunStartedEventArgs.OperationId` names it. A
cancel request of the tracker cancels the token of the run, and the operation ends with the run: completed,
canceled, or failed with the message of the result. The [operation tracking guide](OperationTrackingGuide.md) owns the
tracker.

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

- **The operation of the tracker.** With `CommandRunnerOptions.OperationTracker`, a report sets the progress and the status line of
  the operation, so a progress bar of the host follows the run.
- **The caller of the run.** `CommandRunner.RunAsync` takes an `IProgress<CommandProgress>` that receives each
  report on the thread that made it. The agent bridge passes the progress of the call it serves.

An exception from a listener never reaches the handler, and a report with no listener costs nothing.

## The text form and replay

A request prints with `ToString()` and parses back with `CommandRunRequest.TryParse`. The text is the id alone, or
the id, a space and the arguments as compact JSON.

- The text is one line. The arguments are ASCII, because the JSON escapes every control and non-ASCII character, so a
  string with spaces, quotes or line breaks survives a log file.
- A request id holds no whitespace or control character, and prints as it is, so a non-ASCII id stays
  readable. The id of a descriptor is at most `CommandDescriptor.MaxIdCharacters` characters long, which parsing
  does not check. `CommandDescriptor.IsValidId` checks both rules, and `Create` and the agent bridge apply it.
- `TryParse` never throws for text. It fails with a sentence that the user can read for an empty text, a second line,
  arguments that are not exactly one JSON value, and anything after that value. It ignores whitespace around the text.
- It accepts any JSON value as the arguments, because the runner reports the arguments that are no object.
- Two requests are equal when they print the same text. Whitespace in the source JSON does not matter, but
  member order does.

A replay parses the recorded text and runs the request against a fresh catalog:

```csharp
selection.Clear();
selection.AddRange([4, 5]);

var recorded = new List<CommandRunCompletedEventArgs>();
runner.CommandRunCompleted += (_, e) => recorded.Add(e);

await RunText("""rooms.rotate {"quarterTurns": 1}""");
await RunText("rooms.rotateClockwise");
await RunText("rooms.spin");

CommandRunner fresh = new(new CommandCatalog([rotate, clockwise]));

foreach (CommandRunCompletedEventArgs entry in recorded)
{
    string line = entry.Request.ToString();

    if (!CommandRunRequest.TryParse(line, out CommandRunRequest? again, out _))
        continue;

    CommandRunResult replay = await fresh.RunAsync(again);
    bool same = replay.Outcome == entry.Result.Outcome && replay.Value?.GetRawText() == entry.Result.Value?.GetRawText();

    Console.WriteLine($"{line} -> {same}"); // rooms.spin -> True: the replay of a missing command is a missing command
}
```

A replay has the same outcome, the same `Value` as JSON text and the same `Message`. The `Exception` of a
failed run and the `Attachments` of a run have no text form, so a replay produces both again: an exception of
the same type, and attachments with the same name and media type, but not the same instance or bytes.

## What stays out

- `Nickelony.Toolkit.Commands` and `Nickelony.Toolkit.KeyBindings` reference each other in neither direction, and a
  repository guard keeps it, as the [architecture guide](ArchitectureGuide.md#families) lists. Agents and scripts have
  no keyboard, and a host may run commands of its own. The
  [hosting key bindings guide](KeyBindingsHostingGuide.md#connecting-to-the-commands) shows the one line that
  connects them.
- The package ships no agent bridge, no script runner and no undo history. The dispatcher and the undo functions
  of `CommandRunnerOptions` are the seams where the host supplies the thread and the history.
- The package ships no command palette. `Nickelony.Toolkit.QuickPick.Commands` lists a catalog in a quick pick, and the
  [quick pick palette guide](QuickPickPaletteGuide.md#the-command-palette) describes it.
- `CommandCatalog` is immutable. A host whose commands change while it runs uses
  [`MutableCommandCatalog`](CommandsSurfacesGuide.md#commands-that-come-and-go), or implements
  `ICommandCatalog` and synchronizes it itself, because the runner reads the catalog on the thread of its
  caller and the bridge reads it on pool threads.
- The runner looks up a command once per run, and a catalog that a menu follows implements
  `INotifyingCommandCatalog` too.
