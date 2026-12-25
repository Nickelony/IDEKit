# Atomic files guide

`Nickelony.Toolkit.AtomicFiles` writes a file so that a crash, a power loss or a failed write leaves the old file
or the complete new one. It stages the content beside the destination, flushes it to the device and publishes it
by a replace or a move. This guide owns the guarantee and its one exception, the outcomes, the modes, the
precondition, the retry of a sharing violation and the substitution of the file operations.

The package references no other package, so an application with no editor can use it alone. Packages of this
repository, such as the document store and the workspace state, write through it.

## Example

```csharp
using System.Text;
using Nickelony.Toolkit.AtomicFiles;

var writer = new AtomicFileWriter();
byte[] content = Encoding.UTF8.GetBytes(json);

AtomicWriteResult result = await writer.WriteAsync(
    @"C:\Maps\level.map", content, cancellationToken: cancellationToken);

if (result.Outcome != AtomicWriteOutcome.Written)
    Console.Error.WriteLine($"{result.Outcome}: {result.Exception?.Message}");
```

## The guarantee

`WriteAsync` creates `.{guid}.tmp` in the destination's folder, writes the content, flushes it to the
physical device, and only then replaces or creates the destination. The flush is why the guarantee holds across a
power loss and not only across a crash: without it, a destination can come back empty behind a write that
reported success.

- **The destination holds the old content or the complete new content.** A reader never sees a partial file.
- **On Windows the name is absent for a moment.** The replace that keeps the old file's access control list, attributes,
  creation time and streams sets the old file aside before the new one takes its name, so a reader that opens the path
  in that moment finds no file, and a native watcher reports a delete and then a create of the one path. A reader retries a
  missing file or watches the folder. On a Unix-like system the publish is one rename and the name is never absent.
- **The staged file is beside the destination**, so the publish never crosses a volume, which a replace and a
  move do not support.
- **The staged file is removed on every path.** The exceptions are a staged file that holds the only copy of the
  new content, a holder that keeps the file open past the cleanup's retries, and a crash, which skips the
  cleanup and leaves the `.tmp` file behind. The cleanup does not observe the caller's token. A replace on Windows
  sets the old file aside as `.{guid}.bak` while it runs, and that file is removed or put back on every path by the
  same rules.
- **`Written` does not promise that the directory entry is on disk.** The flush covers the content of the staged
  file and not its directory entry, so a power loss right after a write can still bring back what the folder held
  before: the old file, or no file for a create.
- **Each write costs a device flush**, so the package does not suit a file that changes on every keystroke.
- **The folder must exist.** The writer does not create it, and a write into a missing folder ends as
  `Failed` with nothing staged. A path with no folder part, such as `level.map`, stages in the current
  directory.
- **The write needs permission to create a file in the destination's folder.** The staged file lives there, so a
  folder the process cannot write to ends the write as `Failed`, even when the destination file itself is
  writable.
- **A synchronous caller may block on the task.** Every await of `WriteAsync`, `WriteStreamAsync`
  and `AtomicFolderReplacer.ReplaceAsync` resumes without the context of the caller (`ConfigureAwait(false)`),
  and the delays of their retries are bounded, so a caller that cannot be asynchronous waits for the task
  without a deadlock, as long as a callback that it passes does not wait for the blocked thread, such as by an await
  that resumes on the context of the caller. The package has no synchronous `Write` or `Replace` for that reason.

