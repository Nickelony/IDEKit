# Symbol and text pickers

This page of the [quick pick guide](QuickPickGuide.md) owns the modes that list the symbols of the file and of
the workspace, and the texts that every library mode shows; the guide owns the controller, the mode contract
and the popup.

## Symbols

`DocumentSymbolQuickPickProvider` and `WorkspaceSymbolQuickPickProvider` in
`Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols` and `...WorkspaceSymbols` list the symbols
that `IDocumentSymbolProvider` and `IWorkspaceSymbolProvider` return. The mode `@` lists the symbols of the
active document, `@:` lists them grouped by kind, and `#` searches the symbols of the workspace. Register them
beside the other modes, and the `?` mode lists them too:

```csharp
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.WorkspaceSymbols;

SymbolDocumentDescriptor? DescribeActiveDocument() =>
    activeTab?.Outline is { } outline
        ? new SymbolDocumentDescriptor(outline, activeTab.Path, activeTab.Editor.Text, activeTab.CodeEditor)
        : null;

var controller = new QuickPickController(
    [
        // The modes of the previous sections, then:
        new QuickPickMode(new DocumentSymbolQuickPickProvider(DescribeActiveDocument, reportFault: LogFailure)),
        new QuickPickMode(new DocumentSymbolQuickPickProvider(DescribeActiveDocument, DocumentSymbolQuickPickOptions.Default with { GroupByKind = true }, LogFailure)),
        new QuickPickMode(
            new WorkspaceSymbolQuickPickProvider(
                () => runningServers,
                (symbol, cancellationToken) => OpenAtAsync(symbol.Location.DocumentUri.LocalPath!, symbol.Location.Range?.Start),
                store.Options.IdentityPolicy,
                new WorkspaceSymbolQuickPickOptions { RootFolderPaths = [rootFolder] },
                LogFailure)),
    ],
    recentStore);
```

The host opens `@` with Ctrl+Shift+O and `#` with Ctrl+T by calling `controller.Open("@")` and
`controller.Open("#")`. The samples wire all of this in
[`SampleQuickPick`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/QuickPick/SampleQuickPick.cs).
Every hook above runs on the dispatcher thread, so it may touch the UI. The one exception is the `reportFault`
callback of the files mode, which runs on the thread that met the failure, so it touches no UI.

### Symbols of the file

- **A row** shows the name of the symbol, the name of the symbol that contains it as the description, and the
  kind as the icon key. The mode flattens the outline of `SymbolDocumentDescriptor.Provider` in document
  order, and a symbol without a range is listed dimmed, because nothing can reveal it.
- **The mode starts on the innermost symbol** whose range holds the caret of the document, as VS Code does,
  through `InitialActiveKey`. A caret outside every symbol starts on the first row, and the preview of that
  row moves the caret like any other.
- **The mode filters and ranks the rows itself, as VS Code does.**
  - The first word of the query must match the name and the words after it must match the container, so
    `one alp` finds the member `One` of `Alpha`, and `alp` finds `Alpha` and none of its members.
  - A name that holds the whole query needs no container.
  - The best score comes first, and equal scores keep document order.
- **The icon key of a kind** comes from `ToIconKey` of `DocumentSymbolKindExtensions`, which spells the
  codicon name that VS Code uses for the kind, such as `symbol-method`. A host maps the keys it draws through
  `ResolveIcon`. `Generic` and every custom kind share `symbol-misc`, and `Section` has `symbol-section`,
  which VS Code does not define.
- **`@` lists the symbols under one separator** that counts them, such as `symbols (12)`.
- **`@:` lists one separator per kind**, such as `methods (3)`, ordered alphabetically by the text of the
  separator, as VS Code orders them. A custom kind has no plural name, so its separator shows its identifier.
- **`DocumentSymbolQuickPickOptions.GetGroupLabel` and `SymbolsLabel` set the texts**, so a host localizes them
  or hides a separator with `null`.
- **The preview selects the active symbol by its name** in the editor and scrolls it into view while the user
  moves through the list. It selects the name and not the whole symbol, because the end of a long symbol would
  scroll its start out of view.
- **Esc and a change of mode** put the caret, the selection and the scroll position back. Enter keeps the
  selection.
- **The outline is requested once** for the same provider, document URI and text, and every query of a stay in
  the mode waits for that one request, so typing sends no further one. A query that a newer one supersedes
  stops waiting and leaves the request running.
- **The request ends with the stay.** The mode cancels and releases it when the session ends or the typed text
  switches to another mode (`IQuickPickProvider.OnDeactivated`).
- **An answer without a symbol or with a failure is not kept**, because the provider cannot tell a document
  without symbols from a failed request, so the next query asks again, and the failure reaches `reportFault`
  once on the dispatcher thread.
