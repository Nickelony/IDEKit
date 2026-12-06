# Nickelony.CodeKit.Documents

**The UI-framework-neutral document store and file-system coordination** built on `Nickelony.CodeKit.Text`,
`Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.FileWatching`,
`Nickelony.Toolkit.LocalPaths` and `Nickelony.Toolkit.TextFiles`, with nullable reference types.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Documents.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Documents)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package owns logical document content, its persistence state, and the file operations behind it; it contains no
view, editor, or UI types.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Documents --prerelease
```

```csharp
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

string documentFolder = Path.Combine(Path.GetTempPath(), "document-store", "documents");
string documentPath = Path.Combine(documentFolder, "notes.txt");

IDocumentFileSystem fileSystem = new LocalDocumentFileSystem();

// A save writes a temporary file next to the target before replacing it, so the destination
// folder must exist before the first write.
await fileSystem.CreateDirectoryAsync(documentFolder);

await using var store = new DocumentStore(fileSystem);

DocumentOpenResult opened = await store.OpenAsync(documentPath, DocumentOpenOptions.Default);

if (opened.Outcome is DocumentOpenOutcome.Opened or DocumentOpenOutcome.AlreadyOpen)
{
    DocumentSnapshot snapshot = opened.Snapshot!;
    DocumentSaveResult saved = await store.SaveAsync(
        new DocumentSaveRequest(snapshot.Identity, snapshot.OnDiskStamp));
}
```

The view-coordination quick start lives in the [views guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md).

## Remarks

- The change-set applier applies whole-content replacements to existing tracked documents and does not create,
  rename, or delete resources; those operations stay with the store.
- A target names its document through the store's `Identity`, and a result reports the document by that URI.
- A minor release can add a member to an outcome enum, so a host that switches over one keeps a default branch and
  treats a member it does not know as not done.
- `CreateUntitled` tracks a new document that has no file, such as `untitled:Untitled-1`. A save-as gives it a file
  and keeps its key, and until then the operations that need a file report `NotOnDisk`; the
  [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreGuide.md#untitled-documents) describes it.
- Use the `DocumentReplacementResult` factories so the outcome, failure, and changes members cannot
  contradict each other, and supply the store's `DocumentStoreOptions` to the factory so document-id de-duplication
  cannot drift.
- A cancellation of the applier's own token, reported by the replacement delegate too, ends the application with a
  canceled or partial result; an `OperationCanceledException` of another token propagates to the caller.
- `DocumentDraftStore` keeps the unsaved text of documents in a folder the host names, written atomically, so a crash
  loses no typing; the `Nickelony.CodeKit.Documents.Views` package records and restores the drafts.
- The file list of a quick open is the separate
  [`Nickelony.Toolkit.QuickPick.Files`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Files/README.md)
  package, so a host that only needs the store takes no quick-pick package.
- The [document store guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreGuide.md) owns
  the concurrency model, the path and stamp identity rules, the custom file system seam, and the
  change-set applier.

## License

MIT © 2018-2026 Kewin Kupilas.
