# Nickelony.Toolkit.Commands.Surface.Wpf

**The WPF adapter for command menus and toolbars:** it writes the model of [`Nickelony.Toolkit.Commands.Surface`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Commands/Nickelony.Toolkit.Commands.Surface/README.md) as a `Menu` and `ToolBar` controls that follow the commands.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Commands.Surface.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Commands.Surface.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.Commands.Surface` and WPF and targets `net8.0-windows`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Commands.Surface.Wpf --prerelease
```

```csharp
using Nickelony.Toolkit.Commands.Surface;
using Nickelony.Toolkit.Commands.Surface.Wpf;

var surface = new CommandSurface(runner, new CommandSurfaceHooks { GetShortcutText = descriptor => shortcuts.GetValueOrDefault(descriptor.Id) });

Menu menu = CommandSurfaceEmitter.CreateMenu(surface, createIcon: key => new Image { Source = icons[key] });
ToolBar toolbar = CommandSurfaceEmitter.CreateToolbar(surface, "Main", createIcon: key => new Image { Source = icons[key] });

editor.ContextMenu = CommandSurfaceEmitter.CreateContextMenu(surface, () => ["edit.cut", "edit.copy", "edit.paste", ContextMenuEntry.Separator, "navigate.goToDefinition"]);
```

## Remarks

- **An item binds to the `ICommand` of its command**, and the emitter copies the text, the shortcut, the check mark and the enabled state onto it each time the command raises a change.
- **A command that its context does not support is hidden**, with the separators and the menus that it leaves with nothing, and shows again with no rebuild when the context supports it; a command that is only unavailable for now stays shown and dimmed. A toolbar whose buttons are all hidden is hidden too.
- **A checked item shows the state of the command**, not a toggle of its own, so the check mark follows the host.
- **A menu that opens refreshes the surface**, and a rebuilt surface fills the controls again.
- **A context menu fills as it opens**, from the entries the function returns at that moment, and opens on a right click and on the menu key. An empty list, or a list whose commands the context does not support, does not open it.
- **The shortcut shows as the `InputGestureText`** of the item, which is the shortcut text of the host's key bindings.

The [menus, presets and dynamic commands](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsSurfacesGuide.md#menus-and-toolbars) page owns the rest.

## License

MIT © 2018-2026 Kewin Kupilas.
