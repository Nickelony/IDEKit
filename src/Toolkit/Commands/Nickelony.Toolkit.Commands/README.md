# Nickelony.Toolkit.Commands

**Named commands with typed arguments and answers**: one catalog that keys, menus, scripts and AI agents run the same way.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Commands.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Commands)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A command is an operation with an id, a record for its inputs and a value for its answer. The runner binds JSON to the record, starts the handler on the thread your application names, wraps the run in one undo step, and reports how the run ended instead of throwing. A parameter schema generated from the record tells an agent what to send. The package references no editor and no UI toolkit, only `Nickelony.Toolkit.AsyncCoordination` for the dispatcher contract.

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
runner.Ran += (_, e) => Console.WriteLine($"{e.Request} -> {e.Result.Outcome}");

Console.WriteLine(rotate.ParameterSchema);

CommandRunResult result = await runner.RunAsync(CommandRunRequest.Create("rooms.rotate", new RotateRoomsArguments(1, [12, 13])));

Console.WriteLine($"{result.Outcome} {result.Value}"); // Completed {"rooms":[12,13]}

runner.Start(new CommandRunRequest("rooms.rotateClockwise")); // a key press: starts the command and returns

// A person may type a request: the id, and after a space the arguments as JSON on one line.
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

- **Targets are parameters.** A record names its targets, and the selection only fills an omitted one. A member without a default value is `required` in the schema, even when its type is nullable.
- **A run never throws.** It ends as `Completed`, `Canceled`, `Unavailable`, `NotFound`, `InvalidArguments` or `Failed`, and `Unavailable` and `InvalidArguments` carry a reason that says what to change. A handler throws `CommandUnavailableException` or `CommandInvalidArgumentsException` to choose one of them, and any other exception it throws is `Failed`.
- **A command answers with data**, such as the id of a room it created, so a caller sees what it changed.
- **One run is one undo step.** `CommandRunnerOptions.UndoScopeFactory` opens it, and `Dispatcher` makes handlers start on the UI thread whichever thread calls. A WPF or Avalonia host passes `UiDispatcher.FromCurrent()` of `Nickelony.Toolkit.AsyncCoordination.Wpf` or `Nickelony.Toolkit.AsyncCoordination.Avalonia`.
- **A command declares what a surface asks about it.** `WithAvailability` tells a key, a menu and the palette whether a run with no arguments can start, `runner.CanRun(id)` answers from it, and `WithDescription` tells an agent what the command does and when to prefer it.
- **A menu or a toolbar lists a command by its placement.** `WithMenuPlacement`, `WithToolbarPlacement`, `WithAccessKey`, `WithIcon` and `WithChecked` describe it, `CommandRunner.NotifyStateChanged` tells a surface that a state changed, and `Nickelony.Toolkit.Commands.Surface` turns a catalog into the menus.
- **A rename keeps stored data working.** `WithFormerIds` makes the catalog resolve the old id, `WithSearchAliases` adds names a search matches, `WithContextTitle` makes the title follow the state of the host, and `WithSingleRun` turns a second run away while the first is under way.
- **Commands can come and go.** `MutableCommandCatalog.Register` returns a handle that removes exactly the commands it added, and its `CommandsChanged` event names the ids that joined, left or were replaced. A contributor prefixes its command ids with its own id.
- **`Ran` reports every run** with its request and result, and a request prints to one line of text that `TryParse` reads back.
- **The package depends on a newer `System.Text.Json` than the .NET 8 runtime ships**, because the schema generator is not in the runtime.

The [commands guide](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md) owns the rules a host follows when it writes commands, and what breaks when it ignores one.

## License

MIT © 2018-2026 Kewin Kupilas.