- **`getDocument` runs on the dispatcher thread** each time the mode lists. It returns `null` for a document
  without an outline, and the mode then lists one dimmed hint. The descriptor carries the provider of that
  document, its identifier and text, and the `CodeEditor` of its editor.

### Symbols of the workspace

- **The first word of the typed text** goes to every provider that `getProviders` returns, and the controller
  ranks the symbols that come back by that word, without hiding one, because the server filters.
- **The words after the first one** must match the container or the path of the document, as in `util core`.
- **A blank query** sends nothing and lists nothing, because a server may answer it with every symbol of its
  workspace, as LuaLS does.
- **The mode waits after typing** before it asks, as VS Code does, because each query costs a request per
  server; the
  [`QueryDebounceDelay`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Controllers/WorkspaceSymbols/WorkspaceSymbolQuickPickOptions.cs)
  option states the delay.
- **The mode asks all providers at once**, and lists their symbols in the order of `getProviders`, each
  provider's symbols in the order it gave them.
- **A symbol that two providers list alike**, or that one server lists twice, as LuaLS does for a global
  function, is listed once: the same document, kind, container, name and start. The first provider keeps it.
- **`getProviders` runs on the dispatcher thread** each time the mode lists, so a host whose language servers
  start and stop answers with the providers that exist now.
- **A stopped server** is started for the search by a provider of the language-server framework, which answers
  once the server has initialized, bounded by the request timeout of the provider. The first search after a
  start can therefore list nothing, and the next keystroke asks again.
- **A loading server** keeps a search pending. A provider that also implements `IWorkspaceSymbolReadiness`, as
  the language-server provider does while the server reports work-done progress, tells the mode that it is
  loading. A search that finds nothing then stays pending, which shows as the busy state, until the load ends,
  and asks again without another keystroke.
- **The
  [`LoadTimeout`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Controllers/WorkspaceSymbols/WorkspaceSymbolQuickPickOptions.cs)
  option bounds the wait.** A provider without the interface is asked once.
- **A streaming server** reports the symbols that arrive before it answers. A provider that also implements
  `IWorkspaceSymbolStreamingProvider`, as the language-server provider does, reports them, and the mode lists
  them through `QuickPickRequest.ReportInterimItems`, without a duplicate and in arrival order. The answer
  replaces the list.
- **The
  [`InterimInterval`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Controllers/WorkspaceSymbols/WorkspaceSymbolQuickPickOptions.cs)
  option sets how often the mode lists the newest state.** A server may report one symbol at a time, so the
  mode lists the newest state once for each interval, and zero lists each report. A provider that does not
  stream lists in its answer only.
- **A provider that throws** costs its own symbols. After all providers answered, the failures of the listing
  reach `reportFault` one after another, in the order of the providers, on the dispatcher thread. A search
  that waits for a load and asks again reports the failures of both asks, those of the first ask first.
- **Every request carries the token of the query**, so a newer query cancels the requests of the older one.
- **A row** shows the name of the symbol, and as the description the name of the symbol that contains it and
  the path of its document below its workspace root, joined by `ContainerSeparator`, and the kind as the icon
  key.
- **A deprecated symbol** lists an item whose `IsDeprecated` flag is set, and both popups draw its label
  struck through. The language-server provider advertises the deprecated tag, and reads it, or the
  `deprecated` flag of an older server, into `WorkspaceSymbol.IsDeprecated`.
- **`WorkspaceSymbolQuickPickOptions.RootFolderPaths` names the roots**, and a document outside them shows its own
  path.
- **The `DocumentIdentityPolicy` that the provider takes decides which results name one document**, and which
  roots hold a document. A host gives it the policy of its language-server provider and store, so a
  case-sensitive volume keeps two results that differ only by case apart.
- **Accepting a row** passes the symbol to `openSymbolAsync` on the dispatcher thread.
- **A symbol without a range** goes through the `IWorkspaceSymbolResolver` of the provider that listed it
  first, when that provider implements the contract.
- **A symbol that has a range** is never resolved, and a resolution that fails opens the symbol as it was.

### Texts

Every text that a library mode shows is an option of its `...QuickPickOptions` type with its default stated on
the member, so a host localizes it. Each of those types carries the `Name` and `Placeholder` of its mode, and
all but `GoToLineQuickPickOptions` carry an `EmptyText`, because the go to line mode always lists a row. Each
type also carries the hints, the separators and the joiners that it documents, such as the
`ContainerSeparator` of
[`WorkspaceSymbolQuickPickOptions`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Controllers/WorkspaceSymbols/WorkspaceSymbolQuickPickOptions.cs).

The list of modes takes its name, its hint and its empty row from `QuickPickControllerOptions.HelpModeName`,
`HelpModePlaceholder` and `HelpModeEmptyText`. A text with a numbered placeholder such as `{0}` is a composite
format string, and its numbers are formatted with the current culture. A `null` separator text hides the separator.
