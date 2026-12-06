# Nickelony.Toolkit.RecycleBin

**A send to the Windows recycle bin that never deletes permanently** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: a file or a folder goes to the bin with no dialog, or the result says the call refused and the item stays.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.RecycleBin.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.RecycleBin)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The shell deletes an item for good when its volume has no recycle bin, as for a network share or a removable drive. `ShellRecycleBin` stops the operation before that happens, so a host that offers a delete the user can take back never loses an item. The package references no other package, and it recycles on Windows only in this version.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.RecycleBin --prerelease
```

```csharp
using Nickelony.Toolkit.RecycleBin;

if (ShellRecycleBin.CanRecycle(path))
{
    RecycleResult result = await ShellRecycleBin.RecycleAsync(path, cancellationToken);

    if (result.Outcome is RecycleOutcome.Recycled)
        Console.WriteLine(result.RecycledPath);
}
```

`CanRecycle` is the platform guard of the package, so the call after it raises no CA1416 warning on any target.

## Remarks

- **An item is in the bin afterwards or untouched.** Where the shell would delete for good, `Recycle` returns `Refused` and the item stays, and a shell that fails returns `Failed` and leaves the item too.
- **`Recycle` returns where the item went.** `Recycled` carries the full path of the item inside the recycle bin, as the shell reports it, in `RecycledPath`. If the shell gives no readable place for an item that left its place, the result is `LocationUnknown` and cannot tell where the item is: it is most likely in the bin, and `Failure` says when the shell reported it as deleted without a place there.
- **`CanRecycle` predicts the answer from the drive type.** A fixed drive of Windows can recycle, and so can a relative path while the current directory is on one; a share, a removable drive, a `null` or blank path, and a system that this version cannot recycle on (today every system other than Windows) cannot, and the answer is `false` and never an exception. A call that the prediction accepts can still end as `Refused`, such as for an item larger than the bin.
- **A caller error throws.** A blank path and a missing item make `Recycle` and `RecycleAsync` throw, and so does `Recycle` off Windows, with `PlatformNotSupportedException`: the system is refused before the existence of the item is looked at, and nothing is touched. `Recycle` and `RecycleAsync` are marked for Windows, and `CanRecycle` is the guard. A token that is already canceled when the task of `RecycleAsync` starts is no error: the task completes with `Canceled`, and the item stays. The token is checked once, before the item is looked at, so a token canceled after that does not stop the call.
- **The call shows nothing.** The user is told by the host, because the operation shows no dialog, confirmation or error.
- **`RecycleAsync` keeps the calling thread free.** The shell operation is apartment-threaded, so each call runs on a thread of its own, and a host on a UI thread uses the asynchronous form.
- **A host joins it to a trash through `IFileTrash`.** `Nickelony.Toolkit.FileOperations` keeps the trash seam and references this package nowhere; the host implements `IFileTrash` over the shell, sends the item with `ShellRecycleBin` and returns the `RecycledPath` that `Recycle` gave as the token, and brings its own restore.

The [recycle bin guide](https://github.com/Nickelony/Toolkit/blob/main/docs/RecycleBinGuide.md) owns the refusal rules and the way a host joins the bin to a delete that undoes.

## License

MIT © 2018-2026 Kewin Kupilas.
