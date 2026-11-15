# Nickelony.Toolkit.TreeList.Files

**A file explorer model for a Nickelony tree list**: the files below a folder kept current by a watcher, compact folders, file nesting, nested creation such as `a/b/c.txt`, name validation per file system, and move, copy, rename and delete with conflicts and undo.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.TreeList.Files.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.TreeList.Files)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package turns a folder into the source and the rules of a `Nickelony.Toolkit.TreeList` tree. It draws nothing, so a window package shows the rows: `Nickelony.Toolkit.TreeList.Wpf` or `Nickelony.Toolkit.TreeList.Avalonia`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.TreeList.Files --prerelease
```

One folder, one service for its operations, and a controller over both:

```csharp
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.TreeList.Files;

var source = new FileTreeSource(@"C:\Projects\Sample", LocalFileTreeFileSystem.Instance);
var service = new FileOperationService(LocalWritableFileTreeFileSystem.Instance);
var policy = new FileTreePolicy(service, source);

using IDisposable follow = source.Follow(service);

// Created on the UI thread: the source raises its changes on a pool thread, and the dispatcher brings them back.
var controller = new TreeListController<FileTreeItem, string>(
    source,
    new TreeListControllerHooks<FileTreeItem> { DescribeItem = item => item.Describe() },
    policy,
    dispatcher: new SynchronizationContextDispatcher());

source.StartWatching();

// A window calls these for the user; "a/b/c.txt" creates both folders.
await service.CreateAsync(@"C:\Projects\Sample", "a/b/c.txt", isFolder: false, CancellationToken.None);
await service.History.UndoAsync();
```

## Remarks

- **Nothing changes the disk before a plan exists.** `FileOperationPlanner` returns the steps of an operation, or the reason it is refused, and `FileOperationService` carries them out one at a time.
- **A name is checked by the rules of a file system.** `FileNamePolicy` has a preset for Windows, Linux and macOS and a portable one, and never trims a name silently.
- **Undo reverts what ran.** Each operation is an entry of an `UndoHistory` of `Nickelony.Toolkit.Undo`, which the service takes or creates. A delete into an `IFileTrash`, such as a `FolderFileTrash`, undoes. A permanent delete, and a move that replaces an item, record a barrier instead, and the undo of a copy is refused once the copy was edited or gained a file.
- **A document store joins an operation through `IFileOperationParticipant`**, which can refuse a delete, re-key open documents after a rename and close them after a delete, without this package knowing the store. `Nickelony.CodeKit.Documents.Views.TreeList` supplies that join for a host with a `Nickelony.CodeKit.Documents` store.
- **The filter reaches the whole folder.** A controller over a `FileTreeSource` finds a name in a folder that no row opened, from an index of the root that the first search reads and the reloads of folders keep current.
- **A filter of the host decides what shows.** Set `FileTreeSourceOptions.EntryFilter` to a `FileTreeEntryFilter` that shows, dims or hides each entry by its path, name, kind and attributes. A call of `FileTreeEntryFilter.Invalidate` reloads the open folders in place, keeping their expand state, selection and focus, and the same filter can serve the file list of `Nickelony.Toolkit.QuickPick.Files`. A dimmed entry is a muted row, and `TreeListController.SetFilterMode` makes the filter on type fuzzy.
- **A file can nest under another file.** Set `FileTreeSourceOptions.Nesting` to `FileNestingPolicy.Default`, and `Counter.razor.cs` is a child row of `Counter.razor`. Pass the same policy to `FileOperationService`, and a rename of the parent renames the nested files with it.
- **A drag that moves can ask first.** Set `FileTreePolicy.ConfirmMove` to a callback that shows the question; `false` cancels the drop and changes nothing, and a copy never asks.
- **The watcher is optional.** The tree reloads the folders of its own operations at once, remembers them for a moment so the watcher's echo reloads nothing, and reloads the folders the watcher reports.
- **A window passes its dispatcher to the controller.** An operation finishes on a pool thread, so the reload it raises reaches the controller from there, and the dispatcher brings it back to the UI thread.

The [tree list guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md) owns the file operations, the drop rules and the compact folders.

## License

MIT © 2018-2026 Kewin Kupilas.
