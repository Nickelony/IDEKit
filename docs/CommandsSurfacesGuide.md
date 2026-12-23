# Menus, presets and dynamic commands

Keys, menus, toolbars and palettes run a command with no arguments, so this page owns the presets, the names,
the changing catalogs, and the menus that reach a command. The [commands guide](CommandsGuide.md) owns the
rules of a command.

## Presets

Keys, menus and the palette cannot ask for an argument, so they run commands that need none. `CommandDescriptor.Preset`
gives one of them a target with its arguments filled in:

- The preset has the kind, the availability check and the support check of its target, and it runs the handler of its
  target whether or not the catalog lists the target. It has no title, category or description until it is given one.
- The preset takes no arguments, so its schema is an empty object. A request that sends a member, or a value that is no
  object, gets `InvalidArguments`, as it does for a command with no arguments.
- The arguments record must be the one the target takes. A preset of a preset, and a preset of a command with no
  arguments, are refused when the descriptor is created.
- The preset keeps the arguments out of key bindings, so a saved binding names an id and nothing else.

`BindsWithoutArguments` tells whether a request without arguments binds. It is `true` for a preset, a command
with no arguments, and a command whose record gives every member a default. The [command
palette](QuickPickPaletteGuide.md#the-command-palette) lists those commands, except queries unless it includes
them. `CommandRunner.CanRun` adds the support check and the availability check, so it is `true` for exactly the
commands a key can start now. A key hook that asks it lets the stroke of any other command fall through. Otherwise, a
key bound to a command that needs arguments gets `InvalidArguments` on every press. The key path is `runner.Start`,
which starts the command and returns:

```csharp
selection.Add(8);

runner.CommandRunCompleted += (_, e) => Console.WriteLine($"{e.Request} -> {e.Result.Outcome}");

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

- **A former id resolves wherever the catalog does.** `RunAsync`, `CanRun`, a recorded replay and the agent
  bridge find the command by it, and a rule that hides the command hides it under its former ids too. A list
  shows the current id only, and `CommandRunCompleted` reports the request as sent.
- **A catalog refuses an ambiguous id.** The constructor, and `MutableCommandCatalog.Register`, throw when a former id is
  the id of another command or a former id of one. A host that implements `ICommandCatalog` resolves former ids the same way.
- **Stored data follows the rename.** [Key binding overrides](KeyBindingsGuide.md#former-command-ids) and the recent entries of
  the [command palette](QuickPickPaletteGuide.md#the-command-palette) keep working under the old id, so the host never rewrites a
  user's files.
- **Search aliases are other names the user may type.** `WithSearchAliases` adds words that the palette and the `filter` of the
  agent bridge's `list_commands` match after the title and the category. An alias is shown nowhere.

## Commands that come and go

A host that loads scripts or plugins registers their commands while it runs. `MutableCommandCatalog` takes a batch of
commands and returns a handle that removes exactly that batch, so a contributor that disposes its handle leaves every
other command in place:

```csharp
var catalog = new MutableCommandCatalog();
var pluginRunner = new CommandRunner(catalog);

CommandDescriptor format = CommandDescriptor.CreateWithoutResult("acme.format", CommandKind.Action, (_, _) => Task.CompletedTask);

IDisposable plugin = catalog.Register([format], contributor: "acme"); // "acme.format" is listed and runs

plugin.Dispose(); // "acme.format" is gone; disposing again does nothing
```

- **The list is a snapshot.** `Descriptors` never changes after a caller got it, and each change swaps in a new
  list, so a menu or an agent that reads it on another thread sees a complete list.
- **The event comes after the change.** `CommandsChanged` is raised after the new list is visible, outside the
  catalog's lock and on the thread that registered or disposed, so a UI-bound subscriber marshals the call.
- **Events can arrive out of order.** Two threads that change the catalog at once can raise their events in
  either order, so a subscriber that needs the current state reads `Descriptors`.
- **The event names what changed.** The `CommandsChangedEventArgs` carry `AddedIds`, `RemovedIds`,
  `ReplacedIds` and the `Contributor` that was given to `Register`, which is `null` when none was.
- **A subscriber that throws changes nothing.** The later subscribers run, the change returns its handle, and
  the exception goes to the `reportFault` callback of the constructor.
- **A clash throws and changes nothing.** `Register` applies the rules of `CommandCatalog`: it throws
  `ArgumentException` for an id that is in the catalog or twice in the batch, and for a former id that is the id or
  a former id of another command.
- **A fixed catalog stays fixed.** `CommandCatalog` is the right choice for a host whose commands are known when it
  starts. A host with other needs implements `INotifyingCommandCatalog` itself and raises `CommandsChanged` with
  the same meaning.

### Ids of a contributor

The catalog holds one flat set of ids, compared ordinally, so several contributors share it by convention:

- **A contributor prefixes the ids of its commands with its own id.** The plugin `acme` registers `acme.format`, not
  `format`, so no two contributors collide and the user reading a request or a key binding file sees whose command it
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

A menu item and a palette entry show the context title, and the host calls `CommandRunner.RaiseCommandStateChanged` when the answer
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
menuRunner.RaiseCommandStateChanged("view.wordWrap");

Console.WriteLine(item.IsChecked); // True
```

- **Placement names a menu path or a toolbar.** `WithMenuPlacement("View/Text")` lists the command in the
  `Text` submenu of the `View` menu, and `beginsGroup` puts a separator before it unless it is the first
  entry.
- **The order follows the catalog, unless a placement sets an order.** Toolbars appear in the order the catalog first
  names them, and so do menus and submenus whose commands set no order; a command with no placement is in none of them.
- **A menu and a toolbar each have an order.** `WithMenuPlacement("File", order: -1)` puts the command before the items
  of its menu that set none, which have the order `0`, and a higher order puts it after them. `WithToolbarPlacement`
  takes the same `order` for a toolbar. The two are separate, so a command that both list is placed in the menu by its
  menu order and on the toolbar by its toolbar order, and a host puts Back and Forward first on a toolbar without moving
  them in the menu bar. Commands of the same order keep the catalog order, so a catalog that sets no order changes
  nothing. A separator that `beginsGroup` asks for comes before its command wherever the command lands, unless the
  command lands first.
- **A submenu stands by the lowest order it holds.** It takes the lowest order of its commands at any depth, and a tie
  keeps the place of the first command that the catalog names for it. The top-level menus follow the same rule.
- **A submenu can begin a group.** When the first item of a submenu, after its own sort, begins a group, a separator
  comes before the submenu in its parent, unless the submenu is the first item there. The first item is a command with
  `beginsGroup`, or a nested submenu that begins a group by the same rule, so the separator climbs through a chain of
  first items and shows once, at the nearest level where the item is not first. An item that is first gets no separator
  of its own, so it never doubles. A separator before a top-level menu has no place in the menu bar, so it is dropped.
- **A command that needs arguments cannot be placed.** A menu item sends none, so `WithMenuPlacement` and
  `WithToolbarPlacement` refuse it; a preset of it is placed instead.
- **The title stays plain text.** `WithAccessKey` names one letter or digit of it, and the surface marks its first
  occurrence with an underscore in `HeaderText`, which a WPF or an Avalonia header displays as an access key. A title
  that lacks the character carries no mark.
- **The icon is a key.** `WithIcon` stores the host's key, and the icon factory that the host gives the emitter turns it
  into an image, so the library reads no resource.
- **The checked state, availability and support are polled.** `WithChecked`, `WithAvailability` and `WithSupport` are
  host functions, so nothing tells a menu that they changed. The host calls `CommandRunner.RaiseCommandStateChanged`
  with a command id, or without one when any may have changed. `CommandStateChanged` is raised on the dispatcher
  thread when the runner has one, and always in the execution context that the runner was made in. The checks then
  answer for the person who sees the menu, also when the run of a script or an agent changed the state.
- **The emitters refresh when a menu opens.** The WPF and Avalonia emitters refresh the surface when a menu
  opens, so a state the host changed without a notice is read.
- **The shortcut and the translated title are hooks.** `CommandSurfaceHooks.GetShortcutText` returns a
  command's shortcut as display text from the host's key bindings, as the palette does, so `Commands` and
  `KeyBindings` reference neither the other. The host calls `CommandSurface.Refresh` when a binding or the
  language changes, and `Rebuild` for the menu headers.
- **A catalog that changes implements `INotifyingCommandCatalog`.** The surface rebuilds and raises `Rebuilt`
  after the catalog raises `CommandsChanged`, and an emitter writes its controls again.
- **The rebuild runs on the dispatcher thread.** It runs there when the runner has one, whichever thread
  changed the catalog, and a fault of it goes to the `reportFault` callback of the surface.
- **A host calls `Refresh`, `Rebuild` and `CreateContextMenu` on the thread that runs handlers.** That is the dispatcher
  thread of the runner, or one thread at a time when the runner has none, because the members write the lists that the
  emitters read and take no lock. The surface does no marshaling for them.
- **The changes of one turn are one rebuild.** With a dispatcher the rebuild waits for the turn that is running, so any
  number of registrations in it build the menus and the toolbars once, from the catalog as it is by then. A host that
  reads `Menus` or `Toolbars` in the same turn as a registration reads the lists from before it, and calls `Rebuild()`
  when it needs the new ones at once. A host with no dispatcher, or one that registers across several turns, wraps the
  registrations in `using (surface.BeginUpdate())`. A scope holds back the changes made inside it, and a rebuild queued
  before it opened waits too: one rebuild comes when the outermost scope ends, and a scope that saw no change and
  held back no queued rebuild rebuilds nothing.
- **A rebuild never throws into the registration.** The surface contains the fault of a hook and passes it to its
  `reportFault` callback, whether the rebuild runs at once or queued.
- **A handler that throws is contained.** `Rebuilt` and `SurfaceCommand.Changed` raise each handler on its own, on the
  thread that rebuilt or refreshed, and pass the fault to the `reportFault` callback of the surface, so it reaches neither
  the caller of `Rebuild` or `Refresh` nor the handlers after it.

[`MutableCommandCatalog`](#commands-that-come-and-go) is the implementation for a host that registers commands
at run time.

`Nickelony.Toolkit.Commands.Surface.Wpf` and `Nickelony.Toolkit.Commands.Surface.Avalonia` write the model as controls from
one shared source: `CommandSurfaceEmitter.CreateMenu(surface)` returns the menu bar and
`CreateToolbar(surface, "Main")` a toolbar. A menu item binds to the `ICommand` of its command, which starts the
command on the runner and follows its availability. A checked item shows the state of the command and reports it to
automation as its toggle state, in WPF and Avalonia. The control toggles itself on a click, and the surface writes the state
of the command back, so the check mark follows the host.

A toolbar button shows the title unless the host supplies content. `createIcon` maps an icon key to an icon, and
`createContent` maps the `SurfaceCommand` itself to the content, so a host can key a label by `CommandId` and by
`Placement.Container`, which an icon key alone cannot tell apart. A `null` result from `createContent` falls back to
`createIcon`, then to the title.

Each menu item and each toolbar button also carries the automation name (the title), the accelerator key (the shortcut
text) and, while the command is unavailable, the help text (the reason), so a button that shows only an icon still has an
accessible name. The emitter writes the three again whenever the command changes, with the title and the shortcut.

### Unsupported commands and their separators

A command that its context never supports (`WithSupport`, see the [commands
guide](CommandsGuide.md#unsupported-commands-are-hidden)) is hidden from every menu, context menu and toolbar of the
surface, where a command that is only unavailable for now stays listed and dimmed. The model keeps the command and says
what shows:

- `SurfaceCommand.IsSupported` is the fact, and `SurfaceEntry.IsVisible` is the answer for any entry. A command is
  visible while it is supported. A submenu, and a top-level menu, is visible while one of its entries is. A separator is
  visible only between two visible entries that are not separators, so a hidden command never leaves a separator at the
  start or the end of a group, or two in a row.
- The surface decides it after every refresh, for the menus, the toolbars and the open context menus together, and
  raises `SurfaceEntry.VisibilityChanged` once for each entry whose answer changed. A change of support needs no
  `Rebuild`: the emitters write a control for every entry and show or hide it, so an open menu keeps its controls.
  `SurfaceCommand.Changed` of the same refresh is raised first, so read `IsVisible` in `VisibilityChanged`.
- Each refresh reads a command once through `CommandRunner.GetAvailabilityState`, so the support check and the
  availability check of the host run once for each command and not once for each question.
- A host that writes its own emitter reads `IsVisible` for each entry and listens to `VisibilityChanged`. Not every
  platform backend of the Avalonia native menu has been checked to hide a native separator, so `NativeMenuEmitter`
  takes a hidden separator out of its menu and puts it back.
- A context menu whose entries are all hidden does not open, as an empty list does not.
- A toolbar whose buttons are all hidden is hidden too: `SurfaceToolbar.IsVisible` is `false` and `VisibilityChanged`
  tells an emitter. The emitted toolbar control hides itself, so a toolbar of the surface leaves no empty strip. A host
  that puts the control in a tray of its own, which is the band, reads `SurfaceToolbar.IsVisible` to hide that band as
  well.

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
- **An empty list does not open the menu.** A list whose commands the context does not support is as empty, and one that
  lists such a command hides it with its separators ([see above](#unsupported-commands-and-their-separators)).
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
    new NativeMenuHooks { GetGesture = id => gestures.GetValueOrDefault(id) });

NativeMenu.SetMenu(window, nativeMenu);
```

- **The host keeps one native menu.** macOS refuses a second native menu for one window, so a rebuilt surface is written again
  into the same object.
- **An item has no access key.** The text is the plain title with each underscore doubled, because the platform reads a lone
  underscore as a mark.
- **The shortcut is a gesture.** The platform draws the key gesture of an item, such as `Cmd+S`, and not the
  display text of the key bindings, so `NativeMenuHooks.GetGesture` maps a command id to a `KeyGesture`,
  such as the first chord of its key binding.
- **The platform asks before it shows a menu.** The emitter refreshes the surface then, so a state the host changed without
  a notice is read.

A menu or a toolbar follows the surface from its creation until it leaves its window, because the surface and its
commands outlive a window and would otherwise keep the closed window alive through the handlers of the controls. A
control that is shown again is written from the surface at once, and a control that was never shown follows the
surface until it is.
