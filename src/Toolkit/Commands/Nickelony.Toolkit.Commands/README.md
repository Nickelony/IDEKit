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

runner.Run(new CommandRunRequest("rooms.rotateClockwise")); // a key press: starts the command and returns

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

- **Targets are parameters.** A command that acts on rooms takes their ids, and the selection only fills an omitted target. A member without a default value is `required` in the schema, even when its type is nullable, so give a default to every target an agent may omit.
- **A run never throws.** The outcome is `Completed`, `Canceled`, `Unavailable`, `NotFound`, `InvalidArguments` or `Failed`, and the message of a failed run names the reason or the field. A handler that cannot run now throws `CommandUnavailableException` with words that say what to change.
- **A command answers with data.** The handler returns a value that serializes, such as the id of a room it created, so a caller sees what it changed. A `Query` command reads and opens no undo step, and `CreateWithoutResult` serves the commands that have nothing to say.
- **Arguments follow strict JSON rules.** Names are camelCase and match without regard to case, numbers must be JSON numbers, enums are strings, and a member the record lacks is an error, so a misspelled optional name fails instead of falling back to its default.
- **A request has a text form.** `ToString()` prints the id alone, or the id, a space and the arguments as compact JSON, and `TryParse` reads it back with a sentence that says what is wrong when it cannot. The text is one line of ASCII whatever the arguments hold, so a log of requests replays line by line, and two requests are equal when they print the same.
- **`Ran` reports every run.** It carries the request and the result for each outcome, and it is the only place a key press can see a failure. With a dispatcher it is raised on the dispatcher thread after the undo step closes. A subscriber that throws changes nothing, and its exception goes to `System.Diagnostics.Trace`.
- **Options reach the host.** `CommandRunnerOptions.Dispatcher` makes a handler start on the UI thread whichever thread calls, and `UndoScopeFactory` opens the undo step of an `Action` or `Interactive` run and disposes it when the run ends, whatever the outcome.
- **The package depends on a newer `System.Text.Json` than the .NET 8 runtime ships**, because the schema generator is not in the runtime. A host that already runs on a later runtime sees no change.

## License

MIT © 2026 Kewin Kupilas.
