# Nickelony.Toolkit.Undo.Commands

**The undo and redo commands of a command runner** in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family. The package creates `edit.undo` and `edit.redo` over the active history of a `Nickelony.Toolkit.Undo` tracker, for the host to add to its catalog, titles them with the next step, and supplies the undo group of every command run.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Undo.Commands.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Undo.Commands)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references `Nickelony.Toolkit.Undo` and `Nickelony.Toolkit.Commands`, and `Nickelony.Toolkit.Undo` references no command package, so an application without a command runner takes the history alone.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Undo.Commands --prerelease
```

```csharp
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Undo;
using Nickelony.Toolkit.Undo.Commands;

var tracker = new UndoTracker();
UndoHistory level = tracker.CreateHistory("level");

tracker.ActiveHistory = level;

using var undoCommands = new UndoCommandSet(tracker);

CommandDescriptor mute = CommandDescriptor
    .CreateWithoutResult(
        "audio.mute",
        CommandKind.Action,
        (context, cancellationToken) =>
        {
            level.Record(UndoEntryFactory.Create("Set volume", () => { }, () => { }));
            return Task.CompletedTask;
        }
    )
    .WithTitle("Mute");

var runner = new CommandRunner(
    new CommandCatalog([mute, .. undoCommands.Commands]),
    new CommandRunnerOptions { BeginUndoGroup = undoCommands.BeginGroup }
);

undoCommands.Attach(runner);

await runner.RunAsync(new CommandRunRequest("audio.mute"));
await runner.RunAsync(new CommandRunRequest(UndoCommandSet.UndoCommandId)); // Undo Mute
```

## Remarks

- **The commands follow the active history.** Their availability reads `CanUndo` and `CanRedo`, and a menu shows "Undo Mute" through `WithContextTitle`. A menu dims a command with nothing to undo, and a run of it answers `NothingToApply`. The host sets `UndoTracker.ActiveHistory` as the focus moves.
- **A run is one step.** `BeginGroup` opens a group named by the title of the command without a trailing ellipsis, so every entry recorded in the run joins one step, and it opens none for the undo and redo commands.
- **A batch is one step.** Pass `BeginBatch` as `CommandRunnerOptions.BeginBatchUndo`, and the runs of a batch join one group that the runner keeps or takes back.
- **A host with several authors names who runs a command.** `UndoCommandOptions.ResolveAuthor` answers with the author, and the commands, their titles and the groups then follow the steps of that author.
- **A host can prepare the run.** `UndoCommandOptions.PrepareAsync` runs before an undo and a redo, such as a call that publishes what an editor holds back. `HasPendingChanges` tells whether something is held back, so a menu offers its undo, and `RaiseCommandStateChanged` tells the surfaces that the answer changed.
- **The answer is data.** An applied, refused or empty undo comes back as an `UndoCommandResult`, which names what lies in the way of a refusal and whether it is still in progress, a canceled one ends the run as canceled, and a failed one ends it as failed.
- **A refused step does not hold up the undo for good.** `RefusalCommands` are two more commands for the catalog: undo the refused step in this history only, and discard it. Both are available after any refusal of the next step to undo in the active history, until another step is the next one.
- **A command can return its inverse.** `UndoableCommandFactory` records the entry that the handler answers with, and the caller sees only the typed answer.
- **Notifications are coalesced.** A history raises `Changed` for every keystroke, and the set tells the runner once for each turn of the dispatcher in `UndoCommandOptions`.
- **Attach the runner.** Pass `BeginGroup` as `CommandRunnerOptions.BeginUndoGroup`, then `Attach` the runner once it exists, or the titles and the availability never refresh.

The [undo guide](https://github.com/Nickelony/Toolkit/blob/main/docs/UndoGuide.md#the-command-bridge) owns the rules, and the [commands guide](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#one-run-is-one-undo-step) the group of a run.

## License

MIT © 2018-2026 Kewin Kupilas.
