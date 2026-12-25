# Nickelony.CodeKit.Documents.Views.FileOperations

**The join between the file operations of a host and the open documents of a store**: a rename re-keys the document and moves its tab, a delete closes it, and a delete of unsaved text is refused.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Documents.Views.FileOperations.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Documents.Views.FileOperations)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references `Nickelony.CodeKit.Documents.Views` and `Nickelony.Toolkit.FileOperations`, and no UI-framework package. The store changes the file of a document itself, so a rename, a move and a delete of those files go through the view coordinator that keeps the documents and their views in step.

## Getting started

```sh
dotnet add package Nickelony.CodeKit.Documents.Views.FileOperations --prerelease
```

```csharp
using Nickelony.CodeKit.Documents.Views.FileOperations;
using Nickelony.Toolkit.FileOperations;

var fileSystem = new DocumentWritableFileTreeFileSystem(coordinator);

var participant = new DocumentFileOperationParticipant(
    coordinator,
    new DocumentFileOperationHooks
    {
        Created = async (step, cancellationToken) => await tabs.OpenAsync(step.TargetPath),
        Moved = async (step, cancellationToken) => await bookmarks.MoveAsync(step.SourcePath!, step.TargetPath),
    });

var service = new FileOperationService(fileSystem, participants: [participant]);

// A rename of an open file moves its document and its tab; a delete of a file with unsaved text is refused.
FileOperationResult result = await service.RenameAsync(path, "renamed.txt");
```

## Remarks

- **Only a file that a document tracks goes through the coordinator.** A file nobody opened and the creation and the copy of a file are plain work of the inner file system, the local disk unless the host gives another. The coordinator hears of a move among them, so the undo history of the file goes with it.
- **A move that replaces an item carries the documents along.** The document of the moved file, or the documents below the moved folder, follow it onto the replaced path with their unsaved text. A move is refused, and nothing changes, whatever it moves, when a document shows the item it would replace or an item below it, and a failed move leaves the replaced item where it was.
- **The members block, so they run on a pool thread.** `FileOperationService` runs every step there, and the coordinator reaches the views through its dispatcher, so a call from the UI thread would wait on itself.
- **A delete of unsaved text is refused with the name of the document.** The participant asks the coordinator to publish the pending edits of each view first, so text a view has not handed to the store counts. A host that wants to delete anyway discards the document first.
- **The texts are replaceable.** `DocumentFileOperationMessages` holds the failures of the file system and the refusals of the participant, and both take it as an optional argument.
- **The hooks are optional follow-ups of the host.** `Created` opens a new file, `Moved` carries what the host keeps by path, `Deleting` runs before a delete takes something away, `Deleted` runs after it, and `DeleteFailed` runs when a delete that `Deleting` saw did not happen. The `tabs` and `bookmarks` in the example stand for the host's own objects.
- **A hook runs inside the run of the service.** `FileOperationService` runs one operation, undo or redo at a time, so a hook does not start an operation, an undo or a redo of the same service, and the undo and the redo of an entry call the hooks too. An operation that a hook starts is refused at the call, awaited or not: the returned task faults with `InvalidOperationException` before anything runs. An undo or a redo through the history ends as `UndoOutcome.Refused` with its entry kept when the hook awaits it, and also when it does not and the hook runs inside an undo or a redo of the service. One that a hook inside an operation starts and does not await is checked only when its entry runs, so it is refused while the run lasts and runs after the run ends; a hook must not start one without awaiting it. A hook that wants an operation, an undo or a redo to follow starts it where the execution context does not flow, such as in `Task.Run` under `ExecutionContext.SuppressFlow`, as the file operations guide shows.

The [file operations guide](https://github.com/Nickelony/Toolkit/blob/main/docs/FileOperationsGuide.md#participants) owns the participant contract, and the [document store guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreGuide.md) owns the store.

## License

MIT © 2018-2026 Kewin Kupilas.
