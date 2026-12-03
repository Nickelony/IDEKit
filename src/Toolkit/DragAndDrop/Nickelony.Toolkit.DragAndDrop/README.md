# Nickelony.Toolkit.DragAndDrop

**A UI-framework-neutral core of drag and drop** for any control: the session and the payload of a drag, a hub that connects sources and targets, the coordinators that decide an effect and run the work of a drop, and the policies of a source and a target.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.DragAndDrop.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.DragAndDrop)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references no UI framework and, of the packages, only `Nickelony.Toolkit.Localization`, which checks the count format of its texts, so a tree list, a list box and a window of an application share one model of a drag. `Nickelony.Toolkit.TreeList` takes it for the drags of its rows.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.DragAndDrop --prerelease
```

`ListDropPolicy` reorders the items of a plain list and exchanges items with a list of the same type. A key binding moves items through the same decision as a drop, and `DropRequest.CreateMove` builds the request of that move for any policy:

```csharp
using Nickelony.Toolkit.DragAndDrop;

List<string> triggers = ["fire", "open", "close"];

TransferResult result = await new ListDropPolicy().MoveAsync(triggers, ["fire"], delta: 1);
// triggers is now ["open", "fire", "close"]
```

A host with its own rules implements `IDropPolicy`. This one copies the text files that the file manager drops:

```csharp
sealed class TextFilePolicy(List<string> opened) : IDropPolicy
{
    public DropDecision Decide(DropRequest request) =>
        request.Payload.IsExternal && request.Payload.FilePaths.All(file => file.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            ? DropDecision.Accept(TransferEffects.Copy) with { Hint = $"Open {request.Payload.FilePaths.Count} files" }
            : DropDecision.Reject("Only text files can be dropped here.");

    public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken)
    {
        opened.AddRange(request.Payload.FilePaths);
        return Task.FromResult(TransferResult.Completed(TransferEffects.Copy, [.. request.Payload.FilePaths]));
    }
}
```

Controls that exchange items share one `DragHub`, an instance a host owns, so two windows and the tests of one process stay apart. `Nickelony.Toolkit.DragAndDrop.Wpf` and `Nickelony.Toolkit.DragAndDrop.Avalonia` attach these policies to a list box with `DragAndDropBehavior`.

## Remarks

- **A policy takes objects.** The attached property of a control cannot be generic, so one policy class serves a list box and a tree list. `DragPayload.TryGetItems<T>` and `DropRequest.TryGetTargetItem<T>` read the typed items.
- **A drop has one effect.** `TransferEffects` is a set for what the source and the system allow and one flag for a decision, because the operating system applies its own modifier rules to a set.
- **Lists of different types need `ListDropPolicy<T>`.** `ListDropPolicy` exchanges items only with a list of the same runtime type, and neither policy uses reflection.
- **A host with a model or an undo stack sets the hooks of `ListDropOptions`,** so a drop calls its commands instead of the calls of the list, and an `ObservableCollection<T>` can reorder one item with its `Move`.
- **A slow policy answers later.** `DropDecision.Defer` takes the work that produces the answer. The coordinator asks it once for a place, refuses the drop and shows the hint while it runs, and cancels it when the pointer moves on.
- **The work of a drop starts after the drop callback of the system returned,** so a policy that raises a dialog does not do it inside the callback.
- **The coordinators and the facts an adapter reads sit in `Nickelony.Toolkit.DragAndDrop.Adapters`.** A host imports them only to adapt an engine or a control.

The [drag and drop guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DragAndDropGuide.md) owns the policies, the hub and the handler, the [tree list guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md#drag-and-drop) describes the drag and drop of the tree list, and the [design note](https://github.com/Nickelony/Toolkit/blob/main/docs/DragAndDropDesign.md) owns the reasons.

## License

MIT © 2018-2026 Kewin Kupilas.
