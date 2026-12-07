# Recycle bin guide

`Nickelony.Toolkit.RecycleBin` sends a file or a folder to the recycle bin of Windows with no dialog, and refuses
instead of deleting permanently. The package references no other package, and its one static class, `ShellRecycleBin`,
recycles on Windows only in this version.

## Example

```csharp
using Nickelony.Toolkit.RecycleBin;

if (ShellRecycleBin.CanRecycle(path))
{
    RecycleResult result = await ShellRecycleBin.RecycleAsync(path, cancellationToken);

    if (result.Outcome is RecycleOutcome.Recycled)
        Console.WriteLine(result.RecycledPath);
}
```

`CanRecycle` is marked as the platform guard of the package, so the code above raises no CA1416 warning in a project
that targets every system, while a call of `Recycle` or `RecycleAsync` outside a guard does.

## Rules

- **An item is in the bin afterwards or untouched.** The shell recycles an item when its volume has a bin that can take it,
  and otherwise deletes it for good. `Recycle` stops before that, and the `RecycleResult` says how the call ended:

  | `RecycleOutcome` | Meaning |
  | --- | --- |
  | `Recycled` | The item is in the bin, and `RecycledPath` names its place there. |
  | `Refused` | The shell would delete the item for good, such as on a network share or for an item the bin cannot take, so nothing was done and the item stays where it was. |
  | `Failed` | The operation failed or the item was still in its place afterwards, and the item stays where it was. |
  | `LocationUnknown` | The item left its place, but the shell gave no readable place for it in the bin: it is most likely in the bin, and `Failure` says when the shell reported it as deleted without a place there. |
  | `Canceled` | The token of `RecycleAsync` was canceled before the shell started, so nothing was done and the item stays where it was. |

  A host that switches over the outcome keeps a default branch, because the enum can grow. `Failure` holds an
  `IOException` that names the item, or the error of the shell, for every outcome but `Recycled` and `Canceled`.
- **`Recycle` returns where the item went.** `RecycledPath` is the full path of the item inside the recycle bin, which the
  shell reports for the item it recycled (the `$R...` item under `$Recycle.Bin`). A host that backs `IFileTrash`
  returns it as the token of `MoveToTrash`.
- **`CanRecycle` predicts the answer from the drive type.** A fixed drive of Windows can recycle, and so can a
  relative path while the current directory is on one. A share, a removable drive, a `null` or blank path, and a system
  that this version cannot recycle on (today every system other than Windows) cannot. It never throws for a path,
  because `false` is its answer there. The answer is a prediction, so a call that it accepts can still end as
  `Refused` or `Failed`.
- **A caller error throws.** A blank path and a missing item make `Recycle` and `RecycleAsync` throw, and so does a
  system that is not Windows, with `PlatformNotSupportedException`. They check the system after the blank path and
  before the existence of the item, so the exception does not depend on the path, nothing is touched, and
  `RecycleAsync` throws it from the call and not from the task. `CanRecycle` is `false` there.
- **A canceled token is a result, checked once.** `RecycleAsync` checks its token once, when the task starts and before
  it looks at the item. A token that is canceled by then completes the task with `Canceled` and never throws for it; the
  item is not looked at, so a missing item does not throw then. A token that is canceled after that check does not stop
  the call, which completes with the result of the shell, because an operation that started is not interrupted.
- **The call shows nothing.** It shows no dialog, confirmation or error, and the host tells the user.
- **`RecycleAsync` runs the call off the calling thread.** The shell operation is apartment-threaded, so each call runs it on
  a thread of its own and blocks until it ends, and a host on a UI thread uses `RecycleAsync`.

## Joining the bin to a delete that undoes

`Nickelony.Toolkit.FileOperations` keeps the trash seam, `IFileTrash`, and references this package nowhere. A host that
wants a delete into the recycle bin implements `IFileTrash` itself: its `MoveToTrash` sends the item through
`ShellRecycleBin.Recycle` and returns the `RecycledPath` of the result as the token, which its `CanRestore` and `Restore` take,
and its `Restore` needs native code of the system, which neither package supplies.

Its `MoveToTrash` throws for any outcome but `Recycled`, because `IFileTrash` reports a failure as an `IOException` and
only `Recycled` carries the `RecycledPath` that the token needs. It throws `result.Failure` when that is an
`IOException` and otherwise an `IOException` that wraps it, as the sample of the [file operations
guide](FileOperationsGuide.md#the-trash) does, because the failure can be an error of the shell, and a `Failure` that is
`null` has nothing to throw.

A host that has no restore overrides `Delete` of a `WritableFileTreeFileSystemDecorator` instead, and the delete is a
barrier in the undo history. The file operations guide describes the trash and what an undo of a trashed delete refuses.
