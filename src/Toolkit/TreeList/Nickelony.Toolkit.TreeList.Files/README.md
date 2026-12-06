# Nickelony.Toolkit.TreeList.Files

**A file explorer model for a Nickelony tree list**: the files below a folder, which an optional watcher keeps current, compact folders, file nesting, and the rules that turn drops, inline renames and the clipboard into file operations.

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

- **The operations are those of `Nickelony.Toolkit.FileOperations`.** `FileTreePolicy` maps a refusal of a plan to the `TreeListEditIssue` of the edit box, and a drop effect to a `FileTransferMode`.
- **The filter reaches the whole folder.** A controller over a `FileTreeSource` finds a name in a folder that no row opened, through an index of the root that the reloads of folders keep current.
- **A host decides what shows.** Set `FileTreeSourceOptions.EntryFilter` to a `FileTreeEntryFilter` that shows, dims or hides each entry, and a call of `FileTreeEntryFilter.Invalidate` reloads the open folders in place. `TreeListController.SetFilterMode` makes the text filter fuzzy.
- **A file can nest under another file.** Set `FileTreeSourceOptions.Nesting` to `FileNestingPolicy.Default`, and `Counter.razor.cs` is a child row of `Counter.razor`. Pass the same policy to the `FileOperationService`, and a rename of the parent renames the nested files with it.
- **A drag that moves can ask first.** Set `FileTreePolicy.ConfirmMoveAsync` to a callback that shows the question; `false` cancels the drop and changes nothing, and a copy never asks. Set the same callback as `FileClipboardService.ConfirmMoveAsync`, and a paste of cut files asks too.
- **A rename can ask first.** Set `FileTreePolicy.ConfirmRenameAsync` to a callback that shows the question; `false` rejects the commit and changes nothing, and a creation never asks.
- **The watcher is optional.** The tree reloads the folders of its own operations at once, and the watcher's echo of those changes reloads nothing.
- **A window creates the controller on its UI thread.** An operation finishes on a pool thread, and the controller brings the reload back to the thread that created it. A host without a UI thread passes a dispatcher instead.

The [tree list guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md#files) owns the drop rules and the compact folders, and the [file operations guide](https://github.com/Nickelony/Toolkit/blob/main/docs/FileOperationsGuide.md) owns the operations.

## License

MIT © 2018-2026 Kewin Kupilas.
