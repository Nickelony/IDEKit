# Nickelony.Toolkit.RecycleBin

**A send to the Windows recycle bin that never deletes permanently** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: a file or a folder goes to the bin with no dialog, or the call refuses and the item stays.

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
    string inTheBin = await ShellRecycleBin.RecycleAsync(path, cancellationToken);
}
```

`CanRecycle` is the platform guard of the package, so the call after it raises no CA1416 warning on any target.

## Remarks

- **An item is in the bin afterwards or untouched.** Where the shell would delete for good, `Recycle` throws an `IOException` and the item stays.
- **`Recycle` returns where the item went.** The result is the full path of the item inside the recycle bin, as the shell reports it. If the shell gives no readable place for an item that left its place, the call throws an `IOException` and cannot tell where the item is: it is most likely in the bin, and the message says when the shell reported it as deleted without a place there.
- **`CanRecycle` predicts the answer from the drive type.** A fixed drive of Windows can recycle; a share, a removable drive, a path that is not rooted and a system that this version cannot recycle on (today every system other than Windows) cannot. A call that the prediction accepts can still end in an `IOException`, such as for an item larger than the bin.
- **Off Windows, `Recycle` throws `PlatformNotSupportedException`.** The system is refused before the existence of the item is looked at, and nothing is touched. `Recycle` and `RecycleAsync` are marked for Windows, and `CanRecycle` is the guard.
- **The call shows nothing.** The user is told by the host, because the operation shows no dialog, confirmation or error.
- **`RecycleAsync` keeps the calling thread free.** The shell operation is apartment-threaded, so each call runs on a thread of its own, and a host on a UI thread uses the asynchronous form.
- **A host joins it to a trash through `IFileTrash`.** `Nickelony.Toolkit.FileOperations` keeps the trash seam and references this package nowhere; the host implements `IFileTrash` over the shell, sends the item with `ShellRecycleBin` and returns the path that `Recycle` gave as the token, and brings its own restore.

The [recycle bin guide](https://github.com/Nickelony/Toolkit/blob/main/docs/RecycleBinGuide.md) owns the refusal rules and the way a host joins the bin to a delete that undoes.

## License

MIT © 2018-2026 Kewin Kupilas.
