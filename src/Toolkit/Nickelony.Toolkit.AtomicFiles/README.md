# Nickelony.Toolkit.AtomicFiles

**Atomic file writes** for any application: the content is staged beside the destination, flushed to the
device and published by a replace or a move, so a crash, a power loss or a failed write leaves the old file or
the complete new one, never a partial file.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.AtomicFiles.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.AtomicFiles)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

Deleting a file and then moving a temporary file in leaves no file under that name when the process dies
between the two steps, and `File.WriteAllText` truncates the destination before it writes. A project file, a
settings file or a saved level needs neither failure, and the package references nothing, so an application
with no editor can use it as it is.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.AtomicFiles --prerelease
```

```csharp
using System.Text;
using Nickelony.Toolkit.AtomicFiles;

var writer = new AtomicFileWriter();
byte[] content = Encoding.UTF8.GetBytes(json);

AtomicWriteResult result = await writer.WriteAsync(@"C:\Maps\level.map", content);

if (result.Outcome != AtomicWriteOutcome.Written)
    Console.Error.WriteLine($"{result.Outcome}: {result.Exception?.Message}");
```

## Remarks

- **The destination holds the old content or the complete new content.** The writer flushes the staged file to the
  device before it publishes, so the guarantee holds across a power loss and across a crash. The one exception is a
  Windows replace that fails after it moved the old file away and whose recovery move also fails: the result is
  `PublishStateUnknown` and `StagedFilePath` names the only copy of the new content. On Windows the destination name is
  also absent for a moment while the replace runs, so a reader that opens it then finds no file and retries.
- **A failure is a result and not an exception.** `WriteAsync` returns an `AtomicWriteResult` whose `Outcome` and
  `Exception` say what happened, and a write that did not reach its publish leaves the old file untouched.
- **`WriteStreamAsync` takes a callback instead of bytes.** The callback streams a source of any size into the staged
  file, and `AtomicWriteResult.ThrowIfNotWritten` turns a result into an exception for a caller that does not branch on
  outcomes: an I/O or access error as it was, and any other outcome as a typed `AtomicWriteException`.
- **`ExclusiveFileLock` is a lock file for a folder.** One process holds it, a contender on Windows reads who holds it, and the file goes away with the handle, so a killed process leaves no lock. `AcquireAsync` waits for it with an asynchronous delay and reports a timeout as a result.
- **The folder must exist.** The writer stages a `.{guid}.tmp` file beside the destination and does not create
  the folder.
- **`AtomicFolderReplacer` swaps a folder.** The caller stages the new folder beside the destination; the replacer moves the old one aside, moves the staged one in and deletes the old one, and a failed swap puts the old folder back. `AtomicFolderReplaceResult.ThrowIfNotReplaced` turns a result into an exception for a caller that does not branch on outcomes.
- **`FileHolderLocator.Find` names who refused.** When Windows refuses to move or delete a file or a folder, it lists the
  processes that hold it open; the answer is empty on every other platform.

The [atomic files guide](https://github.com/Nickelony/Toolkit/blob/main/docs/AtomicFilesGuide.md) owns the outcomes,
the write modes, the precondition, the retry of a sharing violation and the substitution of the file operations.

## License

MIT © 2018-2026 Kewin Kupilas.
