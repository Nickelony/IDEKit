# Command palette and quick open

This page of the [quick pick guide](QuickPickGuide.md) owns the command palette and the modes for files, open
editors and go to line; the guide owns the controller, the mode contract and the popup.

## The command palette

`CommandQuickPickProvider` in `Nickelony.Toolkit.QuickPick.Commands` lists the commands of the catalog of a
`CommandRunner` as the command mode, and runs the command the user accepts through that runner, so the palette lists
exactly what the runner runs. The package references the quick pick and the commands, and no key-binding package, so the
title, the category and the shortcut text arrive as hooks:

```csharp
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.QuickPick.Commands;

// commands is the ICommandCatalog of the host, and keyBindings is its KeyBindingService.
var runner = new CommandRunner(commands);

var commandProvider = new CommandQuickPickProvider(
    runner,
    new CommandQuickPickHooks
    {
        GetTitle = descriptor => translations.TitleOf(descriptor),
        GetCategory = descriptor => translations.CategoryOf(descriptor),
        GetShortcutText = descriptor => keyBindings.GetShortcutText(descriptor.Id),
    });
```

Each hook is optional. The palette reads the catalog, every hook and the availability check of each command
again on each listing, so a language switch, a rebound key and a command added to the catalog show the next
time the palette lists. The controller starts a listing on its dispatcher thread, and the provider calls the
hooks and the checks before it returns, so they run on that thread. A hook that throws shows the text of the
descriptor for that command and reports the exception through the `reportFault` argument of the provider, so one
bad command does not blank the palette. A host that wants a narrower palette than
its keys gives the provider a second `CommandRunner` over a narrower catalog.

