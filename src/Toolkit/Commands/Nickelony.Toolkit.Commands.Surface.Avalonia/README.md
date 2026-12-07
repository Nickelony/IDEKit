# Nickelony.Toolkit.Commands.Surface.Avalonia

**The Avalonia adapter for command menus and toolbars:** it writes the model of [`Nickelony.Toolkit.Commands.Surface`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Commands/Nickelony.Toolkit.Commands.Surface/README.md) as a `Menu` and a toolbar panel that follow the commands.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Commands.Surface.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Commands.Surface.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.Commands.Surface` and Avalonia and targets `net8.0`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Commands.Surface.Avalonia --prerelease
```

```csharp
using Nickelony.Toolkit.Commands.Surface;
using Nickelony.Toolkit.Commands.Surface.Avalonia;

var surface = new CommandSurface(runner, new CommandSurfaceHooks { GetShortcutText = descriptor => shortcuts.GetValueOrDefault(descriptor.Id) });

Menu menu = CommandSurfaceEmitter.CreateMenu(surface, createIcon: key => new Image { Source = icons[key] });
StackPanel toolbar = CommandSurfaceEmitter.CreateToolbar(surface, "Main", createIcon: key => new Image { Source = icons[key] });

editor.ContextMenu = CommandSurfaceEmitter.CreateContextMenu(surface, () => ["edit.cut", "edit.copy", "edit.paste", ContextMenuEntry.Separator, "navigate.goToDefinition"]);

// On macOS the menu bar is the platform's, so the surface is written into a native menu instead of a Menu control.
var nativeMenu = new NativeMenu();
using IDisposable subscription = NativeMenuEmitter.Attach(nativeMenu, surface);

NativeMenu.SetMenu(window, nativeMenu);
```

## Remarks

- **An item binds to the `ICommand` of its command**, and the emitter copies the text, the shortcut, the check mark and the enabled state onto it each time the command raises a change.
- **A command that its context does not support is hidden**, with the separators and the menus that it leaves with nothing, and shows again with no rebuild when the context supports it; a command that is only unavailable for now stays shown and dimmed. A native menu hides the item, and takes a hidden separator out of its menu because no platform backend is known to hide a native separator, which every backend honors. A toolbar whose buttons are all hidden is hidden too.
- **A checked item shows the state of the command**, not a toggle of its own, so the check mark follows the host.
- **A menu that opens refreshes the surface**, and a rebuilt surface fills the controls again.
- **The shortcut shows in the header of the item**, because the Avalonia menu item displays the text of a key gesture and not the shortcut text of the host's key bindings.
- **A context menu fills as it opens**, from the entries the function returns at that moment, and opens on a right click and on the menu key. An empty list, or a list whose commands the context does not support, does not open it.
- **A native menu follows the surface.** `NativeMenuEmitter.Attach` fills a `NativeMenu` that the host owns, with the plain title of each command and the gesture that `NativeMenuHooks.GetGesture` maps, and writes it again after a rebuild.
- **The toolbar is a `StackPanel`** of buttons, because Avalonia has no toolbar control.

The [menus, presets and dynamic commands](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsSurfacesGuide.md#menus-and-toolbars) page owns the rest.

## License

MIT © 2018-2026 Kewin Kupilas.
