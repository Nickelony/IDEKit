# Nickelony.Toolkit.TreeList.Files

**A file explorer model for a Nickelony tree list**: the files below a folder kept current by a watcher, compact folders, file nesting, and the rules that turn drops, inline renames and the clipboard into file operations.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.TreeList.Files.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.TreeList.Files)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package turns a folder into the source and the rules of a `Nickelony.Toolkit.TreeList` tree, over the `FileOperationService` of `Nickelony.Toolkit.FileOperations`. It draws nothing, so a window package shows the rows: `Nickelony.Toolkit.TreeList.Wpf` or `Nickelony.Toolkit.TreeList.Avalonia`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.TreeList.Files --prerelease
```

One folder, one service for its operations, and a controller over both:

```csharp
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.FileOperations;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.TreeList.Files;

var source = new FileTreeSource(@"C:\Projects\Sample", LocalFileTreeFileSystem.Instance);
var service = new FileOperationService(LocalWritableFileTreeFileSystem.Instance);
var policy = new FileTreePolicy(service, source);

using IDisposable follow = source.Follow(service);

// Created on the UI thread: the source raises its changes on a pool thread, and the controller brings them back to the creating thread.
var controller = new TreeListController<FileTreeItem, string>(
    source,
    new TreeListControllerHooks<FileTreeItem> { DescribeItem = item => item.Describe() },
    policy);

source.StartWatching();

// A window calls these for the user; "a/b/c.txt" creates both folders.
await service.CreateAsync(@"C:\Projects\Sample", "a/b/c.txt", isFolder: false, CancellationToken.None);
await service.History.UndoAsync();
```

## Remarks

- **The operations are those of `Nickelony.Toolkit.FileOperations`.** The plan before the disk changes, the name rules, the conflict question, the trash, the undo and the participant of a document store belong to that package, and `FileTreePolicy` maps a refusal of a plan to the `TreeListEditIssue` of the edit box and a drop effect to a `FileTransferMode`.
- **The filter reaches the whole folder.** A controller over a `FileTreeSource` finds a name in a folder that no row opened, from an index of the root that the first search reads and the reloads of folders keep current.
- **A filter of the host decides what shows.** Set `FileTreeSourceOptions.EntryFilter` to a `FileTreeEntryFilter` that shows, dims or hides each entry by its path, name, kind and attributes. A call of `FileTreeEntryFilter.Invalidate` reloads the open folders in place, keeping their expand state, selection and focus, and the same filter can serve the file list of `Nickelony.Toolkit.QuickPick.Files`. A dimmed entry is a muted row, and `TreeListController.SetFilterMode` makes the filter on type fuzzy.
- **A file can nest under another file.** Set `FileTreeSourceOptions.Nesting` to `FileNestingPolicy.Default`, and `Counter.razor.cs` is a child row of `Counter.razor`. Pass the same policy to the `FileOperationService`, and a rename of the parent renames the nested files with it.
- **A drag that moves can ask first.** Set `FileTreePolicy.ConfirmMove` to a callback that shows the question; `false` cancels the drop and changes nothing, and a copy never asks.
- **The watcher is optional.** The tree reloads the folders of its own operations at once, remembers them for a moment so the watcher's echo reloads nothing, and reloads the folders the watcher reports.
- **A window creates the controller on its UI thread.** An operation finishes on a pool thread, so the reload it raises reaches the controller from there, and the controller brings it back to the thread that created it. A host without a UI thread passes a dispatcher instead.

The [tree list guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md#files) owns the drop rules and the compact folders, and the [file operations guide](https://github.com/Nickelony/Toolkit/blob/main/docs/FileOperationsGuide.md) owns the operations.

## License

MIT © 2018-2026 Kewin Kupilas.
