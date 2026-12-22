# Nickelony.Toolkit.FileOperations

**Create, rename, move, copy and delete files with a plan first and undo** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: name validation per file system, conflicts settled once, nested files that follow a rename, a trash, and a participant seam for a document store.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.FileOperations.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.FileOperations)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package draws nothing and references no tree list, no drag and drop and no UI framework, so a menu command, a script or a file tree can use it alone. `Nickelony.Toolkit.TreeList.Files` runs a file explorer on it.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.FileOperations --prerelease
```

```csharp
using Nickelony.Toolkit.FileOperations;

var service = new FileOperationService(LocalWritableFileTreeFileSystem.Instance);

// "a/b/c.txt" creates both folders and the file as one undoable operation.
FileOperationResult result = await service.CreateAsync(@"C:\Projects\Sample", "a/b/c.txt", isFolder: false, CancellationToken.None);

await service.TransferAsync([@"C:\Projects\Sample\a\b\c.txt"], @"C:\Projects\Sample", FileTransferMode.Move, CancellationToken.None);
await service.History.UndoAsync();
```

## Remarks

- **Nothing changes the disk before a plan exists.** `FileOperationPlanner` returns the steps of an operation, or the reason it is refused as a `FileOperationIssue`, and `FileOperationService` carries them out one at a time.
- **A name is checked by the rules of a file system.** `FileNamePolicy` has a preset for Windows, Linux and macOS and a portable one, and never trims a name silently.
- **Undo reverts what ran.** Each operation is an entry of an `UndoHistory` of `Nickelony.Toolkit.Undo`, which the service uses or creates. A delete into an `IFileTrash`, such as a `FolderFileTrash`, undoes. A permanent delete, and a move that replaces an item, record a barrier for their paths instead, and the undo of a copy is refused once the copy was edited or gained a file.
- **The trash is a seam.** `IFileTrash` takes a deleted item and gives it back, and a host that wants the recycle bin of Windows implements it over the shell, sending the item with `ShellRecycleBin` of `Nickelony.Toolkit.RecycleBin` and returning the `RecycledPath` that its `Recycle` gives as the token.
- **A file can nest under another file.** Pass `FileNestingPolicy.Default` to the service, and a rename of `Counter.razor` renames `Counter.razor.cs` with it.
- **A document store joins through `IFileOperationParticipant`**, which can refuse a delete, re-key open documents after a rename and close them after a delete, without this package knowing the store. `Nickelony.CodeKit.Documents.Views.FileOperations` supplies that join for a host with a `Nickelony.CodeKit.Documents` store.
- **Every text is a replaceable format.** `FileOperationMessages` holds the reasons, the failures and the plan labels, which are the titles of the undo history, so a host translates them by passing its own record to the service.
- **The file system is a seam.** `IWritableFileTreeFileSystem` lets a host with a virtual or remote file system supply its own, and `LocalWritableFileTreeFileSystem` works on the local disk. A host that changes one operation, such as a delete that sends the item to the recycle bin, derives from `WritableFileTreeFileSystemDecorator` and overrides that member.
- **`FoldersChanged` runs on a pool thread.** A host that updates a window from the event marshals to its UI thread.

The [file operations guide](https://github.com/Nickelony/Toolkit/blob/main/docs/FileOperationsGuide.md) owns the plans, the conflicts, the trash and the undo rules.

## License

MIT © 2018-2026 Kewin Kupilas.
