# Backlog

Open work that is planned, of high value, or that a current host benefits from, one entry per GitHub issue. The
heading is the title, the bold line is the label set, the body is the issue. [IDEAS.md](IDEAS.md) holds the
far-future possibilities; an idea moves here, with an id, when a host needs it or a plan takes it.

Each entry's label line reads `Value 72 · S · feature · Nickelony.Lsp.Provider`: the value score, the size, the kind
tags and the package. The sections are release groups: the entries of a group are ordered by value, highest first,
and a batch is sized for about one wave of parallel lanes, so work is picked by batch.

**Value** is a score from 0 to 100 for what the work is worth, not for what it costs. These criteria decide it:

- **Benefit to a current host**, Tomb Editor and TombIDE or NG_Scripter.NET, which build by hand what the entry
  would offer.
- **Breadth** for hosts in general.
- **Expectation** of a user of a modern editor or IDE.
- **Risk or cost of leaving it**, such as wrong text, a silent failure or a claim the project cannot back.
- **What it unblocks.**

| Score | Meaning |
| --- | --- |
| 90 and above | The release or a current host cannot go on without it. |
| 70 to 89 | A current host asks for it, or a user of a modern editor expects it; plan it for the next release. |
| 50 to 69 | Broad benefit and nothing breaks without it; it fills a batch. |
| 30 to 49 | A narrow or small gain, an edge, a confirmation or hygiene. |
| Under 30 | Matters only if a measurement or a host report proves a need. |

**Size** is the effort of one lane: **S** is a commit or two, **M** is one lane, **L** is one lane with a design
note or both editor bindings and a sample, and **XL** is more than one lane. A batch holds roughly 6 to 12 entries,
weighed by size.

**Kind tags** are the ones the entries already use, such as `feature`, `perf`, `design`, `platform`, `test` and
`docs`, and `measurement-gated`, `trigger-gated`, `watch` and `blocked` for work that waits.

A batch never depends on a later one. An entry that needs another, or a condition, says so on a `Depends on`
line, and an entry in Waiting on a trigger names its trigger on a `Trigger` line.

