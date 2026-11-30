# Nickelony.Toolkit.RecycleBin

**A send to the Windows recycle bin that never deletes permanently** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: a file or a folder goes to the bin with no dialog, or the call refuses and the item stays.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.RecycleBin.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.RecycleBin)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The shell deletes an item for good when its volume has no recycle bin, as for a network share or a removable drive. `ShellRecycleBin` stops the operation before that happens, so a host that offers a delete the user can take back never loses an item. The package references no other package, and its one type is marked for Windows.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.RecycleBin --prerelease
```

```csharp
using Nickelony.Toolkit.RecycleBin;

if (ShellRecycleBin.CanRecycle(path))
    await ShellRecycleBin.RecycleAsync(path, cancellationToken);
```

## Remarks

- **An item is in the bin afterwards or untouched.** Where the shell would delete for good, `Recycle` throws an `IOException` and the item stays.
- **`CanRecycle` predicts the answer from the drive type.** A fixed drive can recycle; a share, a removable drive and a path that is not rooted cannot. A call that the prediction accepts can still end in an `IOException`, such as for an item larger than the bin.
- **The call shows nothing.** The user is told by the host, because the operation shows no dialog, confirmation or error.
- **`RecycleAsync` keeps the calling thread free.** The shell operation is apartment-threaded, so each call runs on a thread of its own, and a host on a UI thread uses the asynchronous form.
- **A host joins it to a trash through `IFileTrash`.** `Nickelony.Toolkit.FileOperations` keeps the trash seam and references this package nowhere; the host implements `IFileTrash` over the shell, sends the item with `ShellRecycleBin` and brings its own restore.

The [recycle bin guide](https://github.com/Nickelony/Toolkit/blob/main/docs/RecycleBinGuide.md) owns the refusal rules and the way a host joins the bin to a delete that undoes.

## License

MIT © 2018-2026 Kewin Kupilas.
