# Nickelony.CodeKit.Documents.Views

**UI-framework-neutral document-view coordination** for the `Nickelony.CodeKit.Documents` document store, with nullable
reference types.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Documents.Views.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Documents.Views)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It owns the document-view contract (`IDocumentView`), the editor view base that implements it
(`DocumentTextViewBase`) and the coordinator (`DocumentViewCoordinator`) that synchronizes attached views with tracked
documents.

It is the view slice of the document store, so a host that needs only the store, such as a headless server, a tool or a
service, adopts the [document store](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Documents/Nickelony.CodeKit.Documents/README.md)
without the view contracts. It depends on that package, on [Text](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Text/Nickelony.CodeKit.Text/README.md)
for the text primitives, and on the
[language-feature contracts](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures/README.md)
for the `WorkspaceEdit` and the `IDocumentSynchronizationTarget` that the views use.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Documents.Views --prerelease
```

```csharp
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views;
using Nickelony.CodeKit.Documents.Views.Coordination;

// Supplied by the host: the dispatcher of the thread that owns the views, such as the UiDispatcher.FromCurrent()
// of Nickelony.Toolkit.AsyncCoordination.Wpf or Nickelony.Toolkit.AsyncCoordination.Avalonia.
IUiDispatcher dispatcher = hostDispatcher;

string scriptFolder = Path.Combine(Path.GetTempPath(), "document-store", "scripts");
string scriptPath = Path.Combine(scriptFolder, "main.lua");

// Create the destination folder first; the store stages every save through a temporary file
// beside the target (https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreFileSystemGuide.md#the-atomic-write).
Directory.CreateDirectory(scriptFolder);

IDocumentFileSystem fileSystem = new LocalDocumentFileSystem();
await using var store = new DocumentStore(fileSystem);
await using var coordinator = new DocumentViewCoordinator(store, dispatcher);
// MyDocumentView is the host's editor view, shown below; MyEditor stands for the host's editor control, which
// has a Text, an IsReadOnly flag and a TextChanged event.
var editor = new MyEditor();
using var view = new MyDocumentView("main", editor, dispatcher);

DocumentViewCoordinatorOpenResult opened = await coordinator.OpenWithViewAsync(
    scriptPath,
    view,
    DocumentOpenOptions.Default);

if (opened is { Succeeded: true, Snapshot: { } snapshot })
{
    DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saved = await coordinator.SaveAsync(
        new DocumentSaveRequest(snapshot.Identity, snapshot.OnDiskStamp));
}
```

A host derives its editor view from `DocumentTextViewBase`, calls `HandleTextChanged` on each change of
the editor text, and implements its abstract members:

```csharp
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.CodeKit.Documents.Views;

public sealed class MyDocumentView : DocumentTextViewBase
{
    private readonly MyEditor _editor;

    // The constructor passes the view id, the dispatcher and the publish debounce delay to the base; a
    // DocumentTextViewOptions takes the delay and the conflict policy together.
    public MyDocumentView(string viewId, MyEditor editor, IUiDispatcher dispatcher)
        : base(viewId, dispatcher, publishDebounceDelay: TimeSpan.FromMilliseconds(300))
    {
        _editor = editor;
        _editor.TextChanged += (_, _) => HandleTextChanged();
    }

    protected override bool IsReadOnly
    {
        get => _editor.IsReadOnly;
        set => _editor.IsReadOnly = value;
    }

    protected override string ReadText() => _editor.Text;

    // Replace only the changed middle, so the caret and the scroll position stay.
    protected override void ReplaceText(string text) => _editor.ReplaceText(text);
}
```

The [document views guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md#an-editor-view)
shows a complete editor view and its publish debounce delay.

## Remarks

- **The coordinator owns no thread.** Every view member except the `ApplyRequested` subscription runs on the dispatcher
  that the constructor receives, unless the view implements `IDocumentDispatcherView`, which gets its calls on a
  dispatcher of its own. The
  [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md#dispatcher)
  states what the constructor's dispatcher must do.
- **The dispatcher must serialize view access.** The dispatcher can be entered from arbitrary threads, and again from
  inside a dispatched action, so a dispatcher whose views are not thread-safe or reentrancy-safe must queue the
  actions itself.
- **A view call returns a task.** A view that completes inside the call keeps each coordinator step atomic. A view that
  completes later is awaited without blocking, and the
  [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsLifecycleGuide.md#views-that-complete-later)
  states what stays closed meanwhile.
- **Blocking is per operation.** An operation that destroys a document, and a host replacement, report `Blocked`
  while a view holds state that the operation would lose. A recovery operation ignores an earlier synchronization
  failure so it can be retried, and an identity-only operation never blocks on view state.
- **A view that implements `IDocumentDeleteLeaseView` gets a barrier** around a file delete or a folder move. A file
  or folder delete closes and detaches the views it captured, so closing a view must be idempotent.
- **The package ships more collaborators.** Each has a page that owns it:
  [undo history, review and autosave with
  drafts](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsHistoryGuide.md),
  and [mirroring documents to a language
  server](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsEditsGuide.md#mirroring-documents-to-a-language-server).
- **The tabs and editor groups are a package of their own.** `Nickelony.Toolkit.EditorGroups` holds the
  [layout](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorGroupsGuide.md) and names no document
  store. A host passes `IsDocumentDirty` of a coordinator to its `EditorTabCloser`.

The [document views guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md)
owns implementing a view, the dispatcher, the blocking policy, delete leases and identity changes. The [view
lifecycle and concurrency guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsLifecycleGuide.md#reuse-and-closure)
owns reuse and closure. The [document store guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreGuide.md)
owns the document store itself.

## License

MIT © 2018-2026 Kewin Kupilas.
