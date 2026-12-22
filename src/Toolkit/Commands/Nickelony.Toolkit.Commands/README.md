# Nickelony.Toolkit.Commands

**Named commands with typed arguments and answers**: one catalog that keys, menus, scripts and AI agents run the same way.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Commands.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Commands)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A command is an operation with an id, a record for its inputs and a value for its answer. The runner binds JSON to the record, starts the handler on the thread your application names, wraps the run in one undo step, and reports how the run ended instead of throwing. A parameter schema generated from the record tells an agent what to send. The package references no editor and no UI toolkit: `Nickelony.Toolkit.AsyncCoordination` supplies the dispatcher contract, `Nickelony.Toolkit.OperationTracking` the cancelable operations of a run, and `System.Text.Json` the arguments.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Commands --prerelease
```

```csharp
using System.ComponentModel;
using Nickelony.Toolkit.Commands;

int[] selection = [4, 5];

CommandDescriptor rotate = CommandDescriptor
    .Create<RotateRoomsArguments, RoomList>(
        "rooms.rotate",
        CommandKind.Action,
        (arguments, context, cancellationToken) =>
        {
            IReadOnlyList<int> rooms = arguments.Rooms ?? selection;

            if (rooms.Count == 0)
                throw new CommandUnavailableException("No rooms are selected. Pass 'rooms'.");

            return Task.FromResult(new RoomList(rooms));
        }
    )
    .WithTitle("Rotate rooms");

// A preset gives a key, a menu or a palette entry a command with nothing left to ask.
CommandDescriptor clockwise = CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new RotateRoomsArguments(-1));

var runner = new CommandRunner(new CommandCatalog([rotate, clockwise]));

// Every run ends here, whatever its outcome: a log panel, a macro recorder and an audit trail in one event.
runner.CommandRunCompleted += (_, e) => Console.WriteLine($"{e.Request} -> {e.Result.Outcome}");

Console.WriteLine(rotate.ParameterSchema);

CommandRunResult result = await runner.RunAsync(CommandRunRequest.Create("rooms.rotate", new RotateRoomsArguments(1, [12, 13])));

Console.WriteLine($"{result.Outcome} {result.Value}"); // Completed {"rooms":[12,13]}

runner.Start(new CommandRunRequest("rooms.rotateClockwise")); // a key press: starts the command and returns

// The user may type a request: the id, and after a space the arguments as JSON on one line.
if (CommandRunRequest.TryParse("""rooms.rotate {"quarterTurns": 2, "rooms": [7]}""", out CommandRunRequest? typed, out string? error))
    await runner.RunAsync(typed);
else
    Console.WriteLine(error);

public sealed record RotateRoomsArguments(
    [property: Description("Quarter turns. A negative value turns clockwise.")] int QuarterTurns,
    [property: Description("Room ids. Omit to use the selected rooms.")] IReadOnlyList<int>? Rooms = null
);

public sealed record RoomList(IReadOnlyList<int> Rooms);
```

An agent, a script or a test sends the same run as JSON: `new CommandRunRequest("rooms.rotate", arguments)` takes any `JsonElement`.

## Remarks

- **Targets are parameters.** A record names its targets, and the selection fills only an omitted one. A member without a default
  value is `required` in the schema, even when its type is nullable.
- **A run never throws.** It ends as `Completed`, `Canceled`, `Unavailable`, `NotFound`, `InvalidArguments` or `Failed`. A handler
  picks `Unavailable` or `InvalidArguments` by throwing `CommandUnavailableException` or `CommandInvalidArgumentsException`, and
  any other exception is `Failed`.
- **A command answers with data**, such as the id of a room it created, so a caller sees what it changed.
- **One run is one undo step.** `CommandRunnerOptions.BeginUndoGroup` opens the step, and a WPF or Avalonia host
  passes `UiDispatcher.FromCurrent()` from `Nickelony.Toolkit.AsyncCoordination.Wpf` or
  `Nickelony.Toolkit.AsyncCoordination.Avalonia` as `CommandRunnerOptions.Dispatcher`, so handlers start on the UI thread
  whichever thread calls.
- **A batch is one step, kept whole or not at all.** `RunBatchAsync` runs several requests, takes back the runs before the first
  one that fails, and takes the whole batch back for a preview. `CommandRunnerOptions.BeginBatchUndo` supplies the step, beside `BeginUndoGroup`.
- **A command declares what a surface asks about it.** A key, a menu and the palette read its availability, and an agent reads its
  description. A command that its context never supports (`WithSupport`, `CommandRunner.IsSupported`) is hidden by menus and toolbars and left out of the palette, where one that is only unavailable for now stays listed and dimmed.
- **A rename keeps stored data working.** `WithFormerIds` makes the catalog resolve the old id.
- **`CommandRunCompleted` reports every run** with its request and result, and a request prints to one line of text that `TryParse` reads back.
- **The package depends on a newer `System.Text.Json` than the .NET 8 runtime ships**, because the schema generator is not in the
  runtime.

The [commands guide](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md) owns the rules a host follows when it
writes commands, and what breaks when it ignores one.

## License

MIT © 2018-2026 Kewin Kupilas.
