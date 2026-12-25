# Nickelony.Toolkit.Undo

**Undo and redo for any application**: one history per context, groups that one user action fills, entries that span several histories, a saved point, and barriers for what cannot be reverted.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Undo.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Undo)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references only `Nickelony.Toolkit.AsyncCoordination` for the dispatcher contract and draws nothing, so a document editor, a tree of files, a 3D level editor and a console tool use the same model. A history keeps the done and the undone steps of one context, and a tracker holds the histories, so the typing of an editor, a move in an explorer and a rename across files undo in the order they were made.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Undo --prerelease
```

An action opens a group, and every entry recorded while the group is open joins it as one step:

```csharp
using Nickelony.Toolkit.Undo;

UndoTracker tracker = new();
UndoHistory level = tracker.CreateHistory("level");

int volume = 3;

using (tracker.BeginGroup("Mute"))
{
    int before = volume;
    volume = 0;

    level.Record(UndoEntryFactory.Create("Set volume", () => volume = before, () => volume = 0));
}

UndoResult undo = await level.UndoAsync();                            // volume is 3 again
Console.WriteLine($"{undo.Outcome}: {level.NextRedo?.Description}");  // Applied: Mute
```

## Remarks

- **An entry describes itself and checks itself.** A check answers ready, blocked or obsolete, so an entry
  whose objects are gone is dropped instead of corrupting the state, and the result names it.
- **A capture records the state before and after a change** as one entry that swaps the two, so no class is written for a change of a property.
- **A spanning entry sits on several histories** and runs only when no later step lies over it in any of them. A refusal names the step in the way, and the host undoes that one, undoes only the part of one history, or discards the entry.
- **Several authors share one history.** A step names who made it and which places it changed, and `UndoHistory.ForAuthor` undoes the steps of one author past those of others in other places. A host with one author names neither.
- **A group can be taken back.** `UndoGroup.RevertAsync` undoes what an open group collected and adds no step, so an action that fails halfway leaves nothing behind.
- **A save counts as failed until the host completes it.** `UndoHistory.TryBeginSave` keeps changes out while the
  document is read, and `IsDirty` stays true when the write throws.
- **A failure sets a barrier** for the places of its step, because the other entries there were made for a state that is gone, and a run reports its result through `UndoTracker.RunCompleted`.
- **Recording and reading are safe from any thread**, and an entry that touches a thread-affine object names its dispatcher.

The [undo guide](https://github.com/Nickelony/Toolkit/blob/main/docs/UndoGuide.md) owns the entry contract, the groups and the saved point, the [guide for several authors](https://github.com/Nickelony/Toolkit/blob/main/docs/UndoAuthorsGuide.md) the places and the steps over several histories, and the [design note](https://github.com/Nickelony/Toolkit/blob/main/docs/UndoHistoryDesign.md) owns the reasons.

## License

MIT © 2018-2026 Kewin Kupilas.
