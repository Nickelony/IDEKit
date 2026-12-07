# Nickelony.Toolkit.Commands.Surface

**The menus and toolbars of a command catalog** in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family. It builds the menu tree from the placements of the commands and keeps the text, the shortcut, the availability and the check mark of each item current.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Commands.Surface.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Commands.Surface)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references `Nickelony.Toolkit.Commands` and `Nickelony.Toolkit.AsyncCoordination`, which contains the faults of its events, and no key-binding, UI-toolkit or `CodeKit` package. The shortcut text and the translated titles are hooks, so a host joins the surface to its key bindings and its translations in one line each. `Nickelony.Toolkit.Commands.Surface.Wpf` and `Nickelony.Toolkit.Commands.Surface.Avalonia` write the model as controls.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Commands.Surface --prerelease
```

```csharp
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Commands.Surface;

bool hasChanges = false;
bool wrapped = false;

CommandDescriptor save = CommandDescriptor
    .CreateWithoutResult("file.save", CommandKind.Action, (context, cancellationToken) => Task.CompletedTask)
    .WithTitle("Save")
    .WithAccessKey('S')
    .WithMenuPlacement("File", beginsGroup: true)
    .WithAvailability(() => hasChanges ? null : "Nothing to save.");

CommandDescriptor wrap = CommandDescriptor
    .CreateWithoutResult("view.wordWrap", CommandKind.Action, (context, cancellationToken) => Task.CompletedTask)
    .WithTitle("Word wrap")
    .WithMenuPlacement("View")
    .WithChecked(() => wrapped);

var runner = new CommandRunner(new CommandCatalog([save, wrap]));

using var surface = new CommandSurface(
    runner,
    new CommandSurfaceHooks { GetShortcutText = descriptor => descriptor.Id == "file.save" ? "Ctrl+S" : null }
);

SurfaceCommand item = (SurfaceCommand)surface.Menus[0].Entries[0];

Console.WriteLine($"{item.HeaderText} {item.ShortcutText} {item.IsEnabled}"); // _Save Ctrl+S False

hasChanges = true;
runner.RaiseCommandStateChanged("file.save"); // the host tells the surface that its state changed

Console.WriteLine(item.IsEnabled); // True
```

## Remarks

- **The model has no UI framework.** Each item carries an `ICommand` that starts the command and follows its availability, so a `MenuItem` binds to it as to any other command.
- **State is polled and signaled.** The availability check and the checked state are functions of the host, so the host calls `CommandRunner.RaiseCommandStateChanged` when an answer changes, and `CommandSurface.Refresh` re-reads everything. The emitters refresh when a menu opens.
- **The title stays plain text.** `WithAccessKey` names a character of it, and `HeaderText` marks the first occurrence with an underscore, which WPF and Avalonia display as an access key.
- **A command that its context never supports is hidden.** `SurfaceCommand.IsSupported` and `SurfaceEntry.IsVisible` say what shows, with the separators and the submenus that it leaves with nothing; `SurfaceEntry.VisibilityChanged` tells an emitter, so a change of support needs no rebuild. A command that is only unavailable for now stays visible and dimmed, and a toolbar whose commands are all hidden has `SurfaceToolbar.IsVisible` `false`.
- **A catalog that changes** implements `INotifyingCommandCatalog`, as `MutableCommandCatalog` does; the surface then rebuilds and raises `Rebuilt`.
- **A context menu is built from ids.** `CommandSurface.CreateContextMenu` takes the commands, separators and submenus a host names for the moment the menu opens, and keeps the state of each command current until the menu is disposed.
- **A menu follows the order of its placements.** `WithMenuPlacement` and `WithToolbarPlacement` take an `order`, lowest first, and commands of the same order keep the catalog order, so a catalog that sets none is unchanged. A submenu stands by the lowest order of the commands it holds, and a submenu whose first item begins a group, directly or through its own first item, gets a separator before it in its parent, unless it is the first item there.
- **A command that needs arguments cannot be placed**, because a menu item sends none; a preset of it can.

The [menus, presets and dynamic commands](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsSurfacesGuide.md#menus-and-toolbars) page owns the rules.

## License

MIT © 2018-2026 Kewin Kupilas.
