# Nickelony.Toolkit.DragDrop

**A UI-framework-neutral core of drag and drop** for any control: the session and the payload of a drag, a hub that connects sources and targets, the coordinators that decide an effect and run the work of a drop, and the policies of a source and a target.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.DragDrop.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.DragDrop)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references no other package and no UI framework, so a tree list, a list box and a window of an application share one model of a drag. `Nickelony.Toolkit.TreeList` takes it for the drags of its rows.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.DragDrop --prerelease
```

A target names its rules in an `IDropPolicy`. This one accepts text files from the file manager and copies them:

```csharp
using Nickelony.Toolkit.DragDrop;

sealed class TextFilePolicy(List<string> opened) : IDropPolicy
{
    public DropDecision Decide(DropRequest request) =>
        request.Payload.IsExternal && request.Payload.Files.All(file => file.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            ? DropDecision.Accept(TransferEffects.Copy) with { Hint = $"Open {request.Payload.Files.Count} files" }
            : DropDecision.Reject("Only text files can be dropped here.");

    public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken)
    {
        opened.AddRange(request.Payload.Files);
        return Task.FromResult(TransferResult.Completed(TransferEffects.Copy, [.. request.Payload.Files]));
    }
}
```

Controls that exchange items share one `DragHub`, an instance a host owns, so two windows and the tests of one process stay apart.

## Remarks

- **A policy takes objects.** The attached property of a control cannot be generic, so one policy class serves a list box and a tree list. `DragPayload.TryGetItems<T>` and `DropRequest.TryGetTargetItem<T>` read the typed items.
- **A drop has one effect.** `TransferEffects` is a set for what the source and the system allow and one flag for a decision, because the operating system applies its own modifier rules to a set.
- **A slow policy answers later.** `DropDecision.Defer` takes the work that produces the answer. The coordinator asks it once for a place, refuses the drop and shows the hint while it runs, and cancels it when the pointer moves on.
- **The work of a drop starts after the drop callback of the system returned,** so a policy that raises a dialog does not do it inside the callback.
- **The coordinators and the facts an adapter reads sit in `Nickelony.Toolkit.DragDrop.Adapters`.** A host imports them only to adapt an engine or a control.

The [tree list guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md#drag-and-drop) describes the drag and drop of the tree list, and the [design note](https://github.com/Nickelony/Toolkit/blob/main/docs/DragDropDesign.md) owns the rules of the package.

## License

MIT © 2026 Kewin Kupilas.