The guarantee has one exception on Windows: a replace that fails after it moved the old file away, described in
[A replace that leaves the destination free](#a-replace-that-leaves-the-destination-free).

## Streaming content

`WriteStreamAsync` stages what a callback writes, so a source too large for a byte array, such as a zip entry or a
copy of another file, is published the same way as bytes.

```csharp
AtomicWriteResult result = await writer.WriteStreamAsync(
    destination,
    async (staged, token) =>
    {
        await using FileStream source = File.OpenRead(sourcePath);
        await source.CopyToAsync(staged, token);
    },
    new AtomicWriteOptions { LastWriteTimeUtc = File.GetLastWriteTimeUtc(sourcePath) },
    cancellationToken);
```

- **The writer flushes and disposes the staged stream**, so the callback does neither.
- **An `IOException` or an `UnauthorizedAccessException` from the callback ends the write as `Failed`**, with the
  destination untouched and the staged file removed. Any other exception propagates after the staged file is removed.
- **`LastWriteTimeUtc` stamps the staged file**, so the destination never shows the time of the staging.
- **The result has a `LastWriteTimeUtc` too**, the time of the content that was written. A caller that later looks for a
  change of another program compares the destination with it, because a time that it reads from the destination after the
  write can already be that of the other program.
- **The callback starts on the calling thread and may continue on a pool thread.** The writer calls it before its own
  first await, so it touches no object that a thread owns without marshaling to that thread.

## Throwing instead of branching

A caller that treats every outcome but `Written` as an error calls `ThrowIfNotWritten(path, cancellationToken)` on the
result. `Canceled` throws `OperationCanceledException`, and a `Failed` result that carries an `IOException` or an
`UnauthorizedAccessException` rethrows that exception. Every other outcome throws an `AtomicWriteException`, which is
an `IOException`, with the `Outcome`, the `DestinationPath` the caller named, the `StagedFilePath` and the result's
exception as its inner exception. The message of `PublishStateUnknown` says that the file could not be written and
may hold its earlier content or the new, whatever the file is. When the writer kept the staged file, it says instead
that the file is missing and names the staged file as the only copy of the new content. It does not guess a cause: a host that knows one filters on the `Outcome` of the
exception and names it, such as a program that holds the file.

`AtomicFolderReplaceResult.ThrowIfNotReplaced(path, cancellationToken)` does the same for a replaced folder:
`Replaced` returns, even when it reports a backup that could not be deleted. `Canceled` throws
`OperationCanceledException`, and a `Failed` or `RolledBack` result that carries an `IOException` or an
`UnauthorizedAccessException` rethrows that exception. `RollbackFailed` throws an `IOException` that says the
destination does not exist and names `BackupFolderPath`, where the old content waits, and every other outcome throws an
`IOException` that names the outcome and wraps the result's exception.

## A lock file for a folder

`ExclusiveFileLock.Acquire` takes a lock that one process at a time can hold, as a file that stays open without sharing
for writing and is deleted when its handle closes. A process that crashes or is killed therefore leaves no lock behind.

```csharp
ExclusiveFileLockResult result = ExclusiveFileLock.Acquire(
    Path.Combine(projectFolder, ".state", "project.lock"), holderJson);

if (result is { Outcome: ExclusiveFileLockOutcome.Acquired, Lock: { } held })
{
    using (held)
    {
        /* work on the folder */
    }
}
else if (result.Outcome == ExclusiveFileLockOutcome.HeldByOther)
{
    ShowHolder(result.HolderData);   // the bytes the holder wrote, or null if it has not written yet
}
```

- **The holder writes what a contender reads.** The bytes of `holderData` are the contract of the host, such as a JSON document with
  a process id and a user name.
- **A failure is a result.** A folder that refuses the file ends as `Unavailable` with the exception, and the call throws only for a
  blank path. `HeldByOther` carries the sharing error that showed the lock held, in `Exception`.
- **Asynchronous code waits with `AcquireAsync`.** `ExclusiveFileLock.AcquireAsync(path, timeout, holderData, cancellationToken)`
  takes the lock as `Acquire` does and, while another process holds it or the file refuses a try, tries again every 100
  milliseconds with an asynchronous delay. A refused file is tried again because the error can clear in a moment, as while a
  holder that lets go leaves the file delete-pending behind another open handle. A timeout ends with the result of the last
  try, `HeldByOther` with the holder data or `Unavailable`, and the exception of that try; a folder that cannot be made ends
  the wait at once as `Unavailable`, and a canceled token ends it as `Canceled`; none of them throws. `TimeSpan.Zero` tries
  once, and `Timeout.InfiniteTimeSpan` waits until the lock is taken or the token is canceled. `CrossProcessGate` of `Nickelony.Toolkit.AsyncCoordination` has
  no awaitable form, because a mutex belongs to the thread that took it, so an async caller uses this lock.
- **The lock guards among the processes that use it.** A process that ignores the lock file is not stopped.
- **A contender on Linux or macOS reads no holder.** The lock there is the exclusive advisory lock of the file, which also
  refuses the read, so `HolderData` is `null`.

## Outcomes

A failure is a result and not an exception. `WriteAsync` throws `ArgumentException` for a blank path, and it
lets an exception through when the caller's precondition or a substituted file operation throws anything but an
`IOException`, an `UnauthorizedAccessException` or a `PlatformNotSupportedException`, or throws an
`OperationCanceledException` while the caller's token is not canceled. The staged file is removed first in each
case. A `PlatformNotSupportedException` ends the write as `Failed`, or as `PublishStateUnknown` once the publish
started, as when a precondition throws it on a rerun before a retry.

| Outcome | Meaning | The destination holds |
| --- | --- | --- |
| `Written` | The publish took effect. | The complete new content. |
| `Rejected` | The precondition declined. | What it held, or what another writer left there. |
| `Canceled` | The token was canceled before the publish took effect. | What it held before this write, or what another writer left there. |
| `Failed` | The write did not take effect. | What it held before this write, or what another writer left there. |
| `PublishStateUnknown` | The publish raised an error that does not say whether it took effect. | Unknown: read it. |

- **`Canceled` ends only a write that has not published.** The publish is not interrupted, so a token canceled
  after it started does not undo it. A token is observed until the publish starts and
  during each wait for a retry.
- **`Failed` carries the exception.** It covers a destination that contradicts the mode or is a folder, a
  missing folder, an authorization error, a sharing violation that outlasted the retries, a precondition that
  threw an `IOException`, and an I/O error before the publish started. A destination that contradicts the mode
  or is a folder is detected before a byte is staged.
- **`PublishStateUnknown` asks the caller to read the destination.** An I/O or platform error that the writer
  cannot classify as a failure that published nothing ends this way, once the publish has started.
- **`Unknown`, the zero value of `AtomicWriteOutcome`, is never the outcome of `WriteAsync`.**

## Modes

`AtomicWriteOptions.Mode` states what the destination holds.

| Mode | Behavior |
| --- | --- |
| `ReplaceOrCreate` (default) | Replaces a file or creates it. |
| `ReplaceExisting` | Replaces a file and fails when none exists. |
| `CreateNew` | Creates the file and fails when anything exists, leaving it intact. |

- **A folder at the destination fails every mode**, because no staged file can replace one.
- **`CreateNew` keeps a file that appears meanwhile.** The move never overwrites, so a write that loses the race to
  another writer ends as `Failed` with the other writer's file untouched.
- **`ReplaceOrCreate` picks the replace or the move from one existence probe.** A destination that another
  writer created or deleted since the probe fails the picked operation, and the writer picks the other operation
  once, so the pick is made at most twice.
- **A host that switches over `AtomicWriteMode` keeps a default branch**, because the enum can grow.

## The precondition check

`AtomicWriteOptions.CheckPreconditionAsync` guards a stale view: a caller that read the file earlier supplies a check that
compares the destination with what it read, and the writer rejects the write when the check returns `false`.

```csharp
DateTime readStamp = File.GetLastWriteTimeUtc(path);

var options = new AtomicWriteOptions
{
    CheckPreconditionAsync = _ => Task.FromResult(File.GetLastWriteTimeUtc(path) == readStamp),
};

AtomicWriteResult result = await writer.WriteAsync(path, content, options);
```

- **The writer runs it once the content is staged**, before each retry of a publish that met a sharing violation,
  and before the second pick of `ReplaceOrCreate` after a change at the destination.
- **It runs without the context of the caller.** It runs on a pool thread, or on the calling thread when nothing
  before it yielded, and on a pool thread when it follows the delay of a retry. A check that reads an object that a
  thread owns, such as a view, marshals to that thread.
- **A `false` ends the write as `Rejected`** with the destination untouched by this writer, so the caller never
  overwrites a change it has not seen.
- **An `IOException` or an `UnauthorizedAccessException` from it ends the write as `Failed`**, also when it runs
  again before a retry.
- **It does not close the window between the last check and the publish.** The check detects a change that
  happened before it ran, and nothing coordinates two writers of one destination: the last publish wins. A host
  that writes one file from several processes holds its own lock around the write, or supplies a precondition
  that detects the change it must not overwrite. A `CreateNew` publish has no such window, because it leaves the look to the
  call that moves the file, as the default of `MoveFile` describes.

## A replace that leaves the destination free

The publish of an existing file is `File.Replace` with `.{guid}.bak` beside the staged file as its backup path.
On Windows the replace sets the old file aside under that name while it runs. When it then fails to move the staged
file onto the destination name, it reports `ERROR_UNABLE_TO_MOVE_REPLACEMENT_2`: the new content survives only in
the staged file, the old content waits at the backup path, and the destination path is free or held by another
writer. It reports `ERROR_UNABLE_TO_MOVE_REPLACEMENT` when it set nothing aside, and the writer treats a free
destination after either error the same way. Without a backup path, Windows names the set-aside file
itself, as `name~RF1234abcd.TMP`, and the writer could not find it again. A Unix-like system replaces with one
rename and sets nothing aside.

When the destination path is free, the writer moves the staged file onto it, ignoring the caller's token, because a
cancellation here would leave the destination missing. It runs the move again a bounded number of times while the
destination stays free, so a sharing violation, or an access denied from a name that a delete holds pending, can clear
in the meantime.

- **The move succeeds**, and the result is `Written`. The backup is removed.
- **The move finds the destination occupied.** Its error, `ERROR_ALREADY_EXISTS`, proves that another writer
  published a complete file meanwhile, and no probe of the name is needed, because a probe can land while a replace of
  that writer holds the name absent for a moment. The result is `PublishStateUnknown` with no `StagedFilePath`, the
  destination holds that writer's file, and the staged file and the backup are removed.
- **The move keeps failing and the destination is still free.** The writer moves the old file back from the backup
  path, so the destination is not left without a file. The result is `Failed`, its `Exception` is an
  `AggregateException` of the replace error and the move error, the destination holds the old content, and the staged
  file is removed.
- **Neither move succeeds.** The result is `PublishStateUnknown`, its `Exception` is an `AggregateException` of the
  replace error and both move errors, and its `StagedFilePath` names the staged file, which the writer keeps because
  it is the only copy of the new content. The old file stays beside it as `.{guid}.bak`. The caller moves the staged
  file into place or reads its content, or deletes both files when it can write the content again.

## The replacement is a new file

On Windows, the writer reads the access control list of the old file before it stages and creates the staged file with
it, the inherited entries made explicit, so the new content is never readable through an entry that the old list lacks,
even between the staging and the publish. The preservation is best effort: a list that cannot be read or applied
leaves the staged file with the entries of its folder, and the write goes on.

`File.Replace` then carries the attributes and the access control entries of the old file over. The writer passes
`ignoreMetadataErrors`, so a replace that cannot merge them still publishes the content, and the replacement can lack
some of the old attributes or entries. The alternative is a save that fails on every network share that cannot merge
them.

On a Unix-like system the writer reads the old file's permission bits before it stages and creates the staged file with
them, so the new content is never readable by more users than the old content was, even between the staging and the
publish. It applies the bits again after the publish, because the umask of the process can narrow a created file and the
set-user-ID, set-group-ID and sticky bits are not part of a creation mode. The preservation is best effort: a failure
to read or apply the bits does not turn a completed write into a failure, and a failure to apply them leaves the
published file with the narrowed bits of its creation. Ownership and extended attributes are not carried across.
A file created by `CreateNew` or by the create half of `ReplaceOrCreate` has no old file to copy from.

The publish replaces the directory entry, and the writer does not clear attributes first:

- **A symbolic link at the destination** is written through on every platform: the writer resolves it to the file it
  finally points at, stages beside that file and publishes onto it, so the link stays a link and the target holds the
  new content. A link whose target is absent is written through too, so the target is created when the mode allows it
  (`ReplaceExisting` fails as for a missing file), and a link loop ends the write as `Failed` with an `IOException`.
  `SymbolicLinkResolver.Resolve` is that resolution, so a read of the path names the same file. It returns the path
  itself for a non-link and the full path of the missing file for a dangling link, and it throws an `IOException` for
  a loop. It follows the last segment only and is no confinement test: a link in a folder on the way is not followed.
  `LocalPath.TryGetFinalPath` in `Nickelony.Toolkit.LocalPaths` follows every segment, and it returns `false` for a
  dangling link where the resolver returns the missing target.
- **A hard link to the destination** is broken: the publish gives the destination name a new file, so every other
  name of the old file keeps the old content.
- **A read-only destination** ends as `Failed` with an `UnauthorizedAccessException` on Windows, because
  `File.Replace` refuses it. On a Unix-like system the rename replaces it, and the restored permission bits keep the
  new file read-only.

## Sharing violations

A scanner or an indexer holds a file only briefly, so a publish that fails with a sharing or lock violation runs
again after a short delay, a bounded number of times, and then the failure ends the write as `Failed`. A
violation leaves both files under their own names, so nothing was published.

`SharingViolationRetry` exposes the same loop for any file operation:

```csharp
await SharingViolationRetry.RunAsync(() => File.Move(source, destination), cancellationToken);
```

- **`IsSharingViolation` is true for the sharing violation, the lock violation and a `File.Replace` that could not
  remove the replaced file.** The two replace failures that already moved or removed the replaced file are never
  retried, because the destination path is free by then.
- **Any other failure propagates at once**, and the failure of the last attempt propagates once the delays run
  out. The delays are a tuning default that a later version may change.
- **The token is observed during each delay and not before the first attempt.** A canceled token throws
  `OperationCanceledException`.
- **The overload with a precondition runs it after each delay and not before the first attempt.** It returns
  `null` when the operation ran, or the precondition's answer when it declined a further attempt, so a path that
  another writer changed during the delay is reported and not overwritten.

## Replacing a folder

A component folder that an update deletes and extracts in place is empty or half written when the update fails.
`AtomicFolderReplacer` swaps instead: the caller stages the complete new folder beside the destination, and the replacer
moves the old folder aside, moves the staged folder in, and deletes the old one. A move within a volume is a rename, so the
destination holds the old folder or the new one and never a mix.

```csharp
string staged = AtomicFolderReplacer.GetStagedFolderPath(engineFolder);
ZipFile.ExtractToDirectory(engineArchive, staged);

AtomicFolderReplaceResult result = await new AtomicFolderReplacer().ReplaceAsync(
    new AtomicFolderReplaceRequest { StagedFolderPath = staged, DestinationFolderPath = engineFolder },
    cancellationToken);
```

| `AtomicFolderReplaceOutcome` | The destination holds | The staged folder |
| --- | --- | --- |
| `Replaced` | the complete new content | is gone, moved to the destination |
| `Failed` | the old content, untouched | is where the caller left it |
| `Canceled` | the old content, untouched | is where the caller left it |
| `RolledBack` | the old content, put back | is where the caller left it |
| `RollbackFailed` | nothing; the old content waits at `BackupFolderPath` | is where the caller left it |

- **`GetStagedFolderPath` names a sibling of the destination.** A rename cannot cross a volume, so the staged
  folder is on the volume of the destination. Its name starts with a dot, which hides it on Linux and macOS but not
  on Windows.
- **A move that fails with a sharing violation or an access refusal runs again** after a short delay, a bounded number of
  times, as `SharingViolationRetry` does for a file. A process that works in the folder, or holds a file of it open, keeps the
  move failing, and the old folder stays; [`FileHolderLocator`](#who-holds-a-file) names the process.
- **The token is observed before the old folder is moved.** Once the old folder is aside, the replacer runs to its end,
  because a swap that stopped there would leave the destination missing.
- **A replaced folder can leave the old content behind.** `KeepBackup` keeps it at `BackupFolderPath` on purpose, and a
  backup that could not be deleted is reported there with its exception, while the outcome stays `Replaced`.

## Who holds a file

Windows refuses to move or delete a file that another process holds open without delete sharing, and a folder that a
process works in or holds a file in. The refusal names no process, so `FileHolderLocator.Find` asks Windows after the
fact, which a host does once a move or a delete failed:

```csharp
try
{
    Directory.Move(projectFolder, archiveFolder);
}
catch (IOException)
{
    foreach (FileHolder holder in FileHolderLocator.Find(projectFolder))
        statusLine.Show($"{holder.Name} (process {holder.ProcessId}) holds {projectFolder}");
}
```

- **The locator is Windows-only.** The answer is empty on every other platform, where a held file can be deleted, and
  wherever Windows does not say. It combines the processes that hold the path itself, which includes a folder that a
  process works in, with the Restart Manager's list for the files inside.
- **A folder is asked about its first 200 files.** The Restart Manager lists the holders of files and never of
  folders, and an answer for a few thousand files takes about a second, so `MaxFilesAsked` bounds the question.
- **A process of the caller is listed only when it holds a file in the path.** The probe that asks about the path
  holds it too, so that handle is left out.
- **The locator only reads.** It closes nothing and asks nobody to close; the host shows the names and the user decides.

## Substituting the file operations

`AtomicFilePrimitives` holds the four operations the writer probes, publishes and cleans up with: `FileExists`,
`ReplaceFile`, `MoveFile` and `DeleteFile`. Pass a record with one operation replaced to the `AtomicFileWriter`
constructor so a test makes a race or a half-completed publish deterministic:

```csharp
var primitives = AtomicFilePrimitives.Default with
{
    MoveFile = (staged, destination) => throw new IOException("Disk full."),
};

var writer = new AtomicFileWriter(primitives);
```

- **A substitute keeps the contract of its default.** `ReplaceFile` and `MoveFile` take the staged file and the
  destination, in that order, and `ReplaceFile` accepts the backup path after them. The default replace passes the
  backup path on Windows and ignores metadata merge errors. The default move never overwrites, not even a file that
  another program creates in the last moment, unless a Unix-like system has no call for that on the volume.
- **`FileExists` is what picks the replace or the move.** A substitute answers `false` for a path that names a
  folder, as `File.Exists` does.
- **A `null` operation throws `ArgumentNullException`.**
- **Staging, the link resolution, the folder check and the Unix mode use the real file system.** Only the four
  operations are substituted, so a substitute cannot fake a link.
- **Two instances are equal only when they hold the same delegates.**
