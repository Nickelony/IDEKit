# Nickelony.Toolkit.TreeList

**A UI-framework-neutral tree and list model** for items of any type: the flattened rows, the expand state, the selection, the keyboard, the inline rename, and the drag-and-drop decisions between trees, windows and the operating system.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.TreeList.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.TreeList)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references only `Nickelony.Toolkit.AsyncCoordination` and draws nothing. A window package shows the rows: `Nickelony.Toolkit.TreeList.Wpf` or `Nickelony.Toolkit.TreeList.Avalonia`. A tree of files takes `Nickelony.Toolkit.TreeList.Files`. A flat list is a tree whose items have no children, so one model serves a file explorer, a list of objects and a settings tree.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.TreeList --prerelease
```

A source supplies the items, and the controller flattens the expanded ones into rows:

```csharp
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.TreeList;

Item[] roots = [new("src", [new("main.cs", [])]), new("README.md", [])];

var source = new DelegateTreeListSource<Item, string>(item => item.Name, () => roots, item => item.Children);

// A console application has no UI thread, so it passes a dispatcher; a window omits it.
using var dispatcher = new DedicatedThreadDispatcher();

using var controller = new TreeListController<Item, string>(
    source,
    new TreeListControllerHooks<Item> { DescribeItem = item => new TreeListItemDescriptor(item.Name) },
    dispatcher: dispatcher);

await controller.ExpandAsync("src");

foreach (TreeListRow row in controller.GetRows(0, controller.RowCount))
    Console.WriteLine($"{new string(' ', row.Depth * 2)}{row.Descriptor.Label}");

internal sealed record Item(string Name, IReadOnlyList<Item> Children);
```

A window asks for the rows of its viewport when `StateChanged` is raised and reports the clicks and keys through `ITreeListController`. A change in the data reaches the controller through `ITreeListSource.ItemsChanged`, and the expand state, the selection and the focus follow the keys that survive.

## Remarks

- **Keys, not indexes, identify an item.** A key is unique in the tree and stable across reloads, and a `Replaced` change moves the state of a renamed item to its new key.
- **A tree that accepts drops names its rules in a policy.** `IDropPolicy` of `Nickelony.Toolkit.DragAndDrop` decides and carries out a drop, so a tree of one item type can take the items of another, and the target reports the keys to select.
- **A `DragHub` is an instance a host shares among the trees that exchange items.** No static state decides who can drop on whom.
- **A drop returns exactly one effect** to the operating system, because the system applies its own modifier rules to a set of several.
- **A filter on type matches by substring or fuzzily, and a source can decorate rows.** `SetFilterMode` makes the filter match the characters of the text in order, as a quick open does, and the rows carry the matched ranges; `ITreeListDecorationSource` supplies a kind, a badge and a tooltip by key, and repaints without a reload. The [tree list guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md) owns both.
- **The controller belongs to the thread that created it.** A source may raise a change on another thread, and the controller applies it on the creating thread through its synchronization context, which the constructor requires unless it receives a dispatcher.

The [tree list guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md) owns the source contract, the drag-and-drop model and how the file operations undo.

## License

MIT © 2018-2026 Kewin Kupilas.
