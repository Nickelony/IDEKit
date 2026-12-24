# Document store file systems

This page owns the `IDocumentFileSystem` seam for storage other than the local disk, and the file rules that
the [document store guide](DocumentStoreGuide.md) applies to each read and write.

## Custom file systems

`DocumentStore` is the one implementation of `IDocumentStore`. A host that needs other storage
implements `IDocumentFileSystem`, which the store calls for every disk operation.

`LocalDocumentFileSystem` is the `IDocumentFileSystem` for local disk paths; the store decodes and encodes the
bytes with the stateless `TextFileCodec`.

Hosts override individual members with `DocumentFileSystemDecorator`, which forwards every member to an
inner implementation. `LocalDocumentFileSystem` is the intended inner implementation; a decorator that
changes the forwarding guarantees changes them for the document store too.

Implementations need not run asynchronous work: synchronous I/O in a completed task is fine, and callers must
not assume off-thread completion. An implementation should await with `ConfigureAwait(false)`. A host can
block its thread on a store call, such as a synchronous open. A continuation that captured that thread's
context would then deadlock.

The store calls the members from several threads and for different paths at once, so an implementation, and an
override in a decorator, is thread-safe. A write, a move, a delete and a folder creation report an expected
failure through their result. A read has no failure result: `ReadAsync` and `CaptureStampAsync` throw an
`IOException` or an `UnauthorizedAccessException`, and the store classifies it by the rule of
`DocumentOperationFailure.FromException`: `AccessDenied` for a permission failure, `InvalidEncoding` for a
decode failure, and `LoadFailed` for an open or `ReadFailed` for a reload or a conflict resolution for anything
else. A member that `IDocumentFileSystem` gains after 1.0 comes with a default implementation, which
`DocumentFileSystemDecorator` forwards, so an implementation keeps compiling.

`ReadAsync` answers with a `FileReadResult`: `FromContent` for text the file system decoded, `FromBytes` for bytes
the store decodes, `Missing` for an absent file and `Directory` for a folder. `WriteAsync` answers with a
`FileWriteResult` whose `FileWriteOutcome` says how the write ended. The types are public because they are the
signature types of the seam, which a host that implements or decorates `IDocumentFileSystem` returns.

### The atomic write

`WriteAsync` owns the atomic write: it stages the bytes in a temporary file beside the destination,
re-validates against `expectedStamp`, publishes the temporary file, and removes it on every path. It is one
member on purpose, because splitting those steps across members would move their ordering guarantees onto each
caller. The default staging name is `.{guid}.tmp`, and an implementation that differs must document its
pattern. The default implementation rejects a stale destination with a metadata pre-probe before it stages
anything.