- **A command appears when a request without arguments binds.** `CommandDescriptor.BindsWithoutArguments`
  answers that, because a palette cannot ask for an argument. A [preset](CommandsSurfacesGuide.md#presets) of
  a command that needs arguments appears, and its target does not.
- **A query stays out by default.** A command of kind `Query` answers with data that the palette does not
  show. Set `CommandQuickPickOptions.IncludeQueries` for a host that reads the answer from `CommandRunCompleted`. A command of
  kind `Interactive` appears, because the user is present.
- **The label is the title from `GetTitle`**, else the context title of the descriptor (`WithContextTitle`),
  else its `Title`, else the id.
- **The description is the category from `GetCategory`**, else the `Category` of the descriptor. The icon key
  is always the `Category` of the descriptor, so a translation does not change an icon.
- **The `SearchAliases` of a descriptor reach the item.** The words filter matches a word that neither the
  label nor the description holds against them. An alias highlights nothing and is shown nowhere.
- **A renamed command keeps its place in the recent list.** The `FormerIds` of a descriptor reach the item as
  `FormerKeys`, and the ranker counts a recent entry stored under a former key as a use of the command. The
  next accept records the current id.
- **A busy command is dimmed.** A single-run command (`WithSingleRun`) that is running is listed dimmed, with
  the reason `CommandRunner.GetUnavailableReason` gives, and cannot be accepted.
- **The key is the command id.** The shortcut is the trailing text, and the `Tag` is the `CommandDescriptor`,
  so a host reads the command from an item without a lookup by key.
- **The order follows the label in the current UI culture.** The `Words` filter keeps that order, so the
  recently run commands come first and the others follow by title.
- **A command whose [availability check](CommandsGuide.md#availability) names a reason is listed dimmed.** The
  reason is the detail line, and the controller never accepts a dimmed item.
- **A command that its context [does not support](CommandsGuide.md#unsupported-commands-are-hidden) is left out.** The
  menus hide it too, and the next listing brings it back when the context supports it.
- **Accepting starts the command and does not wait for it.** The controller has closed the palette when it
  calls `AcceptAsync`. The provider starts the command with `CommandRunner.Start` and returns a completed
  task, because a command of kind `Interactive` can wait for the user, and the controller accepts nothing
  until the task completes.
- **Failures are reported through `CommandRunner.CommandRunCompleted`.** A command that fails, is unavailable or left the
  catalog is reported there, which is where the host learns of it.
- **The texts are options.** `CommandQuickPickOptions` holds the name, the placeholder, the empty row and the
  group labels, so a host localizes them or draws no separator with `null`.

A command that opens the palette gets a default binding such as Ctrl+Shift+P and F1, and its handler calls
`controller.Open(">")`, or `controller.Open()` when the commands are the only mode. The sample wires all of this in
[`SampleQuickPick`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/QuickPick/SampleQuickPick.cs).

## Quick open, open editors and go to line

The library ships providers for the navigation modes of VS Code, in the packages that own what they list. The
files mode has no prefix, so it is the default mode of the quick pick, and `controller.Open()` opens it. The open
editors mode answers `edt `, and the go to line mode answers `:`. Offer them beside the command provider, and the
`?` mode lists all of them:

```csharp
using Nickelony.CodeKit.Editor.Wpf;   // or Nickelony.CodeKit.Editor.Avalonia
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;
using Nickelony.Toolkit.QuickPick.Files;
using Nickelony.Toolkit.QuickPick;

var files = new FileQuickPickProvider(
    [rootFolder],
    store.Options.IdentityPolicy.DefaultPathComparison,
    (request, cancellationToken) => OpenInTabAsync(request.FilePath, request.Position),
    ListTabs,
    new FileQuickPickOptions { ExcludeGlobs = ["bin", "obj", ".git"] },
    reportFault: exception => logger.LogWarning(exception, "The file list contained a failure."));

var controller = new QuickPickController(
    [
        new QuickPickMode(files),
        new QuickPickMode(commandProvider),
        new QuickPickMode(
            new OpenEditorsQuickPickProvider(
                ListTabs,
                tab => Activate(tab),
                store.Options.IdentityPolicy,
                new OpenEditorsQuickPickOptions { RootFolderPaths = [rootFolder] })),
        new QuickPickMode(new GoToLineQuickPickProvider(() => activeEditor?.GetCodeEditor())),
    ],
    recentStore);

IReadOnlyList<OpenTabDescriptor> ListTabs() =>
    [.. tabs.Select(tab => new OpenTabDescriptor(tab.Title, tab.DocumentUri, tab.IsDirty) { Tag = tab })];
```

The host opens the files mode with Ctrl+P and the go to line mode with Ctrl+G by calling `controller.Open()` and
`controller.Open(":")`. The samples wire all of this in
[`SampleQuickPick`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/QuickPick/SampleQuickPick.cs).

### Files

`FileQuickPickProvider` in the `Nickelony.Toolkit.QuickPick.Files` package lists the files below the
root folders and opens the one the user accepts through `openFileAsync`, which receives a
`FileOpenRequest`, whose `FilePath` is the local path of the file. The package references no document store. The
`LocalPathComparisonPolicy` argument is the one that the store of the host uses
(`store.Options.IdentityPolicy.DefaultPathComparison`), so the list and the documents agree on which paths are one file and on
the casing of a glob.

- **A row** shows a file by its name, with its folder below its root, written with slashes, as the
  description. Several root folders put the name of the root folder in front of the folder.
- **The mode** matches a query as a path, so `lib/ut` finds `lib/util.lua`, and a query without a separator
  prefers the file name.
- **The `recently opened` group** holds the files the user accepted before and the open documents that
  `listOpenTabs` returns. The `file results` group holds the other files.
- **The recent group comes first** under every query, even when a file of the other group scores higher.
- **An empty query** lists the recent files in the order of use, then the open documents in the order of the
  host, and then the other files by folder and name; a query ranks the files inside each group.
- **A file that was accepted before** drops out of the group once it is deleted or excluded.
- **A query that ends in a position** after a `:` or a `#`, such as `file.cs:12:5`, `file.cs#12,5` or
  `file.cs:-3`, ranks by the text before the separator, and accepting the file passes the typed position in the
  `FileOpenRequest` as a `LineColumnQuery`, read as the go to line mode reads it.
- **The host resolves the position.** The provider does not read the file, so the host reads the line with
  `request.Position?.ResolveLine(lineCount)`, which counts a negative line from the end, and clamps the column to the
  document it opens.
- **A trailing separator is ignored**, and a text after a separator that is no position stays part of the
  name.
- **A document with unsaved changes** shows `FileQuickPickOptions.UnsavedText` at the right edge and carries
  `OpenTabDescriptor.UnsavedIconKey`, which `ResolveIcon` of the presenter maps to an image. A `null` text
  hides the label and keeps the icon key.
- **A document outside the roots** is listed by its own path.
  - A document matches a listed file by the `LocalPath` of its `DocumentUri`.
  - A document that is no `file` URI, such as an untitled one, is not listed, because the mode opens files
    only; the [open editors mode](#open-editors) lists it.
- **The first query** starts one file watcher per root, then walks the roots on a pool thread, so the first
  list can take a moment and shows the busy state meanwhile.
- **The walk** lists hidden files, skips the folders and files that `ExcludeGlobs` names, and skips every
  link, an entry with a link target such as a symbolic link or a junction. A cloud-sync placeholder, such as a
  file that OneDrive keeps on demand, has no link target and is listed.
- **The glob grammar and the walk** are the `PathGlobFilter` and the `FileTreeWalker` of
  `Nickelony.Toolkit.FileEnumeration`, which a host takes for a walk of its own.
- **After the first query, a query never walks.** A created, deleted or moved file or folder shows up when the
  watcher reports it, which takes the debounce delay of the [watcher](FileWatchingGuide.md#the-watcher). A
  report that arrives during a walk waits for the walk.
- **The file system has the last word.** The list asks the file system what is at each reported path, so a
  late or reordered report cannot leave a stale file behind, and a rename that changes only the casing of a
  name takes the spelling on disk where paths compare without regard to case.
- **A watcher that fails is replaced.** The roots are walked again once.
- **A root whose watcher cannot start** keeps its last list, and a later query tries again after a pause, so a
  failing root costs one attempt per pause and reports one fault for the same failure.
- **A root that does not exist** loses its files.
- **`FileQuickPickOptions.MaxFiles` bounds the list across all roots.** Each root takes what the roots
  before it left, so an earlier root can fill the list and leave none for a later one. A file created while
  the list is full is ignored.
- **The list refreshes by itself while its mode is open.** The provider raises `ItemsChanged` on a pool thread, the
  controller listens while the files mode is the mode of the open session, and it refreshes on its dispatcher thread,
  keeping the active file when the new list holds it. A host wires nothing and needs no lazy wrapper, because
  construction does no I/O. `FilesChanged` is raised with it for a host that reacts to a change in another way.
- **Opening to the side** is requested by Ctrl+Enter, or a Ctrl-click on a row, in the popup of a presenter.
  The accept carries `QuickPickAcceptRequest.OpenToSide`, which the provider copies to
  `FileOpenRequest.OpenToSide`. The Avalonia presenter reads Cmd in place of Ctrl on macOS. The host maps the
  flag to its second group or window.
- **`FileQuickPickOptions.HonorGitIgnore` applies the `.gitignore` files.** The walk and each report of the
  watcher leave out what the `.gitignore` files of the roots and of their subfolders name, and the list is
  built again when one of them changes. The option is off by default, and `ExcludeGlobs` applies as well. The
  filter leaves out the `.git` folder, as Git does, without a glob.
- **The patterns come from `GitIgnoreFilter`.** The `GitIgnoreFilter` of `Nickelony.Toolkit.FileEnumeration`
  reads them, so a host takes it for a walk of its own.
- **`FileQuickPickOptions.EntryFilter` takes a host filter.** It is a `FileTreeEntryFilter` of
  `Nickelony.Toolkit.FileEnumeration`, which judges each entry by its path, name, kind and attributes after
  the globs and the `.gitignore` files.
- **The list holds only full-strength entries.** It holds the entries that the filter shows at full strength,
  so a dimmed entry stays out, and a hidden or dimmed folder is not entered. The watcher reports and
  `FileTreeEntryFilter.Invalidate` follow the same rule: a call of `Invalidate` walks the roots again and
  raises `FilesChanged`. A file tree that takes the same filter shows the same entries; the [file tree
  filtering design](FileTreeFilteringDesign.md#6-one-filter-for-the-tree-and-the-file-list) gives the reasons.
- **`FileQuickPickOptions.GetRecentlyOpenedPaths` returns the files the host opened by other means**, from the oldest
  to the newest. The recently opened group lists the accepted files first, then these files from the newest to
  the oldest, then the open documents, and it leaves out a path that no file or open document holds.
- **The `logger` argument** of the `FileQuickPickProvider` constructor receives the diagnostics of the file
  watchers that the provider creates, such as a start, a root that cannot be watched and a replacement after a
  failure.
- **`FileQuickPickOptions.FileSystem` takes a file system of the host.** It takes an `IFileTreeFileSystem` of
  `Nickelony.Toolkit.FileEnumeration` that lists the `FileTreeEntry` values of a folder and reads the
  attributes and the `.gitignore` files, and `FileQuickPickOptions.CreateWatcher` takes the
  `FileWatcherFactory` that watches them. A host with a virtual or remote file system implements both over the
  files of its document store. Without them, the provider reads and watches the local disk.
- **Globs** follow these rules.
  - A glob without a slash, such as `bin` or `*.tmp`, matches the name of a file or a folder at any depth, and
    a trailing slash, as in `bin/`, changes nothing.
  - A glob with a slash before its last name, or at its start, such as `docs/build` or `/bin`, is anchored at
    the root: it matches the path below the root segment by segment, and its `**` segment spans folders, as in
    `src/**/obj` and `**/bin/**`.
  - The grammar is complete: `*`, `?`, `**` and the anchoring. The remarks of
    `FileQuickPickOptions.ExcludeGlobs` give the details.
  - A folder that matches is skipped with everything below it.

Dispose the provider with the quick pick, after the controller, which stops its watchers. A query that is still running then ends as
canceled. `reportFault` receives each failure the provider contained, such as a watcher that cannot start.

### Open editors

`OpenEditorsQuickPickProvider` in `Nickelony.Toolkit.QuickPick` lists the tabs that `listOpenTabs` returns,
in that order, so a host that orders its tabs by recent use gets the order of VS Code. A row shows the title, the
folder of the document and the unsaved text, and a query matches the title and the folder as a path.

The folder is shown below the root folder that holds the document, with the name of the root folder in front when there
are several root folders, as the files mode shows it: `OpenEditorsQuickPickOptions.RootFolderPaths` names the roots, and a
document outside them shows the folder of its own path. The `DocumentIdentityPolicy` that the provider takes decides, by the
case rule of the volume that holds the folder, whether a root holds it. `UnsavedText` and the icon key work as in the
files mode.

Accepting a row calls `activate` with the `OpenTabDescriptor` of the tab, whose `Tag` the host set to find the
tab again. The descriptor is a type of `Nickelony.Toolkit.QuickPick`, so the files mode takes the same list of
tabs.

The key of a tab is the text of its `DocumentUri`. A second or later tab of one document, such as the views of
a split, takes that text with `#` and its occurrence number, such as `#1`, so every tab keeps a distinct key.
A document without a file shows no folder.

### Go to line

`GoToLineQuickPickProvider` in `Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation` reads the text after `:` as `line` or
`line:column`, the way `LineColumnQuery.TryParse` of `Nickelony.Toolkit.QuickPick` does, which the files mode uses for the position
after a name. The separator between the line and the column is `:`, `,` or `#`, so `12:5`, `12,5` and `12#5` name one position.

The numbers are one-based, the whitespace around them is ignored, and a column is optional. A negative line counts from
the end of the document, so `-1` is the last line and `-3` the third from the end.

A line past the end of the document clamps to the last line, and a negative line past the start clamps to the first
line. A column past the end of the line clamps to the position after its last character, and a number too large for an
integer counts as the end. `LineColumnQuery.ResolveLine` holds the line rule for a host that reads the typed line
itself.

- **The preview lists one row.** The row, such as `Go to line 12, column 5`, shows the clamped position, and
  the mode moves the caret and scrolls it into view, vertically and horizontally, while the user types.
- **Esc, a change of mode and text that is no position** put the caret, the selection and the scroll position
  back. Enter keeps the caret where it is.
- **Text that is no position** lists one dimmed row with the line and column the caret had before the preview
  and the range of lines. A host without an open editor returns `null` from `getTarget`, and the row asks for
  a file.
- **The mode moves the caret through the `CodeEditor` of `Nickelony.CodeKit.Editor`.** It uses the line count,
  the length of a line, the caret, `MoveCaret`, `SelectRange` for a mode that previews a range, and the pair
  of `SaveView` and `RestoreView` around the moves.
- **`TextEditorAdapter` gives the contract over a `TextEditor`** in each base binding, and `GetCodeEditor`
  returns it. A move does not take the keyboard focus from the input, and a restore puts back both scroll
  offsets.
- **The mode gets the editor that is active when it asks.** It keeps the editor it previewed until the preview
  ends.
