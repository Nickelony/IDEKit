# Nickelony.Toolkit.QuickPick.Commands

**The command palette of a quick pick** in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family. It lists the commands of a `Nickelony.Toolkit.Commands` catalog as the command mode of a `Nickelony.Toolkit.QuickPick` controller, and runs the command the user accepts.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.QuickPick.Commands.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.QuickPick.Commands)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references `Nickelony.Toolkit.QuickPick` and `Nickelony.Toolkit.Commands`, and no key-binding, UI-toolkit or `CodeKit` package. The title, the category and the shortcut text are hooks, so a host joins the palette to its key bindings and its translations in one line each.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.QuickPick.Commands --prerelease
```

```csharp
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.QuickPick;
using Nickelony.Toolkit.QuickPick.Commands;

CommandDescriptor save = CommandDescriptor
    .CreateWithoutResult(
        "file.save",
        CommandKind.Action,
        (context, cancellationToken) =>
        {
            Console.WriteLine("Saved.");
            return Task.CompletedTask;
        }
    )
    .WithTitle("Save")
    .WithCategory("File");

var catalog = new CommandCatalog([save]);
var runner = new CommandRunner(catalog);

runner.CommandRunCompleted += (_, e) => Console.WriteLine($"{e.Request} -> {e.Result.Outcome}");

Dictionary<string, string> german = new() { ["file.save"] = "Speichern" };
Dictionary<string, string> shortcuts = new() { ["file.save"] = "Ctrl+S" };

var palette = new CommandQuickPickProvider(
    runner,
    new CommandQuickPickHooks
    {
        GetTitle = descriptor => german.GetValueOrDefault(descriptor.Id),
        GetShortcutText = descriptor => shortcuts.GetValueOrDefault(descriptor.Id),
    }
);

// A UI host offers it to its controller: new QuickPickController([new QuickPickMode(palette)]).
IReadOnlyList<QuickPickItem> items = await palette.GetItemsAsync(new QuickPickRequest(string.Empty, []));

Console.WriteLine($"{items[0].Label} {items[0].TrailingText}"); // Speichern Ctrl+S

await palette.AcceptAsync(new QuickPickAcceptRequest(items[0], string.Empty)); // file.save -> Completed
```

## Remarks

- **The palette lists only what the user can run.** A command whose arguments have a required member stays out, because a palette cannot ask for one. A preset of such a command is listed.
- **Queries stay out by default.** A query answers with data that the palette does not show. Set `CommandQuickPickOptions.IncludeQueries` for a host that reads the answer from `CommandRunCompleted`.
- **The palette lists the catalog of the runner.** It lists exactly what the runner runs, and a host that wants a narrower palette than its keys gives the provider a second runner over a narrower catalog.
- **Titles, categories, shortcuts and availability are read on every listing.** A language switch or a rebound key shows the next time the palette lists, and the hooks run on the thread of the controller.
- **A command that cannot start now is dimmed.** The `WithAvailability` check of its descriptor supplies the reason, which the row shows as its detail line.
- **A command that its context does not support is left out.** The `WithSupport` check of its descriptor decides, as it does for the menus.
- **Accepting starts the command and returns.** The palette has closed by then, and `CommandRunner.CommandRunCompleted` reports a command that failed or was unavailable.
- **A hook that returns no text shows the text of the descriptor.** Without a title that is the command id.

The [quick pick palette guide](https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickPaletteGuide.md#the-command-palette) owns the rows, the modes and the controller, and the [commands guide](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md) owns the commands.

## License

MIT © 2018-2026 Kewin Kupilas.
