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
with no editor takes it as it is.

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

A failure is a result and not an exception, and a write that did not reach its publish leaves the old file
untouched.

## Remarks

- **The destination holds the old content or the complete new content.** The writer flushes the staged file to
  the device before it publishes, so the guarantee holds across a power loss and across a crash.
- **Each write costs a device flush**, which is why the package does not suit a file that changes on every keystroke.
- **The directory must exist.** The writer stages a `.{guid}.tmp` file beside the destination, so the publish
  never crosses a volume, and it does not create the directory.
- **`AtomicWriteMode` states what the destination holds.** The default replaces a file or creates it,
  `ReplaceExisting` fails when no file exists, and `CreateNew` fails when anything exists and leaves it
  intact.
- **`AtomicWriteOptions.Precondition` guards a stale view.** The writer runs it once the content is staged,
  before each retry, and before the second pick that `ReplaceOrCreate` makes after the destination changed
  under it.
- **A `false` from the precondition ends the write as `Rejected`** with the destination untouched, so a caller that
  read the file earlier never overwrites a change it has not seen.
- **A publish that meets a sharing or lock violation is retried** a bounded number of times after short
  delays, because a scanner or an indexer holds a file only briefly.
- **`PublishStateUnknown` asks the caller to read the destination.** The publish raised an error that does not
  say whether it took effect.
- **`AtomicWriteResult.StagedFilePath` names the only copy of the new content.** It is set when the replace removed
  the old file and the staged file could not be moved into place, and the writer keeps that file.
- **The replacement is a new file.** On Windows `File.Replace` carries the attributes and the access control
  entries of the old file over, and on a Unix-like system the writer gives the replacement the old permission
  bits. Ownership and extended attributes are not carried across.
- **Two writers of one destination are not coordinated.** The last publish wins, and
  a Windows replace that loses a race can leave the replaced file beside the destination under a backup name.
- **Coordinate several processes that write one file yourself.** Hold your own lock, or use a `Precondition` that
  compares the destination with what the caller read.
- **`AtomicFilePrimitives` substitutes the file operations**, including the probe that picks between a replace
  and a move, so a test makes a race or a half-completed publish deterministic.
- **`SharingViolationRetry` runs any file operation again** after a short delay while it fails with a sharing
  or lock violation, a bounded number of times:
  `await SharingViolationRetry.RunAsync(() => File.Move(source, destination), cancellationToken);`.

## License

MIT © 2026 Kewin Kupilas.
