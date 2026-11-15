# Nickelony.CodeKit.Documents.Views

**UI-framework-neutral document-view coordination** for the `Nickelony.CodeKit.Documents` document store, with nullable
reference types.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Documents.Views.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Documents.Views)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It owns the document-view contract (`IDocumentView`), the editor view base that implements it
(`DocumentTextViewBase`) and the coordinator (`DocumentViewCoordinator`, in the `Coordination` namespace) that
synchronizes attached views with tracked documents.

It is the view slice of the document store, split out so a host that only needs the document store (a headless server,
a tool, a service) can adopt the [document store](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Documents/Nickelony.CodeKit.Documents/README.md)
without the view contracts. It depends on that package, on [Text](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Text/Nickelony.CodeKit.Text/README.md)
for the text primitives the snapshot content uses, and on the
[language-feature contracts](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures/README.md)
for the `WorkspaceEdit` that `WorkspaceEditApplier` applies and the `IDocumentSynchronizationTarget` that
`DocumentSynchronizer` mirrors documents to.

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

string scriptDirectory = Path.Combine(Path.GetTempPath(), "document-store", "scripts");
string scriptPath = Path.Combine(scriptDirectory, "main.lua");

// Create the destination directory first; the store stages every commit through a temporary file
// beside the target (https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreGuide.md#the-atomic-write).
Directory.CreateDirectory(scriptDirectory);

IDocumentFileSystem fileSystem = new LocalDocumentFileSystem();
await using var store = new DocumentStore(fileSystem);
await using var coordinator = new DocumentViewCoordinator(store, dispatcher);
// MyDocumentView is the host's editor view, shown below; MyEditor stands for the host's editor control, which
// has a Text, an IsReadOnly flag and a TextChanged event.
var editor = new MyEditor();
using var view = new MyDocumentView("main", editor, dispatcher);

DocumentViewCoordinatorOpenResult opened = await coordinator.OpenWithViewAsync(
    scriptPath,
    DocumentOpenOptions.Default,
    view);

if (opened.Outcome == DocumentViewCoordinatorOpenOutcome.Opened)
{
    DocumentSnapshot snapshot = opened.Snapshot!;
    DocumentViewCoordinatorDocumentResult<DocumentCommitResult> committed = await coordinator.CommitAsync(
        new DocumentCommitRequest(snapshot.Identity, snapshot.OnDiskStamp));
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

    // The constructor passes the view id, the dispatcher and the publish delay to the base.
    public MyDocumentView(string viewId, MyEditor editor, IUiDispatcher dispatcher)
        : base(viewId, dispatcher, publishDelay: TimeSpan.FromMilliseconds(300))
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
shows a complete editor view and its publish delay.

## Remarks

- **The coordinator owns no thread or message loop.** Every view member except the `ApplyRequested` subscription
  is dispatched through the dispatcher supplied to the constructor. The dispatcher must run the action before its
  returned task completes and let the action's exceptions propagate, but the task itself may complete
  asynchronously.
- **Every view call returns a task.** A view that completes inside the call, as `DocumentTextViewBase` does, keeps each
  coordinator step atomic; a view that completes later is awaited without blocking, and the
  [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md#views-that-complete-later)
  states what the coordinator keeps closed meanwhile.
- **A view in a window on another UI thread carries its own dispatcher.** A view that implements
  `IDocumentDispatcherView`, as `DocumentTextViewBase` does, gets its calls on that dispatcher, and the
  [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md#views-on-their-own-dispatcher)
  states what stays closed across dispatchers.
- **The dispatcher must serialize view access.** The dispatcher can be entered from arbitrary threads, concurrently, and again from inside a dispatched action, so a dispatcher whose views are not thread-safe or reentrancy-safe must serialize or queue the actions itself.
- **The document store owns the draft.** A view owns only the interactive buffer it renders and its relationship members (`DocumentKey`, `HasPendingEdits`, `HasConflict`), and it publishes edits by raising `ApplyRequested`.
- **Blocking is per operation.** The document-destroying operations and a host replacement report `Blocked` while a view holds state the operation would lose; the recovery operations ignore a prior synchronization failure so they can be retried; the identity-only operations never block on view state.
- **A file or directory delete closes and detaches the views it captured.**
  A view that implements `IDocumentDeleteLeaseView` gets a barrier around a delete or directory move,
  and closing a view must be idempotent.
- **Each document that a view shows has an undo history.** `DocumentHistoryTracker` keeps it under the URI of the document in an `UndoTracker`, follows the rename and the commit of the document, drops the typing entries when the last view closes, and puts text back through the store for an entry that no editor engine plays. The editor bindings ship the recorder that fills it; the [document views guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md#undo-and-redo-of-a-document) owns the rules.
- **One undo takes back a language-server edit across files.** A `WorkspaceEditApplier` whose options carry a
  `DocumentHistoryTracker` records the edit in the histories of the files it changed as one group, which joins the group
  of a command run. The undo refuses, and names the blocking file, while typing sits above the edit; renames, created
  files and deleted text files come back too.
- **Autosave and drafts are two collaborators.** `DocumentAutosaver` saves the files on a loss of focus, after an idle
  period and before a close, and never overwrites a file that changed on disk. `DocumentDraftSynchronizer` keeps the unsaved
  text in a folder the host names, so a crash loses no typing, and `DocumentDraftRestorer` offers it back as unsaved
  changes unless the file changed since.
- **Tabs and editor groups are state, not controls.** `EditorLayout` holds the groups, their tabs, the pinned tabs, the order
  each group showed its tabs in, how the groups split into any number of parts, and the floating areas that stand in
  windows of their own, and `EditorTabCloser` applies the close rules and asks the host before the last tab of an unsaved
  document goes. The host draws the strips and keeps the view of each tab in `EditorTab.Tag`, and stores the layout with
  `Capture` and `Restore`.
- **A language server gets one copy of a document however many views show it.** `DocumentSynchronizer`
  opens a document on its target when the first view attaches and closes it when the last view detaches, so the
  host never calls the provider's document members itself.

The [document views guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md)
owns implementing a view, the dispatcher, the result shape, the blocking policy, delete leases,
identity changes, reuse and closure, reading documents, applying a language-server edit, mirroring documents
to a language server, and the tabs and editor groups. The [document store
guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreGuide.md) owns the document
store itself.

## License

MIT © 2018-2026 Kewin Kupilas.