The default implementation stages, flushes and publishes through `AtomicFileWriter` of
`Nickelony.Toolkit.AtomicFiles`, which an application with no document store takes alone, and it adds the
check against `expectedStamp` around that write. The write publishes a new file, so on Windows the replace of
an existing file keeps its attributes and access control entries when the file system can merge them, and
otherwise saves the content without them, as [the atomic files
guide](AtomicFilesGuide.md#the-replacement-is-a-new-file) describes.

On a Unix-like system the write restores the old file mode, such as the executable bit, best-effort; ownership
and extended attributes are not preserved. A write goes through a symlink at the destination to its target and
keeps the link, and a move carries the link itself. The stamp of a link describes the file behind it, because
a stamp records the bytes a read returns.

- A write whose destination appears after a missing-stamp check, or whose destination is removed between the
  check and the publish, reports `ExternalFileConflict`.
- A folder where a missing file was expected reports `DestinationExists`.
- A write of a not-yet-existing file into a folder that does not exist reports `WriteFailed` with the `WriteFailed`
  failure code, because the library never creates folders; a host creates the folder before a save or a
  save-as.
- A token canceled before the destination is touched reports `Canceled`.
- A throw after the publish starts reports what the re-captured destination shows: `WriteFailed` with the `WriteFailed`
  failure code when it still holds the expected stamp, `Replaced` when it holds the new content, and
  `ReplacementStateUnknown` for any other state, including a destination that cannot be captured.
- A publish that another process keeps locked through every [retry](#sharing-and-lock-violations) reports
  `WriteFailed` with the `WriteFailed` failure code, because nothing was published.
- A replace that removed the destination but could not move the temporary file into place is completed by
  moving that file onto the free destination.
- When that move fails too, a backup restores the old file and the write reports `WriteFailed` with the `WriteFailed` failure code.
  Without a restorable backup, the result is `ReplacementStateUnknown`, and the temporary file, which then
  holds the only copy of the new content, is kept and named in the failure.

Nothing sweeps leftovers. A process crash during a write, or a process that holds the temporary file open past
the cleanup's retries, leaves the `.{guid}.tmp` file beside the destination. A crash during a replace can
leave the replaced file at `.{guid}.bak`, and a crash or a failed rollback during a case-only move leaves the
file at `<sourcePath>.{guid}.rename`. A host that needs a clean tree removes these files itself.

The write flushes the staged bytes to the device before it publishes them, but it does not fsync the directory
that the publishing replace or move changes. A power loss shortly after a reported write can therefore leave the
previous content at the destination, with the temporary file beside it.

### Stamp cost and consistency

Stamp capture reads and hashes the whole file (SHA-256), so large files and network shares pay that cost
whenever a reload, a conflict resolution, a rename, a save-as, a delete, or a folder operation captures a
stamp. A write compares the length and last-write time of the destination before it stages, and it reads the
file only when they differ, so a write does not detect a rewrite that keeps both. A clean no-op save skips
that check because no write occurs.

A host that needs cheaper stamps keeps one stamp computation across every stamp-producing member, because
the store compares stamps across those sources: overriding a single member mixes stamp vocabularies and
turns cross-source comparisons into spurious external conflicts.

The store compares `FileStamp` values for equality and reads the existence and folder flags. The full-content hash is
deliberately not replaced by an mtime-plus-size fast path, because the hash is what detects a rewrite that keeps the
previous last-write time, such as on a coarse timestamp or a network share.

### Another program that writes at the same time

A stamp that is read after a write or a move can be that of another program, so the store takes one as the baseline
of a document only when it belongs to the content that the store wrote or moved:

- A write reports the stamp of the bytes it staged, with the time of the staged file. A write result without a stamp makes
  the store read the file back, and a file that holds something else by then ends the write as `ReplacementStateUnknown`.
- A move keeps the stamp of the document when the destination holds another content. The document moves, and its
  next save reports `ExternalFileConflict` instead of replacing the newer text.
- A read takes the last-write time from the open file before its first byte.

A file system that a host implements follows the same rule for the stamps that its results report.

No program can join the last look at a file and the system call that changes it. A write of another program between the two
is lost, and so is one that keeps both the length and the last-write time of the file. A write and a delete keep the gap small:
the last look compares the length and the last-write time and nothing runs between it and the call. The delete of a folder looks at the
files of the tracked documents only, and it takes with it whatever else the folder holds.

### Case-only moves

The store passes the `IdentityPolicy` of its `DocumentStoreOptions` to each `MoveAsync` and
`MoveDirectoryAsync` of the file system. A move on a case-insensitive volume routes a case-only move through
an intermediate path, because the destination resolves to the source file. A move on a case-sensitive volume
treats the spellings as distinct paths. A file system that decorates another passes the policy on to it.

### Sharing and lock violations

On Windows, a scanner or an indexer that opens a file briefly makes a replace, a move or a delete fail with a
sharing or lock violation, which leaves every file under its own name. `LocalDocumentFileSystem` runs such an
operation again a bounded number of times after short delays:

- The write's publish, `MoveAsync`, `MoveDirectoryAsync` and `DeleteAsync` check their precondition again
  before each retry, so a path that changed in between reports `ExternalFileConflict` or `DestinationExists`
  instead of being overwritten.
- The steps of a case-only move after the first one, and the removal of the temporary file, retry in place
  without observing the token, because a cancellation there would leave a file under its temporary name.
- `DeleteDirectoryAsync` is not retried, because a recursive delete that fails midway has already removed part
  of the tree.
- An access-denied failure is not retried, because it also means a real permission failure, which a retry
  would only delay.

### Encoding

A document records the `TextEncoding` it was read with in its `TextFileFormat`, and a save writes that
encoding. `TextEncoding`, the codec, `TextFileFormat` and the line-terminator types belong to the
[`Nickelony.Toolkit.TextFiles`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.TextFiles/README.md)
package, which an application with no document store takes alone. A `TextEncoding` is a value keyed by code
page. The presets, such as `TextEncoding.Utf8`, need no factory. `TextEncoding.FromCodePage(932)` makes any
other, and `FromCodePage(65001)` equals `TextEncoding.Utf8`. `FromCodePage` rejects UTF-32 and UTF-7.

A host that wants the encoding, the line ending, the indentation and the final newline that a project asks for
reads them with `EditorConfigReader.Read` of the
[`Nickelony.Toolkit.EditorConfig`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.EditorConfig/README.md)
package, which brings `Nickelony.Toolkit.TextFiles`. It returns an `EditorConfigSettings` with
`IndentStyle`, `EndOfLine` (a `LineTerminator`) and `Charset` (a `CharsetKind`) properties, and it leaves
a setting `null` where no `.editorconfig` file sets it.

The store applies none of them: a host maps them onto `DocumentOpenOptions` itself, and a host with an editor
applies the final newline, the trailing whitespace, and the line ending to the text before a save, in the save
pass that the [editor usage editing guide](EditorUsageEditingGuide.md#save-pass) describes.

The stateless `TextFileCodec` decodes and encodes strictly. An invalid sequence fails a decode, and a
character the encoding cannot represent fails a save, both with the `InvalidEncoding` failure code. A Windows
single-byte code page also refuses the bytes and characters it leaves undefined, which the runtime would otherwise
pass through as a control or private-use character; the remarks of `TextEncoding` state the rule and the set. The
DOS, Mac and multi-byte code pages keep the runtime's own strictness.

A file without a byte-order mark can be in any encoding, so the open options list the no-BOM encodings:

1. A UTF-8 or UTF-16 byte-order mark decides the encoding whatever the candidates are, and a UTF-32 mark fails
   the decode.
2. Otherwise, the first of `DocumentOpenOptions.NoBomEncodings` that decodes the bytes strictly wins, and the
   document records it. The default list holds UTF-8 alone.
3. When no candidate decodes the bytes, the open or reload fails with the `InvalidEncoding` failure code, and
   nothing is tracked or changed.

```csharp
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // once, during startup

DocumentOpenOptions options = DocumentOpenOptions.Default with
{
    NoBomEncodings = [TextEncoding.Utf8, TextEncoding.FromCodePage(1250)],
};
```

A host that opens every file the same way sets the options once on the store. An open without options of its own
uses `DocumentStoreOptions.OpenDefaults`, and an open that passes `DocumentOpenOptions` replaces those defaults as a
whole:

```csharp
var storeOptions = new DocumentStoreOptions { OpenDefaults = options };

await using var store = new DocumentStore(new LocalDocumentFileSystem(), storeOptions);

DocumentOpenResult opened = await store.OpenAsync(path); // decodes with the candidates above
```

List only the encodings the host's files use, because every candidate after UTF-8 also claims files that are
really in another code page. A single-byte code page accepts nearly every byte sequence, so it ends the search
unless the bytes hold a byte that it leaves undefined, in which case a candidate after it runs. A multi-byte
code page such as Shift-JIS accepts many sequences that are Windows-1250 text. With `[Utf8, <code page>]`, a
UTF-8 file with one bad byte opens entirely in the code page, and a save writes it back in that code page.

A host that picks the candidates per file sets `DocumentOpenOptions.SelectNoBomEncodings`. The function receives a
`DocumentEncodingContext` with the `DocumentUri` of the file and the bytes the open has already read, so the choice
costs no second read and can depend on the path as well as on the content:

```csharp
DocumentOpenOptions options = DocumentOpenOptions.Default with
{
    // The candidates for every file that the function leaves alone, and for a later open of a file that the store wrote
    // in Windows-1252, which the function returns null for once the file holds a character outside ASCII.
    NoBomEncodings = [TextEncoding.Utf8, TextEncoding.Windows1252],

    // Open an ASCII-only game script as Windows-1252, so a character typed later saves in that code page.
    // A Lua file and a file with other content keep the default candidates.
    SelectNoBomEncodings = context =>
        context.DocumentUri.LocalPath?.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) != true
        && Ascii.IsValid(context.Bytes.Span)
            ? [TextEncoding.Windows1252]
            : null,
};
```

- **A returned list replaces `NoBomEncodings` for that read.** `null` keeps `NoBomEncodings`, and a list that is empty
  or names an encoding twice fails the operation.
- **The function sees every existing file.** A byte-order mark still decides the encoding whatever the list is, so
  the host leaves a file with a mark and a file of non-ASCII UTF-8 text alone by returning `null` for it, as the
  example does for both.
- **A missing path and a read that returns decoded content never call it.** There are no bytes to look at, so
  `NewFileFormat` decides the first and the file system decided the second.
- **The document keeps the function.** A reload that names no encoding and a conflict resolution that adopts the disk
  call it again with the bytes they read, so a file that another program rewrites as UTF-8 decodes as UTF-8 even
  though a single-byte code page first in the list would accept nearly every byte sequence. A reload that does not
  read the file, such as `Unchanged`, does not call it. Those reads also accept the no-BOM encoding that the
  document last decoded or wrote, after the other candidates, so a file that the store saved in the encoding the
  function chose reads back even when the function returns `null` for its new bytes.
- **The list names every encoding the function can return.** The read-back above lasts while the document is open.
  After the document is closed, a later open of the file calls the function with the bytes the store wrote, and a
  function that returns `null` for them leaves `NoBomEncodings`, so an open that finds a character outside the other
  candidates fails with `InvalidEncoding`. The same holds for the opens that the draft restorer, the workspace edit
  applier and the history tracker make with the options of a session. The example therefore lists Windows-1252
  in `NoBomEncodings`, and a host lists each encoding its function can return for a file that the store reopens.
- **A reload with an encoding and a save in another encoding end its use.** The encoding of that reload or save
  becomes the document's only candidate, as the paragraphs below say, and a later read does not call the function.
- **A function that throws fails the operation.** The failure code is the one the operation reports for a failed
  read, `LoadFailed` for an open and `ReadFailed` for a reload or a conflict resolution, and never `AccessDenied` or
  `InvalidEncoding`, because those describe the file and not the function. An `OperationCanceledException` is no
  failure: the open, the reload or the conflict resolution reports `Canceled`.
- **The function runs outside the store lock and must not call the store.** Reads of different documents call it at
  the same time, so it must be safe to call from several threads, which a plain `Dictionary` cache is not.

A recorded format is the format the store reads back with. A save or a save-as that persists a no-BOM
encoding other than the one the document last decoded or saved with makes that encoding the document's only
candidate, so an external rewrite of the file in the same encoding decodes with it.

A save in the encoding the document decoded with leaves the
candidates as they are, and so does the first write of a document opened from a missing path in the encoding of
`NewFileFormat`, so that encoding should be one of the candidates. A plain reload of a file whose stamp the store already tracks, such
as the host's own save, reports `Unchanged` without decoding.

A host reopens a document with another encoding through the reload request, which decodes the file's bytes
with that encoding instead of the candidates:

```csharp
var request = new DocumentReloadRequest(snapshot.Identity, TextEncoding.FromCodePage(1250));
DocumentReloadResult result = await store.ReloadAsync(request, cancellationToken);
```

- A reload with an encoding re-reads the file even when it did not change, and reports `Unchanged` only when
  the text and format it decodes match the document's.
- A byte-order mark still decides the encoding, and a reopen never overrides one: a Windows-1252 file that
  starts with the bytes of a UTF-8 mark cannot be reopened as Windows-1252.
- When the requested encoding decoded the bytes without a mark, it becomes the document's only candidate, so a
  later reload without an encoding, such as a file watcher's, decodes with it first.
- A reload that a mark decided leaves the candidates as they were, and another reload with an encoding
  replaces the choice.
- A document with unsaved changes is never re-read, because adopting the disk would discard them. Its reload
  with an encoding reports `UnsavedChanges` even when the file did not change, so the host saves or discards
  first. A reload without an encoding keeps the usual outcomes.
- The file system must return the file's bytes. A read that returns decoded content fails the reload with
  `ReadFailed` and the `EncodingNotApplicable` failure code, and changes nothing, so a custom file system that
  decodes inside its read cannot reopen a document with another encoding.

When the chosen encoding cannot decode a later version of the file, the reload reports `ReadFailed` with the
`InvalidEncoding` failure code, and the document keeps its text. It does not fall back to the candidates of
the open, because those would show the file in an encoding the user did not choose, and a save would write
that text back over the file. The host reopens with another encoding instead.

A host saves a document in another encoding by replacing its format and saving, because a save writes the
encoding that the document records:

```csharp
TextFileFormat format = snapshot.FileFormat with { Encoding = TextEncoding.Utf16LittleEndian, HasBom = true };

DocumentSnapshot changed = store.Replace(new(snapshot.Identity, snapshot.Content, format)).Snapshot!;
var saved = await store.SaveAsync(new(changed.Identity, changed.OnDiskStamp), cancellationToken);
```

- The replacement marks the document dirty, because the format is part of the logical state, and `Discard`
  restores the format of the file.
- A byte-order mark exists only for UTF-8 and UTF-16, so `HasBom` is `false` for any other encoding.
- A character the encoding cannot represent fails the save with `WriteFailed` and the `InvalidEncoding`
  failure code. The file stays as it was and the document keeps the new format as an unsaved change, so the
  host replaces the previous format back or discards.
- A host with views publishes their pending edits first, as the [document views lifecycle
  guide](DocumentViewsLifecycleGuide.md#changing-the-encoding-of-a-document-with-views) shows.

`TextFileFormat.EncodingDisplayName` names a format for a status bar: "UTF-8", "UTF-8 with BOM", "UTF-16 LE" and
"UTF-16 BE" with or without the byte-order mark, "Windows-1250" to "Windows-1258" and "Windows-874" for the
Windows single-byte code pages, and the runtime's name for any other encoding, such as "Japanese (Shift-JIS)".

The library never registers the code-page provider, because that is a process-wide side effect: the host calls
`Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` once during startup. `FromCodePage` throws
`EncodingUnavailableException`, a `NotSupportedException` that names the provider, when the process cannot
resolve the encoding. An open, a reload, a conflict resolution or a save that needs an encoding the process
has not resolved reports the `EncodingUnavailable` failure code and changes nothing.
`TextEncoding.Windows1252` is such an encoding before the host registers the provider, and registering
recovers, because nothing is cached for the failure. A direct call of `TextFileCodec.Decode` or `Encode`
throws `EncodingUnavailableException`, a `NotSupportedException`, instead.

### Line terminators

`TextFileFormat.LineTerminatorStyle` records the style that the store found in the decoded text on read: `Lf`, `CrLf`,
`Cr`, `Mixed` for a text with more than one, and `None` for a text without a line terminator. The store never
recomputes it and the codec never detects or applies it, so a host that changes the terminators replaces the
content and the style together:

```csharp
string converted = LineTerminatorNormalizer.NormalizeToLineFeeds(snapshot.Content);
var format = snapshot.FileFormat with { LineTerminatorStyle = LineTerminatorStyle.Lf };

store.Replace(new(snapshot.Identity, converted, format));
```

- A save writes the content as it is, so the next save writes the terminators of the content.
- The replacement marks the document dirty, whether the content or only the style differs from the file, and
  `Discard` restores both. A replacement with the content and the style the document already has changes
  nothing.
- A view publishes the style of the text it holds, so a host with an editor converts the editor text and calls
  nothing else; the [document views guide](DocumentViewsGuide.md#an-editor-view) describes the publication.
- `GetDisplayName` of `LineTerminatorStyle` names a style for a status bar: "LF", "CRLF", "CR" and "Mixed". Of
  `None`, it names the platform's terminator, which the editors insert for a new line.

### A trash decorator

```csharp
sealed class TrashFileSystem(IDocumentFileSystem inner) : DocumentFileSystemDecorator(inner)
{
    public ConcurrentQueue<string> TrashedPaths { get; } = new();

    public override async Task<FileDeleteResult> DeleteAsync(
        string path,
        FileStamp expectedStamp,
        CancellationToken cancellationToken = default
    )
    {
        FileStamp actual = await Inner.CaptureStampAsync(path, cancellationToken).ConfigureAwait(false);

        if (actual != expectedStamp)
            return new FileDeleteResult(FileDeleteOutcome.ExternalFileConflict, actual);

        TrashedPaths.Enqueue(path); // a host moves the file to its trash or recycle bin here

        return new FileDeleteResult(FileDeleteOutcome.Deleted);
    }
}
```

> [!WARNING]
> An override must still validate `expectedStamp` before it touches the file, or the trash move loses the
> store's conflict guarantee.

`DeleteDirectoryAsync` follows the same deletion policy and forwards to the inner file system until the
decorator overrides it as well.
