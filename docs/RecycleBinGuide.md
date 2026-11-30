# Recycle bin guide

`Nickelony.Toolkit.RecycleBin` sends a file or a folder to the recycle bin of Windows with no dialog, and refuses
instead of deleting permanently. The package references no other package, and its one type, `ShellRecycleBin`, recycles on
Windows only in this version.

## Example

```csharp
using Nickelony.Toolkit.RecycleBin;

if (ShellRecycleBin.CanRecycle(path))
{
    string inTheBin = await ShellRecycleBin.RecycleAsync(path, cancellationToken);
}
```

`CanRecycle` is marked as the platform guard of the package, so the code above raises no CA1416 warning in a project
that targets every system, while a call of `Recycle` or `RecycleAsync` outside a guard does.

## Rules

- **An item is in the bin afterwards or untouched.** The shell recycles an item when its volume has a bin that can take it,
  and otherwise deletes it for good. `Recycle` stops before that: a volume that has no bin, such as a network share, or an
  item that the bin cannot take, ends as an `IOException` and the item stays where it was. The one other `IOException`
  is a shell that gives no readable place for an item that left its place: the call cannot tell where the item is, it is
  most likely in the bin, and the message says when the shell reported the item as deleted without a place there.
- **`Recycle` returns where the item went.** The result is the full path of the item inside the recycle bin, which the
  shell reports for the item it recycled (the `$R...` item under `$Recycle.Bin`). A host that backs `IFileTrash`
  returns it as the token of `MoveToTrash`.
- **`CanRecycle` predicts the answer from the drive type.** A fixed drive of Windows can recycle, and a share, a
  removable drive, a path that is not rooted and a system that this version cannot recycle on (today every system other than
  Windows) cannot. The answer is a prediction, so a call that it accepts can still end in an `IOException`.
- **Off Windows, `Recycle` and `RecycleAsync` throw `PlatformNotSupportedException`.** They check the system after the
  blank path and before the existence of the item, so the exception does not depend on the path, nothing is touched, and
  `RecycleAsync` throws it from the call and not from the task. `CanRecycle` is `false` there.
- **The call shows nothing.** It shows no dialog, confirmation or error, and the host tells the user.
- **`RecycleAsync` runs the call off the calling thread.** The shell operation is apartment-threaded, so each call runs it on
  a thread of its own and blocks until it ends, and a host on a UI thread uses `RecycleAsync`.

## Joining the bin to a delete that undoes

`Nickelony.Toolkit.FileOperations` keeps the trash seam, `IFileTrash`, and references this package nowhere. A host that
wants a delete into the recycle bin implements `IFileTrash` itself: its `MoveToTrash` sends the item through
`ShellRecycleBin.Recycle` and returns the path that the call gave as the token, which its `CanRestore` and `Restore` take,
and its `Restore` needs native code of the system, which neither package supplies. The [file operations
guide](FileOperationsGuide.md#the-trash) describes the trash and what an undo of a trashed delete refuses.
