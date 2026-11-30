# Recycle bin guide

`Nickelony.Toolkit.RecycleBin` sends a file or a folder to the recycle bin of Windows with no dialog, and refuses
instead of deleting permanently. The package references no other package, and its one type, `ShellRecycleBin`, is marked
for Windows.

## Example

```csharp
using Nickelony.Toolkit.RecycleBin;

if (ShellRecycleBin.CanRecycle(path))
    await ShellRecycleBin.RecycleAsync(path, cancellationToken);
```

## Rules

- **An item is in the bin afterwards or untouched.** The shell recycles an item when its volume has a bin that can take it,
  and otherwise deletes it for good. `Recycle` stops before that: a volume that has no bin, such as a network share, or an
  item that the bin cannot take, ends as an `IOException` and the item stays where it was.
- **`CanRecycle` predicts the answer from the drive type.** A fixed drive can recycle, and a share, a removable
  drive, a path that is not rooted and any system other than Windows cannot. The answer is a prediction, so a call that it
  accepts can still end in an `IOException`.
- **The call shows nothing.** It shows no dialog, confirmation or error, and the host tells the user.
- **`RecycleAsync` runs the call off the calling thread.** The shell operation is apartment-threaded, so each call runs it on
  a thread of its own and blocks until it ends, and a host on a UI thread uses `RecycleAsync`.

## Joining the bin to a delete that undoes

`Nickelony.Toolkit.FileOperations` keeps the trash seam, `IFileTrash`, and references this package nowhere. A host that
wants a delete into the recycle bin implements `IFileTrash` itself: its `MoveToTrash` sends the item through
`ShellRecycleBin`, and its `Restore` needs native code of the system, which neither package supplies. The [file operations
guide](FileOperationsGuide.md#the-trash) describes the trash and what an undo of a trashed delete refuses.