No open entry outside the groups In the 1.0 plan and Plan for 2.0 needs a breaking change under the
[evolution policy](docs/ArchitectureGuide.md#evolution-after-publication). Each of them adds public surface in
an additive form, such as an overload, an init-only option, a default interface member, a sibling interface or
a new tool of the agent bridge; or it fixes behavior that a document already states; or it touches tests,
documents, samples, tooling or internals only. So each can land in a minor or patch release after publication.
An entry whose work needs a breaking change lands before publication and is deleted then, or it is rewritten
to name the additive form. Plan for 2.0 is the exception: it holds the changes that need a breaking change, and
they wait for a major version.

## In the 1.0 plan

Entries that open items of RELEASE_1_0_PLAN.md take; each is deleted as its item lands.

### REPO-14 - Repack the local feed and spot-check before publication
**Value 100 · S · process · Repository**

Publication waits for two things: the solution is clean, and the owner has visually spot-checked the packages.
Repack the feed from the settled tree, and delete the previous `.nupkg` and `.snupkg` files first. A
same-version package already in the feed or the global packages folder is reused, so a repack over an old
package can publish stale content. The spot-check comes after the repack.

Done when the feed holds one fresh package set built from the settled tree, and the owner has checked it.

### REPO-1 - Confirm the Linux leg
**Value 85 · S · platform · Repository**

The `linux` job of `.github/workflows/build.yml` builds and runs the test projects of every package that has no
editor-engine or Windows dependency on `ubuntu-latest`, except Roslyn, whose suites run on the Windows job. The suites
were read for Windows assumptions, such as drive-letter paths and sharing violations, but no Linux runner has executed
them, so only a push can show that the job passes. The Avalonia binding suites and `Nickelony.Repository.Tests` stay on
the Windows job, and a macOS leg does not exist yet.

`docs/CommandsGuide.md` says that a relay exits when every connection is in use, which holds for a Windows pipe; a Unix
socket queues the connection, so a ninth relay there may wait for a session instead, and
`AnAgentBeyondTheLimit_WaitsUntilASessionEnds` runs on Windows only for that reason.

Done when the `linux` job passes on a push and the guide states what a ninth relay does on Unix.

### UNDO-1 - One undo and redo history for an IDE, an editor and any application
**Value 80 · XL · design · Nickelony.Toolkit.UndoHistory (a new package) and a new .Commands bridge**

Several undo models live side by side and none serves the others, and three of them are public:

- **`UndoHistory`** of `Nickelony.Toolkit.TreeList` is engine-free and thread-safe, keeps a maximum depth and
  empties both lists at a barrier; `FileOperationService` takes one in its constructor and returns it from
  `History`.
- **`WorkspaceEditHistory`** of `Nickelony.CodeKit.Documents.Views` takes back a workspace edit across every file
  it changed as one step opened with `BeginStep`, refuses an undo once a file changed since, and has no redo.
- **`CommandRunnerOptions.UndoScopeFactory`** lets a command open one undo scope of the host.
- **Each editor document** keeps the undo stack of its engine.

Tomb Editor's `UndoManager` groups several changes into one step, skips an entry whose objects are gone through
a validity check, and builds the redo entry while the undo runs. Replacing a public model after publication
breaks a compiled host, so the history lands before publication and the public models move onto it in the same
change. A leaf package holds one history for all of them:

- **Entries** undo and redo synchronously or asynchronously, carry a description for an "Undo Rename" menu item,
  report whether they are still valid, and can merge with the entry before them, so a slider drag or a run of
  typing is one step.
- **Groups** collect the entries of one user action into one step, opened as a scope that a nested action joins.
- **Scopes** keep one history per context, such as a document, a tree or a level, and a global entry spans
  scopes, as a workspace edit spans documents; the host decides which scope the focus selects.
- **Engine stacks** stay where they are: an adapter per editor engine records a document's text changes as
  entries of its scope instead of replacing the engine's undo.
- **The saved point** marks the step that matches the file on disk, so a host reads whether a scope has unsaved
  changes from the history.
- **Failures** of an undo or a redo reach the host and set a barrier, because later entries would apply to a
  state that is gone.
- **A bridge to the command runner**, `Nickelony.Toolkit.UndoHistory.Commands` as `Nickelony.Toolkit.QuickPick.Commands`
  is for the quick pick, registers the undo and redo commands, enables them from the history of the active scope,
  titles them with the description of the next entry, supplies the undo scope of a command run, and records a
  command that returns its inverse as an entry. The history itself references no command package, so an
  application without the command runner uses it as the tree list does.

A design note in `docs/` settles the scope model, the editor adapters and the place of each existing model
before code, and the owner reads it first.

Done when the history has tests over groups, merges, scopes, barriers, the saved point and concurrent async
entries, the tree list and the workspace edit history record their steps in it, a rename across files undoes and
redoes as one step in both sample heads, and the bridge titles the undo and redo commands from the history.

### EDITOR-206 - Record the jumps of the definition navigation in the navigation history
**Value 80 · M · feature · Nickelony.CodeKit.LanguageFeatures.Controllers**

`CodeEditorDefinitionExtensions` and `TextAreaNavigationExtensions.AttachPointerNavigation` move the caret to a definition, a type
definition, a declaration or an implementation, or hands the location in another document to the host's callback, and no path tells
a `NavigationHistory`. A host records the jump itself, as `SampleNavigation` does: it calls `NavigationHistory.BeginJump` with the
place the caret leaves before it navigates and completes the step once the caret moved or the callback reported that it showed the
document. Before publication the cleaner shape is a history that the host attaches once, to the editor or to the
navigation options, so every go-to path records its jump and no call site passes the history; a request that
finds no location leaves the history as it was.

Done when each go-to entry point and the pointer navigation of both bindings record a jump into an attached
history with no history parameter at a call site, and a test on both engines pins the recorded jump and the
unchanged history for a request with no location.

### COLOR-1 - A lookless color picker with swatches, fields and a compact popup
**Value 80 · L · feature · Nickelony.Toolkit.ColorPicker (a new group with .Wpf and .Avalonia)**

No package lets a person choose a color, and Tomb Editor keeps several hand-built pickers: a WinForms
`RealtimeColorDialog` that reports each change while the dialog is open, the `ColorPicker` and
`ColorPickerButton` of DarkUI, and the `ColorPickerWindow` of TombLib.WPF with its custom color slots. No picker
on the market serves both engines from one API and reads a host's theme keys: Avalonia's own `ColorView` is
restyled through control themes but serves Avalonia alone, the PixiEditor picker themes each engine its own way,
and the WPF pickers bring the look of their own control library. A Toolkit group gives one lookless picker:

- **An engine-free model** in `Nickelony.Toolkit.Colors`, beside `ArgbColor`, holds the color in RGB, HSV and HSL
  with an optional alpha, parses and formats hex, and keeps the hue of a gray or black color, so a slider does
  not jump back to red.
- **Lookless parts** a template composes: a saturation and value square, a channel slider for the hue, the alpha
  or any channel, a swatch grid of the recent colors and of the palettes that a host supplies or a user saves,
  which covers the custom slots of Tomb Editor, and hex and numeric fields.
- **A compact picker** behind a swatch button opens a popup with the swatches, the custom slots and the hex
  field, and expands to the square, the sliders and the fields. The popup anchors to a control or to a rectangle
  that the host names, which COLOR-2 needs.
- **Live and committed changes** are separate: a drag reports each color as a preview, and Enter, a click
  outside the popup or OK commits it, while Escape restores the opening color.
- **An optional intensity** with a maximum that the host sets lets a color go past 1.0, as the light colors of
  Tomb Editor do (1.0 is normal brightness and 2.0 the brightest that tomb4 supports), where `AmbientLightEditor`
  halves the color before it opens a picker and doubles the result. The model splits the value into a color in
  the 0 to 1 range, which the square and sliders edit, and an intensity of at least 1 taken from its largest
  channel, as the high-dynamic-range color fields of Unity and Blender do.

COLOR-3 adds the hue ring, the eyedropper and the dialog size.

Done when the model round-trips every space with tests, the compact picker and each part run in both sample heads
under the light, dark and high-contrast themes, keyboard alone can set every value, and the popup opens anchored
to a rectangle.

### EDITOR-214 - Line and case transforms of the selected text
**Value 78 · M · feature · Nickelony.CodeKit.Editor**

`LineEditPlanner` plans the line commands of `LineEditKind`, which turn the selected text, or the word at the caret,
into upper or lower case with `ToggleCase`, and the remarks of `LineEditKind` already expect more, such as sorting
lines. No editor feature does the other transforms of the selected text: sort the lines ascending or descending,
reverse them, remove duplicate lines, trim trailing whitespace, convert to title case, camelCase, snake_case or
kebab-case, and swap two characters or two words, which Sublime Text, Rider, Visual Studio Code and Notepad++ offer.
Each transform is an engine-free planner in `Nickelony.CodeKit.Editor` that returns `TextEdit` values over a
selection, so both bindings and the agent commands share it. The case conversions split an identifier at hump and
separator boundaries with one rule that the hump movement of EDITOR-232 reuses. The scripting studio of Tomb Editor
implements its trim-whitespace and tab-conversion commands in an editor base class of its own.

Done when each transform has a planner with tests over empty, single-line, multi-line and CRLF selections, and a
command per transform runs in both bindings as one undo step.

### EDITOR-110 - Show Avalonia completion in a popup the binding owns
**Value 75 · L · design · Nickelony.CodeKit.LanguageFeatures.Avalonia**

The WPF binding shows completion in `CompletionPopup`, a popup it owns, with a tooltip that renders Markdown. The
Avalonia binding builds AvaloniaEdit's `CompletionWindow`, whose own tooltip shows an item's `Description` as raw
text and has no member to style, and `CompletionPresenterHooks.ConfigureWindow` hands a host that window, so a
replacement after publication breaks a host. Port the popup, its session, placement and input handling to the
Avalonia binding over its popup seam, shared where the code is identical, give it the tooltip pipeline, keys and
options of the WPF binding, and delete the window hooks and their parity allow-list rows.

Done when completion in the Avalonia sample shows in the popup with a rendered Markdown tooltip, the keys, commit
characters and filter behave as in WPF under the existing tests, and the parity allow-list holds no completion
row.

### THEMING-8 - Import the editor and token colors of a Visual Studio Code theme
**Value 75 · M · feature · Nickelony.CodeKit.Themes (a new package)**

A host builds each theme by hand: `TextMateTokenTheme` takes its rules in code (scope, foreground, font style), and
the sample derives its editor colors, popup colors and Markdown colors from one palette record. No code reads a
theme file, so a host cannot offer the themes people already have. A Visual Studio Code theme is one JSON file
with comments, an optional `include` of a base theme, a `type` of dark, light or high contrast, and the maps
`colors` (keys such as `editor.background` and `editor.selectionBackground`), `tokenColors` (TextMate scope
selectors with `foreground` and `fontStyle`) and `semanticTokenColors`.

A loader reads the file, resolves the include, and returns a `TextMateTokenTheme` for the token colors, a style
set for the semantic tokens that a host gives its `ISemanticTokenStyleResolver`, and the editor colors keyed by
the theme resource keys of the editor surfaces, so `ThemeCatalog<TTheme>` lists imported themes beside built-in
ones. The colors come back as a map from our keys, so THEMING-9 adds the workbench keys without a new shape. A key
the theme leaves out takes the value of its `type`, a color with alpha composes over its background, a key with
no counterpart is ignored and logged once for the file, and a malformed file fails with the position of the
error. TextMateSharp, which the TextMate binding references, reads theme files already; check whether its reader
covers the include and the comments before writing one.

Depends on THEMING-4, for the key names, and V2-7, for the catalog.

Done when a dark and a light theme file of Visual Studio Code color the text, the tokens, the gutter, the
selection, the find matches and the diagnostics in both sample heads, tests pin the include, the alpha, the
defaults of each `type` and the error position, and the catalog lists the imported themes.

### KEYS-37 - Bind a shortcut to the position of a key, not only to its character
**Value 60 · L · design · Nickelony.Toolkit.KeyBindings**

A chord binds to the key that a layout maps, so WASD navigation lands on Z, Q, S and D on an AZERTY keyboard.
Tomb Editor detects QWERTY, QWERTZ and AZERTY by mapping scan codes through `MapVirtualKey`
(`TombEditor/KeyboardLayout.cs`) and picks its default chords for the layout it finds. A stroke names its key
either by character, the default, or by position, and a position is named by the `KeyCode` that US QWERTY puts
there, as the `code` of a browser keyboard event does; Visual Studio Code writes such a binding `ctrl+[KeyW]`.
Dispatch carries both the key that the layout produced and the position, from `PhysicalKey` on Avalonia and from
`MapVirtualKeyEx` under the active layout on WPF. A character binding suits a shortcut named after a letter, as
Ctrl+Z is on every layout; a position binding suits a spatial one, such as WASD, the number row or the console key.

A design note in `docs/` settles the text form, the matching rule, the conflict rule (`Ctrl+[KeyZ]` and `Ctrl+Y`
collide under QWERTZ only, so the detector reads the active layout) and the character that the key binding editor
shows for a position, and is reviewed before code.

Done when a WASD chord bound by position fires on the same keys under QWERTY, AZERTY and QWERTZ in tests that
simulate each layout, the settings round-trip the text form, the detector reports a conflict that one layout
causes, and both samples bind a positional chord.

### WS-68 - Hold a change back until the changed file can be read
**Value 60 · M · feature · Nickelony.Toolkit.FileWatching**

`Nickelony.Toolkit.FileWatching` debounces and coalesces changes and retries a failed dispatch, but it reports a
change as soon as the debounce ends, while the program that saves the file may still hold it open. Tomb Editor's
`FileSystemWatcherManager` (`TombLib/TombLib/Utils/FileSystemWatcherManager.cs`) probes the file for a sharing or
lock violation after the change, waits between a lower and an upper bound, retries, and requeues the object, so a
texture saved by a paint program reloads once and complete. An option of the watcher holds a change back until
the file opens for reading or the wait runs out, and reports a file that stays locked as its own outcome. The
probe follows the sharing-violation retry of `Nickelony.Toolkit.AtomicFiles`.

Done when a test that holds a file open without sharing sees its change reported once after the handle closes, a
file that stays locked past the wait reports as locked, and the default of the option keeps today's timing.

### EDITOR-233 - Mark invisible and bidirectional control characters
**Value 60 · M · feature · Nickelony.CodeKit.Editor and the editor bindings**

Nothing looks for characters that make source read differently from how it compiles: bidirectional control
characters (U+202A to U+202E and U+2066 to U+2069, the characters of the "Trojan Source" attack), zero-width and
other invisible characters (U+200B, U+200C, U+200D, U+2060, and U+FEFF inside a line), and a no-break space where
a space was meant. A scanner in `Nickelony.CodeKit.Editor` returns the ranges of a text with their kind, as
`CommentOperations.EnumerateComments` returns comment spans, and a renderer per editor binding draws a box or a
replacement glyph over each range, with a hover that names the code point. Each kind has an option of its own and
the scanner returns only the kinds a host enables, so a kind added later, such as the letters of EDITOR-234,
reaches no host that did not ask for it. An option can leave out comments or strings.

Done when the scanner has tests over each kind and over the comment and string exclusions, and both bindings draw
the mark and its hover in the sample.

### MSGBOX-3 - A text prompt and a host content slot in the message box
**Value 60 · M · feature · Nickelony.Toolkit.MessageBox**

The message box asks a question with buttons only, so a host that needs one line of text, such as a name for a
new item, builds a window of its own: Tomb Editor keeps an `InputBox` in TombLib.WPF. `ConfigureContent` styles
the layout of the box and holds no content of the host. Two additions share one result shape:

- **A text prompt** has an initial value, a placeholder, and a validation callback whose message shows below the
  field and keeps the accept button disabled, and its result carries the text or a cancellation.
- **A content slot** takes a control of the host and a validation function. The box lays the control out below
  the message and keeps the icon, the buttons, the theme, Enter and Escape, and the disabled accept button until
  the content validates, so a login form is host content in the slot and not a feature of the box.

Both work on both engines under the same options and theme keys as the other message boxes.

Done when the prompt returns the entered text, rejects text the callback refuses with its message, and cancels on
Escape, and a host content of two fields validates and returns in both sample heads.

### WS-67 - List the cloud placeholders of a synced folder in every process
**Value 55 · S · platform · Nickelony.Toolkit.FileWatching**

Measured on OneDrive Files On-Demand: a .NET process runs by default in the disguise mode of the placeholder
compatibility setting and sees the placeholders as plain files and folders, so the walkers list them. A process in
the expose mode (`RtlSetProcessPlaceholderCompatibilityMode`, the mode Windows PowerShell runs in) sees every file
and folder of the synced folder as a reparse point, and the code that skips `FileAttributes.ReparsePoint` lists
none of them: `FileSnapshotWalker` and its `TryCreateEntry`, `FileListTracker`, `LocalFileTreeFileSystem` and the
project-load builder of `Nickelony.Lsp.Roslyn`. A placeholder has no link target, while a symbolic link or a
junction, which can loop or leave the root, has one, so the walkers skip an entry with a link target instead. An
online-only file carries the recall-on-data-access attribute in both modes, and reading it downloads it, so a
reader of many files leaves it alone unless the host asks.

Done when tests that switch their process to the expose mode list a synced folder in the file list, the tree, the
snapshot and the project load (in a test category that needs a synced folder), a symbolic link and a junction stay
skipped, and `docs/FileWatchingGuide.md`, `docs/QuickPickGuide.md` and the remarks of the walkers state the rule.

### INTEL-53 - Name the document version that a pushed diagnostics set was computed for
**Value 55 · M · correctness · Nickelony.CodeKit.LanguageFeatures.Controllers**

`DiagnosticsController` shows a pushed set and raises `Changed`, but neither it nor `IDiagnosticsSource` says which text the producer
analyzed. The sample stamps `editor.getDiagnostics` with the version of its document store at the moment of the delivery, so a set that a
server computed for the text before an edit, delivered after the host applied the edit and before the provider mirrored it to the server,
is stamped with the version of the edit and reads as its answer. `DiagnosticsSource` already drops a payload whose `version` is older than
the mirrored one, which leaves only that window. Thread the producer's version through `DiagnosticsUpdatedEventArgs`,
`DiagnosticsController.Current` and the version a pull read, as additive members, and stamp the answer with it; until then the stamp can run
ahead of the text a set describes by the edits that the provider has not mirrored yet.

Done when the controller, its event and a pull read carry the version the producer computed for, and the sample
stamps `editor.getDiagnostics` with it, covered by a test that delivers a set computed before an edit after the
edit.

### WINDOW-1 - Show the progress of an operation on the taskbar button of Windows
**Value 50 · M · feature · Nickelony.Toolkit.Windowing**

`WindowAttentionHandle` flashes a window's taskbar button, but nothing shows progress there, so Tomb Editor keeps
a `TaskbarProgress` of its own over the Windows taskbar list. The package sets a progress value and a state
(normal, paused, error, indeterminate) on a window through the taskbar list, and reports that a platform shows
nothing elsewhere until WINDOW-2. A binding to `Nickelony.Toolkit.Operations` shows the progress of the running
operations without host code.

Done when the progress and each state show on the taskbar of Windows, an operation of the tracker drives it in both
sample heads, and other platforms report that they show nothing.

### DOCKING-1 - Restore a saved AvalonDock layout robustly, and keep named layouts
**Value 45 · M · feature · Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf**

Tomb Editor keeps a default layout and named layouts that save, switch and delete (`TombEditor/MainWindow.xaml.cs`
and `NamedLayout` in `TombEditor/Configuration.cs`). Its load reattaches the views by content id, refuses unknown
ids, recreates the panels that an older layout lacks, and recomputes after each load the minimum pane sizes that
AvalonDock does not keep. Every AvalonDock host meets those cases, so the restore of the adapter handles them, and
a store of named snapshots over `DockingSnapshot` in `Nickelony.CodeKit.Documents.Views.Docking` saves, switches
and deletes layouts by name. The menu that lists them stays the host's.

Done when a layout saved, switched and deleted by name restores in the WPF sample, a layout with an unknown id loads
without it, a panel the layout lacks is recreated, and the minimum pane sizes hold after each load.

### TREELIST-14 - Prove that a solution view can come later without a break
**Value 40 · S · test · Nickelony.Toolkit.TreeList.Files**

TREELIST-13 needs group and project nodes that are not folders, over project folders that are. The tree list core
is generic over its item and its key, while `FileTreeSource` and `FileTreePolicy` are sealed and bound to one root
folder, and `FileTreePolicy` decides a move over one source. A spike in the tests of the package builds a source of
two projects over one `FileTreeSource` each, with a key that tells one file in two projects apart, moves a file
between the projects, and keeps the expand state across a change of the structure, through the public members
and the internals of the package.

Done when the spike passes as a test with no change to a public member, or each change it needed lands before
publication and TREELIST-13 names it.

### THEMING-6 - Tidy the high-contrast mechanisms of the message box buttons and the selection test
**Value 35 · S · design · Nickelony.CodeKit.Editor.Wpf/Avalonia**

A spot-check of the high-contrast fixes found loose ends. The Avalonia message box gives its buttons a border
through a `:high-contrast` pseudo-class whose literal appears twice and is documented nowhere, and the border
may not reach the hover, pressed and disabled states, because the Fluent button sets its presenter border from
its own `ButtonBorderBrush*` keys there; a style on the box's button class with high-contrast entries for
those keys would cover every state without the pseudo-class. The WPF test of the selection foreground compares
against `SystemParameters.HighContrast`, so a normal desktop never evaluates the high-contrast trigger.

Done when the Avalonia message box buttons keep a visible border in every
state under a high-contrast theme (checked live by the owner switching the theme), and a test evaluates the
trigger.

### PROVIDER-59 - Confirm what a deleted watch root raises on Linux and macOS
**Value 55 · M · verification · Nickelony.Lsp.Provider**

Depends on: a Linux and a macOS run of the `Integration` category, which the `linux` job deselects.

A `FileWatchSupervisor` whose request sets a `RootRetryInterval`, as the provider does from `MissingRootRetryInterval`,
reports a missing root and starts its watcher again when the root reappears. On Linux and macOS a deleted root may raise no `Error` event at all, which would leave a watcher that
looks active and reports nothing. The integration test of a deleted real root ends inconclusive where the platform
raises none, and no Linux or macOS run has shown which case holds.

Two further failures of the native watchers have no handling of their own. On Linux the watches of a user can run out, and the watcher
raises an error that does not say how to raise the limit. Passenger names `fs.inotify.max_user_watches` and the command that raises it
(`src/Passenger.Workspace/FolderWatching.cs`). On macOS the queue of FSEvents drops changes without an error when a few hundred arrive
within a second, and the watcher of .NET passes over it. Passenger takes 256 changes within one second as a burst that may have lost others
and lists the folder again (`src/Passenger.App/Workspace/WatchedTree.cs`). `FileSystemWatcherSet` hands every `Error` of a native watcher to
the supervisor as a watcher failure, which replaces the watcher and reconciles, and nothing detects the silent drop.

Done when a Linux and a macOS run of the `Integration` category shows the test passing, or shows the platform raising
no error and the supervisor then checks the existence of its root itself, and an exhausted inotify limit reaches the owner as a failure
that names the setting and how to raise it, and a burst of changes on macOS that may have lost others triggers a reconciliation.

### PROC-9 - Confirm the child guard of Linux and macOS
**Value 55 · M · platform · Nickelony.Toolkit.Subprocess**

Depends on: REPO-1, because the Linux job runs the tests; the macOS half waits for a Mac.

No Linux or macOS run has executed the watchdog of `PlatformChildProcessGuard.WithWatchdog`. Its script ran
only under the POSIX shell of Git for Windows, where the start time of the child is read from `/proc/<pid>/stat`,
compared before every check, and the signals of a terminal and a process group are ignored. The start time field of
`/proc/<pid>/stat` on Linux, the `ps -o lstart=` output on macOS, whose resolution is a second, the signals that the
host and the watchdog receive together under `kill -- -<pgid>`, and the kill of the tree on a system whose `pgrep`
lists the children, are written against the documented behavior of those systems.

Done when the `PosixChildProcessGuardTests` pass on the Linux leg and on macOS, and a drive on each shows the
start time of one process stable across lookups, the watchdog alive after a hang-up, interrupt, terminate and quit
signal to its group, and the child ended after the host is killed. The tests that need a Linux or macOS system are the
ones with an `OSCondition` for them.

### TREELIST-7 - Confirm the file explorer on Linux and macOS
**Value 55 · L · platform · Nickelony.Toolkit.TreeList**

Depends on: REPO-1, because the Linux job runs the Files tests; the macOS half waits for a Mac.

No Linux or macOS run has executed the file explorer. The name rules of `FileNamePolicy` for Linux and macOS, the watcher echo on
inotify and FSEvents, the drag out of the tree to the file manager and the drop of files into it from the file manager, and the cut
flag that `TreeListFileClipboard` writes and reads for the GNOME and KDE file managers, are written against the documented behavior of
those systems and exercised on a Windows disk only. The same holds for the reads of the pointer that the drag preview uses, `CGEventGetLocation`
on macOS and `XQueryPointer` under X11, and for the preview that native Wayland draws inside the window of the list.

Done when the Files tests pass on the Linux leg, and a drive of the Avalonia sample on Linux and on macOS shows the drags within
the tree, between two trees, from the file manager and to it, and a cut, copy and paste between the tree and the file manager, and
shows the drag preview following the pointer outside the window on macOS and under X11 and inside the window on native Wayland.

The explorer watches its folders through `FileTreeSource`, which reloads everything and starts a new watcher after a native error and raises
`WatcherFailed`. Two failures of the native watchers need a check there too, as PROVIDER-59 describes. A Linux user whose inotify watches
are used up gets a watcher error that does not say how to raise the limit. On macOS the FSEvents queue drops changes without an error when
a few hundred arrive within a second, so the tree stays stale and nothing detects it. Passenger names `fs.inotify.max_user_watches` and the
command that raises it (`src/Passenger.Workspace/FolderWatching.cs`), and lists the folders again after 256 changes within one second
(`src/Passenger.App/Workspace/WatchedTree.cs`).

Done when a drive on Linux with the inotify limit set low shows the failure naming the setting, and a drive on macOS that writes a few hundred
files at once shows the tree listing them.

### REPO-37 - Look through the `///` blocks past the length aim
**Value 45 · XL · docs · Repository**

`DocumentationReportTests` lists the `///` blocks past the 8-line aim of AGENTS.md "Documentation shape", and about
765 of them have not been read for what they repeat. Many hold one fact per tag, such as a member with several
`<param>` and `<exception>` tags, and stay long, because no fact is cut to meet an aim. Read each of them, and cut or
move what it repeats from the signature or from the guide that owns the topic.

Done when every block the report lists has been read, and each one left past the aim holds only facts its signature
and its guide do not carry.

### REPO-11 - Check the nuget.org links after publication
**Value 40 · S · docs · Repository**

Depends on: the publication of the packages.

The nuget.org links in the package README badges and in docs/ClientGuide.md resolve only after the packages are
published, so they cannot be checked before then. The install lines of the package READMEs, of
README.md and of docs/ConsumerIntegration.md carry `--prerelease` while the version has a suffix, because
`dotnet add package` finds no stable version of a prerelease-only package.

Done when the nuget.org badge links resolve after publication, and the install lines drop `--prerelease` at the
first stable version, because a stable README that keeps the flag installs the next preview once a later preview
is published. The flag on `roslyn-language-server` belongs to that tool and stays.

### PROVIDER-64 - Read workspace file paths under the case rule of their volume
**Value 40 · M · design · Nickelony.Lsp.Provider**

The workspace watchers, the snapshot trackers and the change buffers of the provider compare file paths under the
`FileDefault` of `LanguageServerFeatureProviderOptions.DocumentIdentity`, whatever volumes the policy declares, while the
documents, the lanes, the roots and the store's directory operations read the volume that holds each path. Below a
case-insensitive default, a case-sensitive volume therefore coalesces two files that differ only by case into one change, and
a watch specification matches their names without regard to case. The `Nickelony.Toolkit.FileWatching` types take one
`LocalPathComparisonPolicy`, so the change either gives each root the policy of its volume or has the types take a path
comparer that the identity supplies. The file list of the quick pick, the file enumeration filters and the keys of the workspace
state take one `LocalPathComparisonPolicy` as well and need the same decision.

Done when a test with a case-sensitive volume below a case-insensitive default reports two changes for two files that differ
only by case, and a watch specification matches a file name by the rule of the volume that holds the file.

### WS-60 - Run the file-link tests of the document store and the atomic writer
**Value 35 · S · test · Nickelony.CodeKit.Documents**

Depends on: REPO-1, because the first run of the Linux job is the first that may create links.

`LocalDocumentFileSystemTests.Links.cs` writes through and moves a file symlink, and those tests skip where the process
may not create a link, so no run has executed them. The `linux` job runs the Documents suite, and a Linux runner may
create links, so its first run is the first that can pass or fail them. These tests have the same gap:

- `AtomicFileWriterTests` covers the write-through of a link, a relative link, a dangling link and a link loop.
- `FileStampReaderTests` covers the stamp of a link.
- `SymbolicLinkResolverTests` covers the resolution of a link, a chain, a relative link, a dangling link and a loop.
- `WorkspaceStateStoreFileTests` and `WorkspaceStateStoreRecoveryTests` cover the refusal of a linked state folder,
  state file and recovery file.

No local Windows run has been able to create a link; the hosted Windows runner may, because it runs as an
administrator.

Done when a run that may create links passes those tests.

### V2-3 - Move `ArgbColor` to a neutral color package
**Value 30 · M · design · Nickelony.CodeKit.Editor**

`ArgbColor` is an `Editor.Media` type, so `TextMate` and `Markdown` reference all of `Editor` for it. A
neutral `Nickelony.Toolkit.Colors` would let both drop the reference. The move is a namespace and package
change for the editor packages that name the type. COLOR-1 needs a neutral color value too, so this move before
publication gives the picker `ArgbColor` from `Nickelony.Toolkit.Colors`; otherwise the picker carries a color
type of its own beside `ArgbColor` until the move.

Done when `TextMate` and `Markdown` do not reference `Editor`.

### THEMING-4 - One property word and one state position in every resource key
**Value 30 · M · design · Nickelony.CodeKit.Editor.Wpf/Avalonia**

The key rule is `{Owner}{Element}{Property}{State}`, but the state is not always last
(`FindMatchRendererCurrentMatchBrush`, `QuickPickBoxRowOpacityDimmed`), an enum value is a suffix in the chat
keys and a prefix in the message box keys, one concept has several words (Secondary and Muted, Row and
ListItem, Chrome, Frame and Window), and `LineStatusIconMarginBaseIconBrush` carries `Base` into a host-facing
key. Each rename is cheap before publication and breaks a host theme after it.

Done when every key follows one word per concept and the state last, and a guard rejects the forms above.

### V2-7 - A theme catalog without an editor
**Value 25 · S · design · Nickelony.CodeKit.Editor**

`ThemeCatalog<T>` and `ThemeCatalogHooks` name no editor type, yet they live in `CodeKit.Editor.Themes`. A
host without an editor that wants named themes would need a Toolkit leaf, which moves a public type.

Done when a host without an editor consumes the catalog from a Toolkit package.

### THEMING-7 - Keep the WPF-only selection keys out of the Avalonia holders
**Value 25 · S · design · Nickelony.CodeKit.Editor.Avalonia**

`EditorSurfaceSelectionForeground` and `TreeListViewEditSelectionBrush` are WPF keys, but the shared holders
also list them in `EditorResourceKeys` of the Avalonia editor binding and `TreeListResourceKeys` of the Avalonia
tree list, where nothing defines or reads them. Allow-list rows of `LooklessParityGuardTests` keep them, against
the rule that public surface nothing produces is deleted, and deleting a public key breaks a host theme that
names it.

Done when the keys exist only in WPF and their allow-list rows are gone.

### REPO-10 - Adopt the 120-column documentation width
**Value 20 · S · docs · Repository**

Stanza's own `.editorconfig` sets `stanza_doc_max_line_length = 120`. This tree leaves that key unset, so
documentation comments wrap at `stanza_max_line_length`. Adopting 120 rewraps most doc comments, so make the
change on its own, apart from any wording change.

Done when `.editorconfig` sets `stanza_doc_max_line_length`, and a `./format.ps1` run after the change alters
no documentation comment.

## Plan for 1.1

The debug adapter family as the headline, the comforts that the hosts build by hand today, the jump history of
go to definition, the diagnostics and code lenses that show when a
document opens, and a Problems list that keeps the problems of files the host has not opened.

### DAP-1 - A debug adapter family
**Value 80 · XL · feature · Nickelony.Dap (a new family)**

No package speaks the Debug Adapter Protocol, so a host that runs scripts or programs has no breakpoints, call
stack or variables beside the editor. A family beside the language server packages speaks the protocol to a
debug adapter: the messages, a client that starts and stops a session and steps through it, and views for the
breakpoints (set in the editor margin and listed), the call stack, the variables and a debug console. It is
additive, so it breaks nothing by waiting, and the test explorer and the debug profile of a test depend on it.
The family is large enough for a design note first, as the docking adapters had, that settles the packages,
the reuse of the Lsp transport and the views over the tree list.

Done when a sample starts a session against a real debug adapter in both heads, stops at a breakpoint set in
the margin, shows the call stack and the variables of the stopped frame, steps, and ends the session cleanly.

### COLOR-3 - A hue ring, a screen eyedropper and a dialog for the color picker
**Value 50 · M · feature · Nickelony.Toolkit.ColorPicker**

COLOR-1 lays the picker out as a square with sliders in a compact popup. A hue ring is a second layout of the same
model; a screen eyedropper picks the color under the pointer where the platform allows it and is absent
elsewhere; and a dialog size shows the old and the new colors side by side, as the color dialog of Windows does.

Done when each runs in both sample heads under the light, dark and high-contrast themes, and the eyedropper reports
where a platform offers none.

### EDITOR-232 - Move, select and delete by camel hump
**Value 60 · M · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

Movement by hump (`fooBarBaz` stops after `foo` and after `Bar`) is separate from the Ctrl+Left and Ctrl+Right of
the engine, because `IdentifierOperations` knows the characters of an identifier but not its hump boundaries. A
caret handler per engine moves, extends the selection and deletes by hump when the host enables it, with the
boundary rule that the case conversions of EDITOR-214 use.

Done when the hump movement stops at the boundaries of `fooBarBaz`, `FOO_BAR` and `HTMLParser` in both bindings.

### THEMING-9 - Map the workbench colors of a Visual Studio Code theme
**Value 55 · M · feature · Nickelony.CodeKit.Themes**

THEMING-8 maps the editor keys of a theme file. Its workbench keys, such as `list.activeSelectionBackground`,
`tab.activeBackground`, `quickInput.background` and `button.background`, have counterparts in the keys of the tree
list, the tabs, the quick pick and the message box, so an imported theme could color the whole application.

Depends on THEMING-8.

Done when an imported theme colors the tree list, the tabs, the quick pick and the message box in both sample
heads, and a test pins each mapped key.

### EDITOR-234 - Mark letters that imitate Latin letters
**Value 55 · M · feature · Nickelony.CodeKit.Editor**

A letter of another script that looks like a Latin one, such as the Cyrillic `а` in place of `a`, makes an
identifier read as another. A kind of EDITOR-233, off by default, marks it from a table of letters and the Latin
letters they imitate, which the package carries as data from the Unicode confusables list. A letter common in a
locale that the host names is exempt, because Visual Studio Code found that without that rule every Cyrillic string
of a Russian program is marked.

Depends on EDITOR-233.

Done when the kind marks a confusable letter in an identifier, leaves a host's locale letters alone, and draws in
both bindings.

### TREELIST-13 - A solution view: named groups of project folders in one tree
**Value 72 · L · feature · Nickelony.Toolkit.TreeList.Files**

`FileTreeSource` lists the files below one root folder. Visual Studio's Solution Explorer shows a solution as
one tree: the solution at the top, solution folders that exist only in the solution file, a node per project,
and below each project the folders and files of its directory, without `bin` and `obj`. A host that is not a
.NET IDE has the same shape when it holds several project folders; the file explorer of TombIDE shows one root
folder today (`FileExplorerToolWindow.RootDirectoryPath`).

A source over a structure that the host describes gives that view to any host: group nodes (a solution, a
virtual folder) and project nodes, each project mapped to a root folder whose files the existing listing reads
on demand, with its own exclusion rules and nesting, plus single file items for files that belong to a group
rather than a folder. The host changes the structure at run time and the tree keeps the expand state, the
selection and the focus of the items that survive, as a folder reload does. The filter searches every project
root; rename, move and drag work inside a project folder and between folders, and a group node takes only the
moves its host allows. A reader of `.sln` and `.slnx` files into that structure is a separate, optional
package, so the tree list takes no solution-format dependency.

Depends on TREELIST-14.

Done when the samples show the repository's `Nickelony.slnx` as a solution tree in both heads, and a structure
that a host builds without a solution file, with two projects in named groups, in the same view.

### INTEL-55 - Pin that a document shows its diagnostics when it opens
**Value 72 · M · testing · Nickelony.CodeKit.LanguageFeatures.Controllers**

A sample window showed the diagnostics of a document only after its next edit. Against the Roslyn language server, the WPF head showed the
squiggles and the problem rows without an edit after a cold start that restores the project, after a start on a restored project, after
closing and opening the tab again and after opening a second file while the server runs, and the Avalonia head did after a cold start. The
in-process Lua providers show theirs on the first turn of the window. The state in which a document stays without them is not known, and a
pull that runs before the server has loaded the project and a refresh that arrives while no document is open are the places to look.

Done when a test opens a document against the real server without editing it and waits for `DiagnosticsController.Current` to hold the
error, once for each state above, and the run that shows the missing diagnostics names the state in which they stayed away.

### INTEL-56 - Keep a shown code lens title until the lens that replaces it resolves
**Value 72 · M · feature · Nickelony.CodeKit.LanguageFeatures.Controllers**

The code lenses of a C# file disappear for a moment and come back soon after the file opens. The likely cause,
not yet confirmed with real Roslyn: the server answers with lenses whose titles come from a separate resolve,
the controller resolves and shows them, and when the server sends a code lens refresh after it has loaded the
project, `CodeLensController.RequestAsync` shows the new answer at once. Its lenses have no title yet, and a
lens without a title draws nothing, so each row stays blank until its resolve returns. A refresh never clears
the lenses by itself (`HandleFeatureRefreshRequested` only asks again), so the blank rows come from the
unresolved replacement list. Visual Studio Code keeps the old title of a lens at the same place until the new
lens resolves.

The fix confirms the order of the requests, the refresh and the resolves against the real server first. Then
the controller carries the title of a shown lens over to the new lens at the same range, or shows a new list
only once its lenses have resolved, without holding back a lens that was never shown.

Done when a test with a provider that answers unresolved lenses after a refresh fails before the change and
keeps every shown title until its replacement resolves after it, and opening a C# file in the samples with
real Roslyn shows no blank lens row in either head.

### EDITOR-220 - A grouped-locations results control with next and previous result
**Value 70 · L · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

References, search results, workspace symbols and problems each have a model (`ReferenceLocation`, `FileSearchResult`, `ProblemTracker` with its
groups), and the sample draws each in a panel of its own (`SamplePanels`, `SampleReferenceSearch`). No library control shows grouped locations,
and the only next and previous navigation is `DiffPanel.GoToNextChange` and the sample's `GoToNextProblem`. A neutral model holds the groups and
entries (document URI, range, preview text with the match span, a group key and a count) that any of those sources produces, and a result
cursor with `MoveNext` and `MovePrevious` that wraps, names the current entry and raises `Changed`, so the control and the commands that step
through results share one position. A lookless control per engine over `TreeList` shows the file groups with counts, the preview with the match
highlighted, and opens a location on Enter or a click. The search results pane of the scripting studio of Tomb
Editor is a hand-written tree of sources and items with no next or previous result.

Done when the sample shows its references and its search results in the control in both bindings, next and previous result move through the
entries across files and wrap, and the current entry stays when the list refreshes with the same location.

### PROVIDER-72 - List a document that is tracked only for a request
**Value 70 · M · design · Nickelony.Lsp.Provider**

A request about a file the host has not opened, such as a hover, mirrors that file to the server until its request lease and the
idle trim release it. While it is mirrored, `DiagnosticsSource` treats it as tracked: a published payload takes the tracked path,
and a workspace report for it is skipped, so the file leaves the workspace set although the documents say that only the host
opening a document removes it. The host never opened the file, so it lists the file's diagnostics nowhere. The change decides
tracked by the host's open lease and not by the tracker holding a record, which the tracker has no query for today.

Done when a test sends a request about an unopened file that a workspace report lists, and the file stays in
`GetWorkspaceDiagnostics` until the host opens it.

### PROVIDER-73 - Return a closed document to the workspace set without waiting for the next answer
**Value 68 · M · design · Nickelony.Lsp.Provider**

A document that the host opens leaves the workspace set with its result id, and the workspace pull sends no id for it from then on.
When the host closes the document, it returns with the next answer of the pull, which a server that holds the request open sends
when something changes in the workspace. A server that does not treat the close as a change keeps the document out of the list until
the next change elsewhere. The change restarts the pull when a document that the workspace pull listed is closed, so the request
that goes out carries no id for it and the server answers with a full report at once.

Done when a test closes a document that an earlier pull listed, with a server that holds the request open, and the document is listed
again without any other change.

### STATUS-1 - A status item model and a lookless status bar
**Value 66 · L · feature · Nickelony.Toolkit (new package)**

The status bar exists only in the samples: `SampleStatusBar` reports a one-line message and signals that the items may have changed, and each
sample head builds its own bar. A leaf package holds the model, which names no editor: a `StatusItem` has an id, text, tooltip, alignment (left
or right), a priority that orders it, a visibility, a severity that tints it, and an optional command id that a click runs through
`CommandRunner`. A `StatusBarModel` adds, updates and removes items and raises `Changed` marshaled to the UI thread. Sources over the editor,
in a CodeKit package, feed items from the caret and selection of the active editor, its indentation and language, the encoding and line
terminator of its document, and the counts of `ProblemTracker.TotalCounts`. A lookless status bar control per engine renders the model. The scripting studio of Tomb Editor builds its strip
by hand from a list of segments (caret position, selection length, zoom, syntax preview).

Done when both samples draw their bar from the model, a click on the line and column item runs its command, the problem counts change with the
diagnostics, and an item that a host adds or removes appears or goes without a restart.

### EDITOR-218 - A named output channel model
**Value 62 · L · feature · Nickelony.CodeKit.Editor**

`OutputLinkScanner` turns the lines of output into links, and the Output tab of the sample keeps the end of its text and is fed by
`SampleOutputLogger`, which is an `ILogger`. No library type models several named channels, as the Output panel of Visual Studio Code does for
a language server, a task and the host itself. An `OutputChannel` has a name, a bounded buffer (by lines and by characters), a level on each
line, a thread-safe append, and a `Changed` event with the appended range; an `OutputChannels` registry creates or finds a channel by name and
lists them. An `ILogger` provider writes into a channel, and a language server's standard error and trace lines go to a channel named after the
server. A lookless output panel per engine has a channel selector, a level filter, a follow-the-end toggle that pauses when the person scrolls
up, a clear command, and links through the scanner. The compiler log pane of the scripting studio of Tomb Editor
builds a new `FlowDocument` from the whole log text on each update and colors a line by two fixed phrases.

Done when the sample shows a channel for the host and one for each language server session, a level filter hides the lines below it, the
follow toggle pauses on a scroll up and resumes at the end, and a channel never holds more than its bound.

## Plan for 1.2

Rich editor surfaces: the inline widget host, the preview of a workspace edit, folding, snippets and the
drawing around inlay hints, with the input controls that WPF lacks and a text prompt in the message box.

### EDITOR-208 - Build the inline widget host
**Value 80 · XL · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

No control can sit between the lines of an editor and take input. `ReviewBlockGenerator` (the rows of a pending change) and `CodeLensGenerator`
each reserve space with a `VisualLineElementGenerator` whose `InlineObjectElement` holds a canvas taller than its line and sets a baseline
offset, so the rows draw above or below the text of the line they belong to. Each fixes its height when it builds the element, neither is built
to hold a control that takes the keyboard or changes its height, and the reservation is written twice. Visual Studio Code calls the general
form a view zone, and peek and an inline prompt for a model are built on it.

The host has an engine-free zone model and a host per engine. The model, in `Nickelony.CodeKit.Editor`, holds the zones: an anchor on a document
line that follows edits (as `CodeLensGenerator` anchors its lenses with a `TextSegmentCollection`), above or below the line, a fixed height or a
request to size to the content, and a `Changed` event. The host of each engine places the control of a zone in the text view, reserves its
height in the visual line, keeps it in place through scrolling, wrapping and edits above it, and hands the keyboard between the control and the
caret: a key moves into the zone and Escape returns to the line. The height reservation and the scroll are measured on each engine before the
model is fixed, because the view takes the height of a visual line from its content when it lays the line out, so a zone that grows has to make
the view lay its line out again. Peek and the inline prompt of a model, which [IDEAS.md](IDEAS.md) describes, are the first consumers, and the work decides whether
`ReviewBlockGenerator` and `CodeLensGenerator` move onto the host or stay.

Done when the sample opens a zone that holds a text box below a line in both bindings, the zone keeps its line through edits above it, scrolls
with it and grows when its content grows, a key moves the keyboard into the zone and Escape returns it to the line, the zone adds no line to
the document, and the guide states whether the two generators moved onto the host.

### CONTROLS-1 - The input controls that WPF lacks
**Value 70 · L · feature · new WPF packages, `Nickelony.Toolkit.NumericUpDown.Wpf` first**

WPF ships no numeric field, no suggestion box, no filtering combo box, no drop-down button and no placeholder
text, all of which Avalonia has built in, so each WPF host builds them by hand. Tomb Editor's DarkUI.WPF holds
working versions: `NumericUpDown` (minimum and maximum, small and large increments, decimal places, a format
string, wrap-around, the mouse wheel with an optional focus requirement, repeat timing, culture-aware parsing and
an automation peer), `AutoCompleteBox`, `SearchableComboBox` (filters as the user types and restores the
selection when a search is cleared), `DropDownButton`, and `WatermarkService` with its adorner. WPF-only
packages, as `Nickelony.Toolkit.SpacedPanels.Wpf` is WPF-only because Avalonia's panels space their children,
hold them as lookless controls that read theme keys. A package is named for the control a reader looks for, such
as `Nickelony.Toolkit.NumericUpDown.Wpf`, and a control that a host always takes with another joins that
package. `NumericUpDown`, `DropDownButton` and the placeholder text port first; `AutoCompleteBox` and
`SearchableComboBox` serve the cases of Tomb Editor and get a design of their own before they port. Two
additions come with the port:

- **Drag to scrub** changes a `NumericUpDown` value by dragging over the field, as Blender and Unity do, and wraps
  the cursor at the edge of the field during the captured drag, which Tomb Editor's `CursorWarpHelper` does for
  its flyby timeline and its sector grid.
- **Ranking** of the suggestions and of the filtered items goes through `Nickelony.Toolkit.FuzzyMatching`, in
  place of the Levenshtein distance of DarkUI.

`SearchableComboBox` has no Avalonia counterpart, so it may gain an Avalonia half later.

Done when each control has tests over its value rules and runs in the WPF sample head under the light, dark and
high-contrast themes with keyboard alone, and a Tomb Editor branch replaces the DarkUI versions with them.

### EDITOR-209 - Preview a workspace edit before it applies
**Value 68 · L · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

A rename, a code action or a file move returns a `WorkspaceEdit`, and `WorkspaceEditApplier` applies it whole or not at all, with no view that
shows a person what it would change first. `ChangeReviewPanel` is the nearest view, but it reviews whole-document proposals (a `ChangeProposal`
carries the complete new text of a document) as hunks in a flat list, so it shows neither a created, renamed or deleted file nor the edits as
the server grouped them. A preview view shows the edit as a tree of files (a `TreeList`) with the edits of each file beneath it, groups the
edits under the label of their change annotation, puts a check box on each file and each edit, and shows the selected file in a `DiffPanel`
with the checked edits applied. Apply builds a `WorkspaceEdit` from what stayed checked and applies it through `WorkspaceEditApplier`, so its
undo and its failure reporting are those of any other workspace edit.

The view reads the change annotations that `WorkspaceEdit` keeps on each `TextEdit` and `ResourceOperation`; `AnnotationGroups`
groups them by label, with a description and `NeedsConfirmation`. `WorkspaceEditApplierOptions.ConfirmAnnotatedEditAsync` is the hook
that decides whether an edit that needs confirmation applies, and the preview is the surface that hook shows: an edit that needs
confirmation opens it, and an edit that does not applies at once. The control is lookless per engine, over the tree list and the diff panel
that exist.

Done when a rename of the sample that changes several files opens the preview in both bindings, unchecking an edit or a file leaves its text
unchanged after Apply while the rest applies, a created or renamed file shows as a row, and Cancel changes nothing.

### EDITOR-225 - Fold by kind, fold documentation, keep the fold state and preview a collapsed fold
**Value 55 · M · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

The folding margin collapses and expands one fold at a time. Editors also collapse to the definitions of a
file, collapse and expand every documentation comment, collapse the folds of a `FoldingRangeKind` (such as
imports) when a file opens, keep the collapsed folds of a file across sessions through the workspace state,
and show the lines a collapsed fold hides in a hover over its placeholder. Passenger does each of these in
`CodeEditor.Folding.cs`.

Done when each is a command or an option in both bindings, a file reopened in a new session shows the folds it
closed with, and the hover over a collapsed fold shows its hidden lines.

### EDITOR-230 - Draw the selection and the line highlights around an inserted row instead of covering them
**Value 55 · L · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

Neither engine can insert a row between two lines, so the code lens row and the review rows stand inside the
visual line they belong to and make it taller. The selection and current-line layers of the engine paint the
whole height of a visual line, so `CodeLensGenerator` puts a full-width backdrop of the editor background
behind its row to hide them there. The backdrop cuts the selection border where the row starts, breaks the
rounded corners of the selection on the line above, clips the bottom of a squiggle of the line above, and
hides any other background layer in the row, such as an indent guide.

Drawing the selection and the current-line highlight from geometry that covers only the text rows of a visual
line, with the engine's own selection brush cleared and its current-line highlight off, and measuring the text
rows in the diagnostics, highlight and find renderers, removes the need for the backdrop. The inline widget
host (EDITOR-208) inserts rows the same way, so both share the geometry.

Depends on: lands with or before EDITOR-208, which inserts rows the same way.

Done when a selection that spans a line with a lens row has its border and rounded corners around the text
rows only, a squiggle on the line above a lens row is drawn whole, an indent guide shows in the row, and the
code lens generator paints no backdrop, in both bindings.

### EDITOR-231 - Answer the auto-closing scope from the TextMate tokens
**Value 55 · M · feature · Nickelony.CodeKit.TextMate.Wpf/Avalonia**

Whether a typed quote or bracket closes depends on `AutoClosingOptions.GetScopeAt`, which tells a string
literal or a comment from plain code. The default, `AutoClosingScopeProbe`, scans from the start of the text
through the caret's line with the comment delimiters and string literal styles of a `CommentSyntax`, so it
misses what a grammar knows: character literals and lifetimes (`'a'` in C#, `'a` in Rust), raw and
interpolated strings, regular expression literals, and embedded languages. Visual Studio Code answers the same
question from the token types of its TextMate tokenizer. The TextMate binding already tokenizes each line for
highlighting, and the samples serve Lua from a grammar file, but nothing connects those tokens to
`GetScopeAt`.

A scope source over the tokens of a line maps the comment, string and regular expression scopes of the grammar
to `AutoClosingScopeKinds`, reads the line state the highlighter already holds instead of scanning from the
start, and a host that loads a grammar passes it as `GetScopeAt`, with the probe as the fallback for a
language without one.

Done when, with a grammar loaded, an apostrophe typed after a C# character literal or inside an interpolated
string follows the grammar's scopes in both bindings, the Lua sample uses the token source, and a language
without a grammar keeps the probe.

### COLOR-2 - A color picker popup for document colors
**Value 55 · M · feature · Nickelony.CodeKit.LanguageFeatures.Wpf/Avalonia**

`DocumentColorGenerator` draws a swatch beside each color that a provider lists, and a click raises
`ColorActivated`, which the sample answers with a quick pick of the presentations. Because a `Toolkit` package
references no `CodeKit` package, the popup lives in the editor bindings: it anchors the compact picker of
COLOR-1 to the swatch, lists the presentations that `IColorPresentationProvider` returns for the chosen color,
replaces the text of the color range in one undo group per change, and restores the opening text on Escape.
`RgbaColor` converts to and from the Toolkit color.

Depends on COLOR-1.

Done when a click on a document-color swatch in both sample heads edits the color text through the popup, and
Escape returns the text it opened on.

### ROSLYN-34 - Put the caret inside the documentation skeleton
**Value 50 · M · feature · Nickelony.Lsp.Roslyn**

The Roslyn server writes the documentation comment skeleton after `///` as a snippet and marks the inside of `<summary>` with `$0`.
`RoslynOnTypeFormattingProvider` writes the text without its tab stops, because the `Lsp` packages reach no snippet expander and the
on-type formatting contract answers plain edits, so the caret stays where the apply step leaves it, not inside the summary as in Visual
Studio Code. An on-type answer that carries the snippet flag, applied through the commit path of the completion bindings that expands
snippets and places the caret, would give the editor the tab stops. The contract change is additive: a sibling interface or an optional
member of the answer.

Done when typing `///` above a method in the Roslyn sample leaves the caret inside the summary, and the language features guide states
how a provider answers a snippet edit after a typed character.

### EDITOR-224 - Start a range past an inlay hint that stands at its first offset
**Value 50 · M · design · Nickelony.CodeKit.Editor.Wpf/Avalonia**

An inlay hint stands in front of the character at its offset and owns no offset, and `VisualLine.GetVisualColumn` resolves an offset that a
zero-length element touches to the near side of that element. A range that ends at the hint stops in front of it, and a range that starts
there starts in front of it too, so the hint is drawn inside the range: `TextEditor.Select(offset, length)` starts its fill at the hint that
precedes the selected text, and the renderers that draw a range of offsets with `BackgroundGeometryBuilder` do the same. A selection that the
caret keys or the mouse make keeps the visual columns of its ends, and a drag into a hint ends in front of it.

A renderer of this repository can start its range at the far side of a hint that stands at the first offset by giving the segment the visual
column past the hint, and the selection of a double click can carry the same columns.

Done when a test selects the word that follows a hint and draws a find match and a document highlight for it, and in the rendered bitmap each
fill starts at the word and not at the hint, on both engines.

### EDITOR-229 - User snippets and surround with
**Value 50 · M · feature · Nickelony.CodeKit.LanguageFeatures**

Snippets come only from a completion provider. A snippet store that a host fills, with user and language
snippets that have prefixes in the shape of the snippet files of Visual Studio Code, offers its snippets in
completion, and a surround-with command wraps the selection through `$TM_SELECTED_TEXT`. Postfix templates
stay out, because they are specific to a language.

Done when a snippet file of the sample offers its prefixes in completion in both bindings, and surround with
wraps the selection and leaves the caret at the first stop.

### EDITOR-207 - Offer the choices of a snippet placeholder
**Value 45 · M · feature · Nickelony.CodeKit.LanguageFeatures.Controllers**

A choice placeholder (`${1|one,two,three|}`) inserts its first choice, and the snippet session offers no list of the
others, because `SnippetPlaceholder.Choices` reaches no popup. Visual Studio Code opens a completion list of the
choices when Tab lands on the stop, and the pick replaces the stop's text and its mirrors. The completion popup of
the bindings could list them, so the work follows the lookless restyle of that popup.

Done when Tab onto a choice stop in the sample lists its choices in both bindings, a pick replaces the stop and its
mirrors in one undo step, and Escape keeps the first choice.

## Plan for 1.3

The diagnostics version and the remaining workspace sets, the key binding editor, an anchored toast, a
floating toolbox, taskbar progress, the file order of the file managers, and the remaining editor, merge and
Markdown comforts.

### KEYS-36 - A key binding editor control
**Value 55 · L · feature · Nickelony.Toolkit.KeyBindings**

The samples edit key bindings in windows of their own over `Nickelony.Toolkit.Settings.KeyBindings`. A
lookless control per engine shows the command list with its search, records a shortcut, reports a conflict
through validation and resets a binding, so a host has a key binding editor without building one.

Done when both samples use the control and it follows `docs/LooklessControlsDesign.md`, with a default theme
in each variant.

### TOAST-1 - A toast anchored to a control
**Value 55 · L · feature · Nickelony.Toolkit (a new package with WPF and Avalonia halves)**

A host that reports a short outcome, such as "texture reloaded" or "copied", has no surface that neither takes
focus nor blocks the pointer: Tomb Editor's `PopUpInfo` shows a non-activating, click-through toast anchored to a
WPF control or to a native rendering surface. A package would hold an engine-free queue (a message, a severity,
a duration, and whether a newer toast replaces or stacks below an older one) and a lookless toast per engine
that anchors to a control or to a corner of a window, fades out, and pauses its timer while the pointer is over
it. The status bar of STATUS-1 is the place for state that stays; a toast is for an event that passes.

Done when toasts stack and replace by the queue policy, never take focus, let clicks pass through, and anchor to
a control and to a window corner in both sample heads.

### REPO-41 - Confirm that the WPF test-host races are gone
**Value 50 · S · test · Repository**

Three failures appeared now and then in a parallel run of the solution tests and passed when the assembly ran alone: a
`KeyNotFoundException` in `TestWindowActivation.DropForeignDismissal`, which crashes the host of
`Nickelony.Toolkit.QuickPick.Wpf.Tests`; the backspace test of `KeyBindingDispatcherExtensionsRepeatTests`, which read
`"hello"` where it expects `"hell"`; and
`QuickPickPresenterTests.Open_WithAThousandRows_RealizesFarFewerContainersThanRows` of the Avalonia suite. None of them
reproduced in a stress run of the WPF and Avalonia suites.

Done when 20 parallel runs of the solution tests show none of the three, and then this entry is deleted.

### WINDOW-2 - Show taskbar progress on macOS and Linux
**Value 35 · M · platform · Nickelony.Toolkit.Windowing**

macOS has no progress member for the dock tile, so an application draws a bar in a custom view of its dock tile,
and on Linux KDE and other desktops read the progress of a launcher entry over D-Bus, which needs a D-Bus client.
Both extend WINDOW-1 behind its value and state.

Done when the progress and each state show on the dock of macOS and on a KDE panel.

### EDITOR-226 - Problem counts above the scroll bar and annotations after a line
**Value 45 · M · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

The overview ruler marks the problems of a document, but nothing shows their counts or jumps to the next one,
and a host has no way to draw its own text after the end of a line. A strip above the scroll bar shows the
counts per severity and moves to the next problem on a click, and a host-fed annotation after a line draws its
text and opens a hover of its own. A TextMate time budget per line colors a line past it plainly, if a
measurement shows TextMateSharp does not bound a long line already.

Done when both bindings show the counts and jump through the problems, an annotation a host adds after a line
shows its hover, and a line past the TextMate budget keeps the editor responsive.

### THEMING-5 - Read the selected editor text in high contrast whatever colored it
**Value 45 · M · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

In a Windows high-contrast theme the WPF editor fills a selection with `Highlight` and draws its text with
`HighlightText`, but a token that the semantic colorizer draws (a call such as `print`, `require`, a link)
keeps its own color above the selection foreground and reads poorly on the fill. The Avalonia editor still
draws its high-contrast selection as a 40 percent tint with the syntax colors, so keywords under it read
poorly too. Both were seen under the Night Sky theme in the live check of the samples.

Done when, under a high-contrast theme, every selected token reads at 4.5:1 against the selection fill in both
bindings, and outside high contrast the selection keeps the syntax colors.

### PATH-2 - Order file names as the file managers do
**Value 45 · S · feature · Nickelony.Toolkit.LocalPaths**

`FileTreeSource` and `FileListTracker` order names with `StringComparison.OrdinalIgnoreCase`, so `file10.txt`
sorts before `file2.txt`, where Windows Explorer and the Finder show `file2.txt` first. A comparer in
`Nickelony.Toolkit.LocalPaths` would compare runs of digits by their value and the rest by the case rule of
the platform, as Tomb Editor's `NaturalComparer` does, and the file tree and the file picker would use it.

Done when the comparer orders numbered, padded, mixed-case and Unicode names as Explorer does, with tests, and
the file tree and the file picker of both sample heads use it.

### EDITOR-227 - Follow heading anchors and relative links, and load images, in rendered Markdown
**Value 40 · M · feature · Nickelony.CodeKit.Markdown**

Rendered Markdown follows a link whose scheme the options allow and shows a placeholder for an image. A
`#heading` link scrolls to the heading inside the rendered document by GitHub's slug rule, a relative link
resolves against the folder of the document, and an image loads through a host resolver, the open folder by
default, instead of the placeholder.

Done when the sample's README preview follows a heading link and a relative link and shows an image in both
bindings, and a resolver that refuses an image leaves the placeholder.

### EDITOR-228 - Resolve simple conflicts by word and join changes across the panes of a diff
**Value 40 · L · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

The merge view resolves a conflict only by taking one side, and the diff panes show their changes side by side
with no visual link. Word-level resolution takes a conflict whose sides change different words of a line
(Passenger `ThreeWayMerge.ResolveSimply`); bands join each change across the panes; the side editors of the
merge view scroll level; find works inside a diff; and a command jumps from a change to the source file.

Done when a conflict whose sides change different words resolves with one command in both bindings, the bands
follow the panes as they scroll, and jump to source opens the file at the change.

### THEMING-2 - Key the look values that code still holds, and add hover and focus keys
**Value 40 · M · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

Some look values sit in code where no key or style reaches them: the opacities and the gap of
`CompletionItemAdapter`, the local gray background of the Avalonia toolbar separator in
`CommandSurfaceEmitter`, the margin and the assistant background of the internal `ChatMessageElement`, the 0.5
opacity of a disabled button in the find bar and the change review panel, and the 0.5 of
`DiagnosticTagColorizerUnnecessaryOpacity`. No row of a list has a hover key and no input a focus key, and
`ChangeReviewPanelButtonBackgroundHover` covers pressed as well. A WPF host that follows Windows high contrast
merges and removes the Dark dictionaries of each package by hand; a helper that follows
`SystemParameters.HighContrast` for every referenced package would do it once.

Done when each value above reads a key with entries in every variant, the new hover, pressed and focus keys
exist in both engines, and a WPF sample switches into and out of high contrast through the helper.

### CONTROLS-2 - A floating toolbox over a native viewport
**Value 40 · M · feature · a new WPF package**

WPF content cannot draw over a native surface that an `HwndHost` embeds, such as a Direct3D viewport, so a tool
panel over a 3D view needs a window of its own that follows the viewport. Tomb Editor's `FloatingToolbox` is a
popup with a drag grip that holds its position in viewport coordinates, shows while the viewport is visible,
and follows the owner window as it moves. The control would follow the controls of CONTROLS-1, with theme keys
for the grip and the frame.

Depends on CONTROLS-1.

Done when the toolbox stays over an embedded native surface in the WPF sample head while the window moves,
resizes and minimizes, and its position survives a restart through the host's state.

### TREELIST-8 - Follow a move that replaces a file, and copy unsaved text, in the document-store bridge
**Value 35 · M · feature · Nickelony.CodeKit.Documents.Views.TreeList**

`DocumentWritableFileTreeFileSystem` re-keys and closes the documents of a move and a delete, but a move that replaces an item is plain
disk work. The document of the moved file stays under its old path with no file, and the document of the replaced file waits for the
reload of a changed file. A copy of a file with an open document reads the disk, so the copy lacks the unsaved text. Close the document
of the replaced item and re-key the moved one, as the resource operations of a language-server edit do, and let a copy take the unsaved
text of its source.

Done when a move that replaces a file leaves one document at the new path and none at the old one, and a copy of a file with unsaved text
holds that text.

### THEMING-3 - Close the guard and document gaps of the lookless surface
**Value 35 · S · test · Nickelony.Repository.Tests**

The state guard of `LooklessParityGuardTests` reads the WPF triggers into Avalonia only, so an Avalonia
pseudo-class with no WPF state (the `:move`, `:copy` and `:link` of the drop hint, which no theme selects)
passes unchecked, and the Classic check reads only `Color` attributes. An allow-list row says AvaloniaEdit
builds no completion tooltip, though AvaloniaEdit 12 shows the description in its own
`CompletionTipContentControl` that no key styles (the gap itself is EDITOR-110). The key table of the theming
guide omits the find matches, the diff and merge tints and the diagnostic tag colorizer, and its guard checks
only the surfaces it already lists; three readmes lack the high-contrast rule, and the guide repeats the 1.35
line-height ratio that `EditorSurface` owns.

Done when the state guard reads both directions, the Classic check reads every value kind, the allow-list
reason is true, and the guide and readmes list every key and the high-contrast rule once.

## Plan for 1.4

Startup, allocation and file-system edges that no host has asked for yet, and test hygiene.

### CLIENT-32 - `System.Text.Json` source generation
**Value 40 · L · perf · Nickelony.Lsp.Protocol**

Adopt source generation for the built-in payload types and converters (trimming/AOT + startup).
`LspSerialization` in `Nickelony.Lsp.Protocol` builds every serializer option set of the protocol messages, so a generated
context joins the options there, chained before the reflection resolver, because `ForPayloads()` serves hosts that copy it
for payloads of their own and the client sends anonymous objects through the untyped send.

Done when the built-in payload types serialize through a source-generated `JsonSerializerContext` and write the JSON they
write today, a payload of a host's own type still serializes through the same options, covered by the protocol suite.

### CLIENT-54 - Run the disposal budget of the client on its clock
**Value 30 · S · tests · Nickelony.Lsp.Client**

`LanguageServerClientOptions.TimeProvider` carries the clock of the probe, the shutdown and exit waits, the initialize
timeout and the hang report, but the disposal budget of the whole client still runs on a `Stopwatch` and the
`Task.WaitAsync` of `BackgroundTaskObserver`, and the wait for the startup gate is a `SemaphoreSlim` wait with a timeout.
A test of `ClientTeardown` that exhausts the budget therefore waits in real time.

Done when `ClientLifetime`, `ClientTeardown` and `BackgroundTaskObserver` measure the budget on the clock of the options,
the wait for the startup gate is bounded on that clock too, and the budget tests of the client advance a fake clock.

### PROVIDER-36 - Offer a snapshot tracker that skips the content fingerprint
**Value 30 · M · perf · Nickelony.Lsp.Provider**

A recovery capture reuses the fingerprint of an unchanged file, but the first capture and every applied change still
open each file and hash it (`FileSnapshotWalker.ReadFileEntry`), and the snapshot delta compares whole
entries, fingerprint included. A host that accepts a weaker comparison could take a tracker that compares timestamp and
length alone and never opens a file.

A weaker comparison changes which rewrites a host sees: a same-length rewrite within one file-system timestamp tick goes
unseen. The option is therefore opt-in, taken through a new constructor overload, and the default keeps today's
comparison.

A timestamp-and-length comparison is sound only when the captured and applied entries stay comparable. The apply path
fingerprints its entries today, but under the option an entry it stored without a fingerprint would compare unequal to a
later full capture of unchanged content, which reports a spurious `didChangeWatchedFiles`. The delta must therefore keep
the two kinds comparable, either by reusing verified hashes on the apply path and the first capture, which the
recovery capture already does, or by giving each path a capture generation alongside its fingerprint.

Done when the delta under the option compares timestamp and length for an entry without a fingerprint, and the default
comparison is unchanged, covered by a test.

### WS-30 - Cheaper file stamps
**Value 30 · M · perf · Nickelony.CodeKit.Documents**

An mtime+size fast path for `FileStamp` would skip the SHA-256 hash while the last-write time and the length are
unchanged. It is an opt-in `LocalDocumentFileSystem` option and never the default, because `FileStamp` is a public
record struct whose remarks promise that a rewrite that keeps the previous last-write time still differs through
`ContentHash`, and a default fast path would break that promise. A hash-free mode with documented weaker conflict
detection would also spare hosts a decorator, but it needs an answer for `ReplacementStateUnknown` classification
when the content hash is absent.

A save-as shows the cost: it captures the source and, for a second path, the destination before it reports content
that the target encoding cannot hold, because the documented failure order puts a stale source and an existing
destination first. Encoding the content ahead of the captures saves no hash and spends an encode in the cases the
captures reject, so only cheaper captures shorten that path.

### PROVIDER-71 - Keep the tracked version of a document from wrapping
**Value 25 · S · design · Nickelony.Lsp.Provider**

`LanguageServerFeatureProviderOptions.InitialDocumentVersion` accepts every value up to `int.MaxValue`, and each change of a
document adds 1 to its tracked version in `TrackedDocumentState`, so a document that starts near `int.MaxValue` wraps to a
negative version after a few changes. The version fences of the diagnostics and the semantic tokens then reject every payload of
that document. An upper bound on the option would reject a value that the published option accepts, so the change makes the
tracked version saturate or fail closed at `int.MaxValue`.

Done when a document that starts at the largest accepted initial version keeps a version that never decreases across more
changes than a session can send.

### CORE-5 - Retire the complexity probes of `TestMeasurements`
**Value 25 · S · perf/test · Repository**

`tests/TestSupport/TestMeasurements.cs` times two input sizes in a test and fails on a ratio, which a loaded machine
can disturb. `QuoteRunBenchmarks` and `TextSnapshotBenchmarks` in `benchmarks/` show the same scaling for the
comment scanner and the snapshot line table without gating a build. The completion window sizing probe has no
benchmark, because it needs a WPF host.

Done when no complexity probe remains in `TestMeasurements.cs`, and each scaling claim it pinned is either a
benchmark or a deterministic test.

### WS-2 - Windows/macOS alias canonicalization
**Value 25 · M · feature · Nickelony.CodeKit.Documents**

8.3 short names and NFC/NFD spellings still produce a second tracked document for one file, because the identity is the
`DocumentUri` of the normalized path, which `LocalPath` documents as keeping its casing and as not Unicode-normalized.
An optional alias normalization profile would ride a new member of `DocumentIdentityPolicy`, off by default.

### V2-10 - Fold the call order of the provider into the document lanes
**Value 25 · L · refactor · Nickelony.Lsp.Provider**

The synchronizer's calls (open, update, close, save, rename) take a place in `CallOrderTracker` when they are
called. An open and an update wait for the connection before they join their document's lane in
`DocumentOperationScheduler`, while a close, a save and a rename do not, so without the place an open and a close
called in that order could join the lane close first, and the server would get the close of a document it never
opened. The lanes keep the order from the moment a call joins them, so each path has two order structures.
Joining the lane when the call is made would leave one, but the connection wait cannot move into the lane: a
restart replay queues lane operations under the start lock, and an operation that waits on that lock deadlocks
its own lane (`MirroredDocumentSynchronizer.OpenDocumentAsync` documents it). Decide first how a lane entry waits
for the connection without that deadlock, and whether such an entry holds back a request on the same document.

Done when the lanes alone order the calls of a path, `CallOrderTracker` is deleted, and the ordering tests of
the synchronizer pass unchanged.

### PROVIDER-74 - Keep the label of a server request and its typed method in step
**Value 20 · S · design · Nickelony.Lsp.Provider**

Each of the `ServerRequest.Create` calls of the provider names an `LspMethodNames` constant for the log lines of the runner, beside the
typed method of `LanguageServerClientExtensions` that already sends that constant. A pair that drifts, such as a copy of a provider with the
wrong constant, labels the log lines of the runner wrongly and breaks nothing else. The typed methods are named `Request{Name}Async` for the
constant they send, so a guard can read each call and the body of its method and fail on a pair that differs, or the label can come from the
method name.

Done when a copy of a provider with the wrong constant fails a test, and a call site names its method once.

### CORE-30 - Bound the score matrix of a very long label
**Value 20 · S · perf · Nickelony.Toolkit.FuzzyMatching**

A label of several thousand characters costs a score matrix that grows to `FuzzyMatcher.MaxCellCount` cells,
rented from the shared array pool for each candidate that holds the query as a subsequence. The ranker already
scores each candidate once and sorts only the best candidates, so only such labels remain expensive. A lower matrix
bound or a label length cap in the ranker would limit the cost, and no benchmark in the repository measures a list
of long labels.

Done when a benchmark over long labels decides whether a bound or a cap lands, with the parity suites unchanged.

### PATH-1 - Read a Unix file name that starts with a backslash
**Value 20 · S · design · Nickelony.Toolkit.LocalPaths**

On Unix a file name may contain a backslash. `FileUriConversion.FromPath` writes it as `%5C`, but `TryGetPath`
refuses a root-level name that starts with a backslash, because `NormalizeLocalPath` counts a leading
backslash as the start of a UNC path. Decide the separator rule per platform in `NormalizeLocalPath`, so that
a Unix backslash stays a name character, and cover the round trip of a name with a leading, inner and trailing
backslash on the Linux leg of the CI job. Additive.

Done when `TryGetPath(FromPath(p))` returns `p` for such names on Unix, and the Windows behavior is unchanged.

### INTEL-10 - Outline builder child snapshot ownership
**Value 15 · S · perf · Nickelony.CodeKit.LanguageFeatures.Controllers**

Grouped outlines materialize group children twice (the builder fills a `List` and `DocumentSymbol` copies it
into a read-only snapshot). An ownership-taking overload or constructor would remove one array copy per group. It has to be
public, because the builder is in `LanguageFeatures.Controllers`, `DocumentSymbol` is in `LanguageFeatures`, and
`InternalsVisibleTo` names test assemblies only.

## Waiting on a trigger

Entries that stay open until a measurement, a host report or an upstream change calls for them; each names its
trigger.

### V2-11 - A plugin host package
**Value 50 · XL · design · Nickelony.Toolkit (new package)**

Trigger: a host that offers plugins.

A host that offers plugins needs a manifest (id, version, the range of this library it supports, activation events
and the contributions), discovery from folders, an `AssemblyLoadContext` per plugin that shares the Toolkit, CodeKit
and Lsp assemblies from the default context, activation on first use, and a context whose registry calls each
return a handle, so deactivating a plugin removes all it added. WPF and Avalonia types keep a collectible load
context alive, so a plugin is removed by a restart, or runs out of process over JSON-RPC. The registries take
contributions additively once the catalog event is typed; a contributor tag on `CommandDescriptor` lets a host
deny plugin commands to agents.

Done when a sample plugin folder adds a command, a key binding and a localized title to both samples, and
removing it removes them after a restart.

### REPO-43 - Confirm the macOS and X11 halves of the window, shell and menu helpers
**Value 45 · M · tests · Repository**

Trigger: a Mac and an X11 session to run the samples on.

The command menus with the macOS native menu, the login-shell environment of `Subprocess`, and the attention
request and window fit of `Nickelony.Toolkit.Windowing` are built and tested on Windows, with fakes for the
Unix paths. A macOS run of the Avalonia sample must show the platform menu bar with no in-window menu, plain
titles, a key gesture beside each single-stroke binding and a dimmed unavailable item with its reason. Started
from the Finder, `LoginShellEnvironmentReader.IsNeeded` is true and the read `PATH` holds the folders of the
terminal, so a language server is found by its bare name; started from a terminal it reads `NotNeeded`. The
attention request bounces the Dock, and on X11 it sets the urgency hint.

Done when a macOS run and an X11 run show each of these, or each failure is fixed.

### CLIENT-16 - Diagnostics delivery measurement
**Value 40 · M · perf · measurement-gated · Nickelony.Lsp.Client**

Trigger: a profile of a 10k-diagnostic burst and of a large solution.

Whole-set diagnostic materialization per drain cycle is unmeasured at large workspace sizes. Profile a 10k-diagnostic burst before choosing
between incremental delivery and batching.

The pull has a second cost that the same profile can show. `DiagnosticsPullCoordinator` pulls every identifier that the server lists for a
document on each refresh, all at once, and applies each report as it arrives, so the quick sources show first. The Roslyn server also lists
the project-wide source `NonLocal`, which in a large project answers a change long after the rest, and every refresh asks it again.
Passenger pulls the sources of the document alone as the user types and the project-wide source in a pass of its own
(`DiagnosticPull.Own` and `DiagnosticPull.ProjectWide`, in `src/Passenger.Lsp/DiagnosticPull.cs`). A schedule per source would be a
new init-only option or a hook of the profile, so it adds to the surface and breaks nothing.

Done when a profile of a 10k-diagnostic burst decides between incremental delivery and batching, and a profile of a large solution decides
whether the project-wide source needs a pull schedule of its own.

### EDITOR-163 - Rescan the brackets of an edit without reading the whole document
**Value 35 · L · perf · measurement-gated · Nickelony.CodeKit.Editor.Wpf/Avalonia**

Trigger: a host raises `MaxTextLength`, or reports typing latency in a large file.

`BracketPairColorizer` copies `TextDocument.Text` and runs `BracketOperations.Scan` over all of it on each edit while pair
coloring or match highlighting is on. `BracketScanBenchmarks` puts one scan at 2.4 ms and 513 KB for 197,000 characters and at
11.9 ms and 2,049 KB for a megabyte, on the UI thread. The colorizer's `MaxTextLength` default of 200,000 bounds that cost; a
host that raises it pays it per keystroke. The shape is to keep the token list with a checkpoint at the start of some lines
whose scanner state is plain code (the state needs the open-bracket stack), rescan from the checkpoint before the first
changed offset, and stop where the new state equals the old one at the same line, shifting the later tokens by the edit's
length difference. `CommentScanner` is a `ref struct` over one span, so the checkpoint needs its state exposed.

Done when an edit in the middle of a megabyte document costs time in proportion to the edited lines plus the later tokens'
shift, covered by a test that compares the incremental tokens with `BracketOperations.Scan` after random edits, and
`MaxTextLength` can rise without a per-keystroke cost that grows with the document.

### KEYS-35 - Add a tier to the dispatcher chain at run time
**Value 35 · S · feature · Nickelony.Toolkit.KeyBindings**

Trigger: a host that offers plugins (V2-11).

`KeyBindingDispatcherChain` takes its dispatchers once, in its constructor, so a plugin that wants a chord while
its own state holds, and the host's command on the same chord otherwise, cannot join the chain after it is built.
A tier whose command cannot run lets the stroke fall through, so a tier of the plugin's own catalog gives it the
chord without a conflict. The chain is a sealed class, so `Add` returning a handle that removes the tier is
additive. The order of a plugin tier against the host's tiers needs one stated rule, such as host tiers first.

Done when a tier added at run time takes a chord whose host tier cannot run, its removal restores the host's
command, and the guide states the order rule.

### CORE-2 - Stateful backward search for `FindReplaceOperations`
**Value 30 · S · perf · trigger-gated · Nickelony.CodeKit.Editor**

Trigger: the next find and replace feature, or a host that steps through matches backward.

`FindPreviousMatch` rescans the document prefix and materializes matches on every call. Hosts that navigate matches in reverse repeatedly
(Tomb's find/replace view) should cache one `FindAllMatches` enumeration or consume a stateful search helper. Revisit with the next
find/replace feature.

### EDITOR-1 - Code-action document text copy
**Value 30 · M · perf · measurement-gated · Nickelony.CodeKit.LanguageFeatures.Controllers**

Trigger: a measurement on a large document, or a host report of large-file typing latency.

`CodeActionSelection` carries a document snapshot, so a settled request whose builder reads no text copies
nothing. A builder that builds a `CodeActionRequest` reads the text with `GetText`, which copies the whole
document once per settled request because `CodeActionRequest.DocumentText` is a string. A one-off measurement
on a real `TextDocument`, not reproducible in the repository, puts the copy at ~2x the UTF-16 size (24.4 MB
and 7.0 ms over 100,000 lines).

The copy is negligible below ~1 MB. `CodeActionRequest` keeps `string DocumentText`; a
snapshot member is a new init-only property beside it, added once a measurement on a large document shows the
copy matters or a host reports large-file typing latency.

Done when a measurement decides the snapshot member, and a builder that sets it copies no document text,
covered by a test.

### TREELIST-10 - Let a screen reader announce the focused row of the Avalonia list
**Value 30 · L · platform · Nickelony.Toolkit.TreeList**

Trigger: Avalonia gives a peer a way to raise a focus change, or the owner decides the focus model.

The Avalonia list keeps the input focus on itself, so UI Automation names the list as the focused element and a screen reader hears of a
row through its selection only. Avalonia 12 names as the focused element the peer of the control that holds the input focus
(`WindowBaseAutomationPeer.GetFocus`), forwards no change of `HasKeyboardFocus` to UI Automation, and gives a peer no member that raises
a focus change, so no peer can offer the focused row. Moving the input focus onto the element of the focused row would, at the cost of a
focus model in which those elements are reused as the list scrolls. Decide that model, or wait for a focus hook in Avalonia.

Done when moving the focus with the arrow keys in the Avalonia sample raises a UI Automation focus change that names the row.

### CORE-7 - Snapshot span access + resolver typing path
**Value 25 · L · perf · measurement-gated · Nickelony.CodeKit.Text**

Trigger: a profile of the auto-closing resolver and a strategy for each snapshot implementation.

A span accessor on `ITextSnapshot` and a clamped caret threaded through the auto-closing resolver are the
hot-path items. `TextDocumentSnapshot` cannot answer a span without materializing the whole document text, so
the change needs a profile (`AutoClosingBenchmarks` measures the resolver) and a per-implementation strategy before promotion; it would otherwise regress
first-keystroke cost on large files. The accessor takes a default implementation over `GetText`, or goes on a
sibling interface a snapshot opts into, so an existing implementer compiles unchanged.

Passenger's snapshot shows the shape: a read into a span and a chunk visitor, a line walk through one pooled
block with no string per line (`LineWalk`), and one forward pass for many offsets. Its rope does not transfer,
so `TextDocumentSnapshot` would read through the engine's own text source instead of building the whole text.

### EDITOR-47 - Viewport-priority tokenization
**Value 25 · L · perf · trigger-gated · Nickelony.CodeKit.TextMate**

Trigger: a host reports visible latency on large freshly opened documents.

Coloring follows the model's background pass in document order, so a region scrolled into view can stay base-styled until the pass reaches
it. Prioritizing the viewport needs a scheduler change in TextMateSharp (`ForceTokenization` must not race the tokenizer thread); revisit if
a host reports visible latency on large freshly opened documents.

### CLIENT-49 - Read a protocol range without a `JsonDocument`
**Value 20 · S · perf · measurement-gated · Nickelony.Lsp.Protocol**

Trigger: a profile of a 5,000-item completion list that shows the range reads.

`RangePayloadJsonConverter.Read` parses each range into a `JsonDocument` before it reads the two positions.
`CompletionTextEditPayloadJsonConverter` parses its text edit into a document of its own and deserializes the
range from that element, so each text-edit range of a completion list is parsed again in two nested converters.
A forward read of `start` and `end` on the `Utf8JsonReader` keeps the same errors without the document. Trigger: a profile of a 5,000-item completion list
that shows the range reads.

Done when the converter reads forward-only, the malformed-range rows of the protocol suite still fail with
`JsonException`, and a measurement shows the gain.

### ABS-6 - Measure the full-text-per-request hand-off
**Value 20 · S · perf · measurement-gated · Nickelony.CodeKit.LanguageFeatures**

Trigger: a measurement of the copy cost on a large document.

Every request carries the authoritative document text. Measure the copy cost for large documents before
considering any snapshot/version alternative. The request records keep `string DocumentText`, so a snapshot
alternative would be a new init-only property beside it.

Done when a measurement of the copy cost on a large document decides whether a snapshot alternative is needed.

### CORE-1 - `IncrementalLineStateCache` span-based transition delegate
**Value 20 · M · perf · blocked · Nickelony.CodeKit.Editor**

Trigger: CORE-7 lands (blocked).

Every transitioned line materializes a `string` for the `Func<string, TState, TState>` delegate. A measurement,
which `LineStateCacheBenchmarks.FullScan` reproduces, found that a full scan allocates
~2.8 B per char (~1.4x the document's UTF-16 size) in per-line substrings: 11.4 MB and 5.5-6.7 ms over 100,000
lines. An offset-only walk allocates nothing. A transition delegate over `ReadOnlySpan<char>` would remove the
allocations.

It takes a differently named static factory and not a constructor overload, because a lambda with
inferred parameter types binds to both delegate types, so an overload beside the string one makes the call site
of every such lambda ambiguous (CS0121). It is blocked on CORE-7: it needs an `ITextSnapshot` span/text accessor,
and the AvalonEdit `TextDocumentSnapshot` cannot answer one without materializing the whole document.

Done when a span-delegate factory exists beside the unchanged string constructor, and a test shows that a full
scan through it allocates no per-line string.

### WS-4 - Async local file-system I/O
**Value 20 · S · perf · watch · Nickelony.CodeKit.Documents**

Trigger: a host that targets remote shares.

`LocalDocumentFileSystem` uses synchronous `System.IO` probes (`File.Exists`, `Directory.Exists`,
`File.Move`) inside task-returning members; on slow network shares this can block pool threads. Revisit when a
host targets remote shares. `File.Move` has no async counterpart, so the pass moves the blocking calls off the
caller's thread inside the same members, and the seam keeps its signatures and results. The remarks of
`MoveDirectoryAsync` and `DeleteDirectoryAsync` say that the returned task may complete synchronously, so the pass is
a plain change of those members with no option.

### WS-65 - Measure the pending-edits check that runs on each keystroke
**Value 20 · S · perf · measurement-gated · Nickelony.CodeKit.Documents.Views**

Trigger: a measurement on a large document.

`DocumentTextViewBase.HasPendingEdits` reads the whole text of the editor and compares it with the synchronized text, and
the typing path asks it for each change. Measure the cost on a large document, and keep a dirty flag, or compare the
lengths first, if it shows.

Done when a measurement on a large document decides whether the check needs a dirty flag.

### EDITOR-44 - Snapshot through a document snapshot plus line ranges
**Value 20 · L · perf · trigger-gated · Nickelony.CodeKit.TextMate**

Trigger: a host reports snapshot memory pressure on very large documents.

The line list keeps a full copy of every line text so the tokenizer thread never reads the UI-thread document; the established
AvaloniaEdit.TextMate integration stores per-line ranges and reads text through `TextDocument.CreateSnapshot()`, avoiding the extra full
copy at the cost of per-read allocations. Worth revisiting only if a host reports snapshot memory pressure on very large documents.

### EDITOR-60 - Lighter Markdown code-block presenter
**Value 20 · M · perf · watch · Nickelony.CodeKit.Markdown**

Trigger: a host that renders many code blocks and measures the cost.

`MarkdownCodeBlockFactory` instantiates a full editor control (an AvalonEdit or AvaloniaEdit `TextEditor`) per code block,
inside a non-virtualized `BlockUIContainer` on WPF and as a child of the panel on Avalonia.
Consider lazy materialization, which keeps the editor a host receives, or a lighter
presenter, which changes it and is therefore an opt-in option whose default keeps the editor.

### EDITOR-79 - `DocumentLineStateCache` incremental line map
**Value 20 · M · perf · watch · Nickelony.CodeKit.Editor.Wpf/Avalonia**

Trigger: large-document typing shows the line-state recompute.

Avoid re-splitting snapshot text by maintaining an incremental line map (as `UnsavedChangesTracker` does). The materialization cost (a
snapshot line read forces a full text copy once per recomputing burst) is documented on the type and pinned with a deletion-burst test, but
the incremental line map stays open here.

### EDITOR-162 - Let a long row of an inline review block scroll into view
**Value 20 · M · feature · trigger-gated · Nickelony.CodeKit.Editor.Wpf/Avalonia**

Trigger: a host whose review rows outgrow the viewport, or EDITOR-208.

`ReviewBlockGenerator` draws the rows of a block in a zero-width canvas, so the block adds no width to the line it stands on and
the text of that line does not move. A removed or proposed line that is wider than the viewport therefore adds nothing to the
horizontal scroll extent, and the part beyond the viewport stays out of reach unless another line of the document scrolls the
editor that far. The extent follows the width of the visual line, so a wider tint cannot reach it. The shapes are to wrap a long
row over several row heights, or to give the line a width that the block alone accounts for.

Done when a row that is wider than the viewport has its whole text reachable, covered by a test on both engines.

### PROC-1 - Descendant lifetime binding on POSIX
**Value 20 · L · platform · trigger-gated · Nickelony.Toolkit.Subprocess**

Trigger: a host that runs a tool with detached descendants on Linux or macOS and needs its output at once.

`ProcessRunnerOptions.EndDescendantsWithRun` ends the descendants of a run on Windows through a job object of the
run's own and has no effect on Linux and macOS, where a detached descendant outlives the run and holds the redirected
pipes. A guaranteed reap there takes a process group of the run's own, which `Process.Start` cannot set, so the runner
would launch through a helper that calls `setsid`. Trigger: a host that runs a tool with detached descendants on
Linux or macOS and needs the output of the run at once.

Done when a grandchild started by a run with the option set ends with that run on Linux and macOS, covered by a test
on each.

### CLIENT-50 - One coalescing stage for published diagnostics
**Value 15 · M · refactor · trigger-gated · Nickelony.Lsp.Client**

Trigger: a change that touches diagnostics delivery.

A published diagnostics payload is coalesced three times on the same document key: `DiagnosticsCoalescer` keeps
the newest per connection generation and document, `ServerMessageDispatcher` keeps the newest per document, and
`SequentialDiagnosticsSubscriberSet` keeps the newest per document for each subscriber. The dispatcher already
drops a stale generation when it delivers, through `QueuedDiagnostics.DeliverPending`, so the coalescer looks
redundant, while it costs a stage of `ClientTeardown` and a drain of `ServerMessageRouter.IsDrained`. Its drain
and the teardown order make the removal a concurrency change, so it waits for a change that touches diagnostics
delivery.

Done when `DiagnosticsCoalescer` is deleted, a stale generation is still dropped, and the diagnostics and
teardown suites pass unchanged.

### PROVIDER-14 - Nested-root ownership index
**Value 15 · S · perf · trigger-gated · Nickelony.Lsp.Provider**

Trigger: host configurations with many roots.

Forwarding and snapshot application resolve the owning scope by scanning every root per path. A prefix index would keep that flat per path
if host configurations grow many roots.

### PROVIDER-15 - Event-raising handler isolation
**Value 15 · M · refactor · trigger-gated · Nickelony.Lsp.Provider**

Trigger: a change that touches one of the raise paths.

`ProviderEvents.Raise` and the sequential subscriptions of the client each catch a throwing subscriber and log
it, and the client also isolates a throwing logger callback. `ProjectDiagnosticsSource` and
`CommandRunner.Ran` loop over the invocation list and contain each subscriber with
`CallbackContainment.TryRun`, the shared home for the catch in `Nickelony.Toolkit.AsyncCoordination`. Add an
additive `RaiseEach` there over a handler, its sender, its arguments, a fault report and an optional stop
test, so the loop has one home as well. The attached-document forwarder of `Nickelony.CodeKit.Documents.Views`
rethrows each fault on the dispatcher, which a fault report can do, so it can use the helper. The two delivery
models differ, because the provider raises synchronously and stops at a handler boundary once it is disposed,
while the client queues one drain per subscriber, so the move waits for a change that touches one of the raise
paths.

### CORE-3 - `RegexCache` eviction policy or removal
**Value 15 · S · perf · measurement-gated · Nickelony.CodeKit.Editor**

Trigger: a measured pattern-churn report (`RegexCacheBenchmarks`).

Insertion-ordered (FIFO) eviction is deterministic and lock-free on hits, but a burst of distinct patterns can
evict a working set that is then re-parsed. An LRU or segmented policy needs a measured pattern-churn report
first (`RegexCacheBenchmarks` measures it); the cache currently stays at or below 64 entries. If the cache becomes a maintenance burden, add a
caller-supplied regex factory seam and delete the cache.

### CORE-16 - Bookmark cross-process coordination
**Value 15 · M · feature · trigger-gated · Nickelony.CodeKit.Editor**

Trigger: a host asks for it.

Two processes that save the bookmarks of one workspace are not fully coordinated. `BookmarkWorkspaceStore` publishes
through `WorkspaceStateStore.UpdateAsync`, which compares the state file with the bytes it read immediately before the
publish and reads again when they differ, so a save by another process is kept unless it lands between that comparison
and the replace of the file, where it is lost.

`BookmarkSidecarStore` has no comparison: a save that finds the
destination held open without sharing fails, and otherwise the last save wins. A lock file or a named mutex would close
both windows; defer it until a host asks for it. A lock changes what a save writes and when it fails, so it is an
opt-in init-only option of the store and not an optional parameter, whose default keeps today's saves.

Done when two processes that save bookmarks of one workspace with the option lose no entry, shown by a test that runs
both against one state file.

### EDITOR-7 - `UnsavedChangesTracker` document-sized diff reads
**Value 15 · M · perf · watch · Nickelony.CodeKit.Editor.Wpf/Avalonia**

Trigger: large-document typing shows marker latency.

The line view updates incrementally, but each finished document update still runs `LineDiffer` over the whole line list once
(~2.8 ms average for 20k-line random-edit probes, and about 150 ms for a 4,000-line batch of indentation edits). Re-open if
large-document typing shows marker latency; a dirty-region diff is the eventual shape.

### EDITOR-29 - Optional document cache
**Value 15 · M · perf · measurement-gated · Nickelony.CodeKit.Markdown**

Trigger: a host re-renders identical content and a measurement shows the cost.

Every entry point re-parses and re-builds the document. Hosts that re-render identical content could benefit from a small bounded cache
keyed by content identity plus theme and options identity. Measure first.

### EDITOR-49 - Paint-path closure allocations
**Value 15 · S · perf · measurement-gated · Nickelony.CodeKit.TextMate**

Trigger: profiling shows paint cost on pathological lines.

`TextMateColorizer.ColorizeLine` allocates one `Action<VisualLineElement>` closure per token per
repaint (`ChangeLinePart(..., element => ApplyStyle(element, style))`). AvalonEdit's own transformers use the
same pattern, so replace it with a reusable applier per resolved style only if profiling shows paint cost on
pathological lines.

### V2-8 - Share the sequential delivery and the keyed operation lanes
**Value 15 · L · refactor · Nickelony.Lsp.Provider**

Trigger: a second consumer of the sequential delivery or the keyed lanes.

`Lsp.Client` delivers server messages per subscriber on a drain worker, and `Lsp.Provider` serializes
operations per document in `DocumentOperationScheduler`. Both are internal and generic in shape. Extract them
when a second consumer appears; the move is not breaking because the types are internal.

Done when a Toolkit leaf holds one of them and two packages use it.

### CORE-18 - Text `ReadOnlySpan<char>` identifier overload
**Value 10 · S · perf · trigger-gated · Nickelony.CodeKit.Text**

Trigger: the host expansion loop grows, or profiling justifies it.

Add the span overload when the host expansion loop grows or profiling justifies it.

### WS-26 - Remaining peer-copy allocations
**Value 10 · S · perf · trigger-gated · Nickelony.CodeKit.Documents.Views**

Trigger: a hot host profile that shows the copies.

`ViewTracker.GetPeers` still copies for each phase of a delete (blocking check, guard capture, sweep, report) and once
per document of a directory delete and a directory rename. Capture once per operation if a hot host profile shows it.

### EDITOR-16 - Indexed tracked-closing-text lookup
**Value 10 · S · perf · watch · Nickelony.CodeKit.Editor.Wpf/Avalonia**

Trigger: a document with tens of thousands of tracked pairs shows keystroke latency.

`AutoClosingInsertionTracker` (used by `AutoClosingService`) records one anchor per inserted closing
text. A probe tests the newest entry first, and otherwise retires every entry whose text is gone from its
anchor and scans the rest newest-first. Revisit with an offset index or aged pruning only if a document with
tens of thousands of tracked pairs ever shows keystroke latency.

### EDITOR-34 - Highlighting-name scan
**Value 10 · S · perf · measurement-gated · Nickelony.CodeKit.Markdown**

Trigger: a host renders many unresolved-language blocks and measures the cost.

`FindDefinitionByName` linear-scans the registered definitions for definitions AvalonEdit's case-sensitive name lookup misses. Negligible
per code block; add a cache only if a host renders many unresolved-language blocks and measures the cost.

### EDITOR-39 - Code-block pre-measure cost
**Value 10 · S · perf · trigger-gated · Nickelony.CodeKit.Markdown**

Trigger: a host feeds pathological single-line code.

`MarkdownCodeBlockFactory.CreateCodeBlockElement` lays out the editor's text view at creation to pin the
clamped height, and a single extremely long wrapped line is fully formatted by that measure. Measure lazily,
keeping the clamped height a host sees, if a host feeds pathological single-line code; a cap on the measured
height changes that height, so it would be an opt-in option whose default keeps today's measure.

### INTEL-7 - Collection snapshot allocation policy
**Value 10 · S · perf · measurement-gated · Nickelony.CodeKit.LanguageFeatures**

Trigger: a semantic-token hot-path measurement.

`CollectionSnapshots.Capture` keeps the defensive `Array.AsReadOnly([..])` wrapper (two allocations per
populated collection) while helpers return caller-owned lists. Revisit with a measurement on the
semantic-token hot path.

### INTEL-9 - `SemanticToken` modifier allocation
**Value 10 · S · perf · measurement-gated · Nickelony.CodeKit.LanguageFeatures**

Trigger: a semantic-token hot-path measurement.

`CaptureModifiers` builds a `List<string>`, dedups it with `List.Contains`, and wraps it in a
`ReadOnlyCollection<string>` per modifiered token. Revisit with a semantic-token hot-path measurement; the
read-only contract must stay intact.

### INTEL-12 - `CompletionItemKind.FromIdentifier` allocation
**Value 10 · S · perf · measurement-gated · Nickelony.CodeKit.LanguageFeatures**

Trigger: a profile of a parse-heavy provider.

An unknown identifier allocates a fresh instance per call; the equality-based design makes this harmless, but a parse-heavy provider could
intern non-well-known results if profiling justifies it.

### KEYS-13 - Prefix-lookup trie for very large catalogs
**Value 10 · M · perf · measurement-gated · Nickelony.Toolkit.KeyBindings**

Trigger: a `KeyBindingServiceBenchmarks` run that shows it.

A prefix probe is a frozen-set hit, but `BindingClaimRules.HasPrefixRelationship` scans every bound chord per
proposed binding; a trie would make it O(key length). Measure it with `KeyBindingServiceBenchmarks` before
changing.

### KEYS-17 - Allocation-free dispatch
**Value 10 · S · perf · measurement-gated · Nickelony.Toolkit.KeyBindings**

Trigger: a `KeyBindingDispatchBenchmarks` run that shows it.

`KeyBindingDispatcher.Dispatch` builds a `KeyChord` for every stroke, and the `KeyChord` constructor copies the strokes.
Measure it with `KeyBindingDispatchBenchmarks` before changing a path this small.

### KEYS-18 - A lighter `Validate` dry run
**Value 10 · M · perf · measurement-gated · Nickelony.Toolkit.KeyBindings**

Trigger: a `KeyBindingServiceBenchmarks` run on a large catalog that shows it.

A proposal builds a full candidate snapshot and rebuilds the whole map set to answer a question; a structural pre-check could short-circuit
the common "the chord is free" case. Measure the dry run on a large catalog with `KeyBindingServiceBenchmarks` before changing it.

### PROC-3 - Redirected-stream thread cost
**Value 10 · S · perf · measurement-gated · Nickelony.Toolkit.Subprocess**

Trigger: a host profile that shows thread-pool starvation.

Each redirected stream parks one thread-pool thread while a quiet child runs (the runtime's synchronous pipe
redirection). `docs/SubprocessGuide.md` documents it; revisit only if a host profile shows thread-pool
starvation.

## Plan for 2.0

Changes that need a breaking change, which wait for a major version.

### EDITOR-196 - Take the pointer and typed-text factories over the editor contract
**Value 45 · L · design · Nickelony.CodeKit.LanguageFeatures.Controllers**

`CodeEditor` carries the text, the caret, the selection, the scroll, the events of those and the edit target, so the factories
that read only those take it. The factories that read the pointer or the typed text still take the engine control, because
the contract has no event for either: `HoverControllerFactory`, `CompletionControllerFactory`, `SignatureHelpControllerFactory`,
`DocumentLinkControllerFactory`, `FormattingServiceExtensions.AttachOnTypeFormatting`,
`TextAreaNavigationExtensions.AttachPointerNavigation` and `AutoClosingService`. The shape is a neutral pointer event (the
offset under the pointer, the modifiers and the button) and a typed-text event as virtual members of `CodeEditor` with default
implementations, so a derived class written before them still compiles, and the engine mapping of a point to an offset stays in
the adapter. Each controller factory then moves to `Nickelony.CodeKit.LanguageFeatures.Controllers`, and the factory of each
binding goes.

Done when each factory listed takes a `CodeEditor` and lives in an engine-free package, the observation of a typed character and
the pointer-to-offset mapping exist once in the adapter of each binding, and the shared binding tests reach the factories through
`GetCodeEditor()`.

### V2-1 - Move the stamped file operations into a Toolkit leaf
**Value 35 · L · design · Nickelony.CodeKit.Documents**

The stamp, the write, move and delete that act only while the stamp matches, and the case-only move live in
`Nickelony.CodeKit.Documents.FileSystem`. A host without a code editor that wants optimistic-concurrency file
writes cannot take them. The public result records would change package, which breaks a compiled host. Do it
if a second consumer outside the document store appears.

Done when a leaf `Nickelony.Toolkit.StampedFiles` holds them over `AtomicFiles` and `LocalPaths`, and
`Documents` adapts over it.

### V2-2 - Move the line-terminator rules and `TextFileFormat` to `TextFiles`
**Value 30 · M · design · Nickelony.CodeKit.Text**

`LineTerminatorStyle`, its detector and normalizer, and `TextFileFormat` describe a text file, yet they live
in `CodeKit.Text` and `CodeKit.Documents`. Moving them lets a host without an editor round-trip a file with
one package, but it makes `CodeKit.Text` reference a Toolkit leaf, which rewrites the tier rule that `Text`
references nothing, and moves public types.

Done when the tier rule is amended and the types live in `Nickelony.Toolkit.TextFiles`.

### V2-4 - Split `CommandKit` and `QuickPick` into families of their own
**Value 20 · L · design · Nickelony.Toolkit**

If a brand or a repository split calls for it, the command runner, the key bindings and the quick pick leave
the `Toolkit` family, which renames their packages and namespaces and rewrites the guard tables. Do it only
with a reason beyond placement, because the family rule already places these packages.

Done when the packages carry the new ids and the old ids are retired through the retirement route of the
evolution policy.
