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
[evolution policy](docs/ArchitectureEvolutionGuide.md#evolution-after-publication). Each of them adds public surface in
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

`docs/CommandsAgentBridgeGuide.md` says that a relay exits when every connection is in use, which holds for a Windows pipe;
a Unix socket queues the connection, so a ninth relay there may wait for a session instead, and
`AnAgentBeyondTheLimit_WaitsUntilASessionEnds` runs on Windows only for that reason.

Done when the `linux` job passes on a push and the guide states what a ninth relay does on Unix.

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
`FileWatchFailed`. Two failures of the native watchers need a check there too, as PROVIDER-59 describes. A Linux user whose inotify watches
are used up gets a watcher error that does not say how to raise the limit. On macOS the FSEvents queue drops changes without an error when
a few hundred arrive within a second, so the tree stays stale and nothing detects it. Passenger names `fs.inotify.max_user_watches` and the
command that raises it (`src/Passenger.Workspace/FolderWatching.cs`), and lists the folders again after 256 changes within one second
(`src/Passenger.App/Workspace/WatchedTree.cs`).

Done when a drive on Linux with the inotify limit set low shows the failure naming the setting, and a drive on macOS that writes a few hundred
files at once shows the tree listing them.

### REPO-37 - Run the documentation pass over the comments and pages
**Value 45 · XL · docs · Repository**

AGENTS.md "Documentation" and `docs/DocStyleGuide.md` state the rules, and the tree does not follow them yet.
`DocumentationReportTests` lists the runs past a length aim, counted in words, and the text that still says
"a person" for "the user". `SummaryReportTests` lists the summaries that repeat the name of their member and
the summaries that open as the signature does.

Done when:

- Every public and protected member of a library project has a `<summary>`, an `<inheritdoc/>` or an
  `<include>` that states what its name does not.
- The term report and the opening report list no hit, and their checks move into `DocumentationGuardTests` and
  `DocumentCommentGuardTests` as guards that fail.
- Each run, page and readme that the reports list past an aim has been read, and each one left past its aim
  holds only facts that its signature and its guide do not carry.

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
`DefaultPathComparison` of `LanguageServerFeatureProviderOptions.IdentityPolicy`, whatever volumes the policy declares, while the
documents, the lanes, the roots and the store's folder operations read the volume that holds each path. Below a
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

Done when a sample starts a session against a real debug adapter in each sample head, stops at a breakpoint set in
the margin, shows the call stack and the variables of the stopped frame, steps, and ends the session cleanly.

### PROC-10 - Stream the output of a run and pipe one process into another
**Value 60 · M · feature · Nickelony.Toolkit.Subprocess**

A run hands back its output only when the process ends. A host that shows a build log or a task live, or that
feeds one tool into another, writes its own loop around `Process` today. CliWrap offers both, and a host that
picks CliWrap for them loses the job-object and watchdog guards.

Done when:
- a run raises its output lines while the process runs, as events and as an `IAsyncEnumerable` of lines, with
  stdout and stderr kept apart;
- one run's output can be piped into the input of another, under the same guards;
- the Subprocess guide shows both;
- canceling a streamed or piped run stops it as the Subprocess guide says for a canceled run.

### EDITORCONFIG-1 - Measure the cost of building the globs of a read
**Value 30 · S · perf · Nickelony.Toolkit.EditorConfig**

`EditorConfigReader.Read` caches nothing, so each call parses every `.editorconfig` file up the tree and builds a
non-backtracking regex for every section of every file. A save pass over many files, or a format of a folder, repeats
that for each file. The construction of that engine costs more than a backtracking regex, and nothing has measured it.

Done when a benchmark reads a deep tree of files with a few dozen sections, a cache that is keyed by the folder, the
file stamp and the case rule is built only if the measurement misses a budget that the entry sets, and the numbers
are recorded in the editorconfig guide.

### PROC-11 - Send the Windows stop from a helper process, so the host never attaches to a console
**Value 45 · M · platform · Nickelony.Toolkit.Subprocess**

The graceful stop of a Windows console child attaches the host to the console of the child, so the host receives the
event it sends. A handler answers it, and what is left is observed behavior that the system does not document: an event
that the console dispatches late, or a Ctrl+Break that a tool forwards, can still find the default handler and end the
host with its unsaved documents. The attach also drops the console handlers that the host registered, swaps its standard
handles, makes a process start wait for a lock, and needs a thirty-second window that nothing verifies.

The pattern of `windows-kill` removes all of that: a small helper process attaches to the console of the child, ignores
Ctrl+C itself and generates the event, and the host never attaches. The cost is an executable in the package for each
architecture, which antivirus heuristics can flag because it sends control events to another process, and a launch
of about thirty milliseconds for each stop.

Done when:
- a stop sends the event through the helper, and the host never attaches to a console, calls `SetConsoleCtrlHandler` or
  waits on a lock;
- a host with a console can send the stop too, because the helper has the console and not the host;
- the helper is internal, its package size and the reaction of a common antivirus are recorded in the Subprocess guide, and
  the in-process path and its remarks are deleted.

### PROC-12 - Read the macOS process table through libproc
**Value 30 · S · platform · Nickelony.Toolkit.Subprocess**

The macOS listing of the descendants of a stopped process runs `ps`, which can fail to fork in a fork-heavy build and
prints its start time as a local time that depends on the locale and the clock. `proc_listallpids` and `proc_pidinfo` with
`PROC_PIDTBSDINFO`, which .NET itself uses on macOS, give the parent and the start time in seconds and microseconds with no
process spawned.

Done when the listing reads libproc, the call of `ps` and the locale and time-zone remarks are gone, and the order of two
start times no longer depends on the clock.

### DIFF-1 - Write and apply a unified diff, and diff by character
**Value 55 · M · feature · Nickelony.Toolkit.TextDiff**

The differ finds moved blocks within a time budget and stages hunks, which DiffPlex does not. But it cannot
write the unified format that people paste and share, read a patch, or apply one. Nor can it compare two lines
character by character.

Done when:
- a diff writes as unified text that `git apply` accepts;
- a unified patch reads back into hunks and applies to a text, with a result that names the hunks that did not
  apply;
- a character mode sits beside the line and word modes;
- tests compare the written output with git's for the same inputs.

### KEYS-50 - Follow the key names of the keyboard layout with the layout
**Value 55 · M · feature · Nickelony.Toolkit.KeyBindings**

`KeyLayoutSource.ReadKeyNames` is a snapshot of one thread, and `KeyBindingServiceOptions.DisplayTextFormatter` is
fixed when the service is created, so a host that wants the words of the keyboard after a layout switch writes a
formatter that swaps its inner formatter on `Changed`, and calls `ReloadAsync`. The names ride on the `KeyLayout` that
the source publishes instead, as an optional member that is empty for a layout that carries none, and a display
profile opts into them, so the formatter reads them from the `KeyLayout` that the service already passes to
`GetDisplayText`. A layout switch then re-renders through the existing subscription with no host code, and the parser
reads the same names. It adds a member and an option, and breaks nothing.

Done when a sample on Windows switches its layout from German to US and its shortcut text changes with no wrapper
formatter and no reload call, and the new text parses back.

### COLOR-3 - A hue ring, a screen eyedropper and a dialog for the color picker
**Value 50 · M · feature · Nickelony.Toolkit.ColorPicker**

The picker lays itself out as a square with sliders in a compact popup. A hue ring is a second layout of the same
model; a screen eyedropper picks the color under the pointer where the platform allows it and is absent
elsewhere; and a dialog size shows the old and the new colors side by side, as the color dialog of Windows does.

Done when each runs in both sample heads under the light, dark and high-contrast themes, and the eyedropper reports
where a platform offers none.

### EDITOR-163 - Rescan the brackets of an edit without reading the whole document
**Value 60 · L · perf · Nickelony.CodeKit.Editor.Wpf/Avalonia**

`BracketPairColorizer` copies `TextDocument.Text` and runs `BracketOperations.Scan` over all of it on each edit while pair
coloring or match highlighting is on. A scan costs about 3.5 ms for a 60 KB file and 117 ms with 2 MiB of allocation for a
2 MB file, on the UI thread, so a host that raises the colorizer's `MaxTextCharacters` default of 200,000 pays that per keystroke.
Visual Studio Code keeps its bracket pairs incrementally, at a cost in proportion to the edit. The shape is to keep the token
list with a checkpoint at the start of some lines whose scanner state is plain code (the state needs the open-bracket stack),
rescan from the checkpoint before the first changed offset, and stop where the new state equals the old one at the same
line, shifting the later tokens by the edit's length difference. `CommentScanner` is a `ref struct` over one span, so the
checkpoint needs its state exposed. The colorizer then switches to the incremental entry point.

Done when an edit in the middle of a megabyte document costs time in proportion to the edited lines plus the later tokens'
shift, covered by a test that compares the incremental tokens with `BracketOperations.Scan` after random edits, and
`MaxTextCharacters` can rise without a per-keystroke cost that grows with the document.

### EDITOR-232 - Move, select and delete by camel hump
**Value 60 · M · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

Movement by hump (`fooBarBaz` stops after `foo` and after `Bar`) is separate from the Ctrl+Left and Ctrl+Right of
the engine, which treat an identifier as one word. A caret handler per engine moves, extends the selection
and deletes by hump when the host enables it, with the boundaries that `IdentifierOperations.FindWordParts` reports
and the case conversions of `LineEditPlanner` already use.

Done when the hump movement stops at the boundaries of `fooBarBaz`, `FOO_BAR` and `HTMLParser` in every binding.

### THEMING-9 - Map the workbench colors of a Visual Studio Code theme
**Value 55 · M · feature · Nickelony.CodeKit.ColorThemes**

`ColorThemeReader` maps the editor keys of a theme file to the names of the keys of `EditorResourceKeys`, and its
`ColorTheme.EditorColors` map holds a key by name, so another package's keys join it without a new shape. The workbench keys of
a file, such as `list.activeSelectionBackground`, `tab.activeBackground`, `quickInput.background` and `button.background`,
have counterparts in the keys of the tree list, the tabs, the quick pick and the message box, and the reader ignores them
today, so an imported theme could color the whole application.

Done when an imported theme colors the tree list, the tabs, the quick pick and the message box in both sample
heads, and a test pins each mapped key.

### EDITOR-237 - Resolve embedded and injected grammars from a set the host gives
**Value 55 · M · feature · Nickelony.CodeKit.TextMate.Wpf/Avalonia**

`TextMateGrammarReader` loads one grammar file and resolves no other scope, so a Markdown fence, an HTML script or style
block and a template that embeds another language color only their own scopes, where Visual Studio Code colors the embedded
language too. A host gives a set of grammars by scope name, and the registry resolves an included scope and an injection
grammar through it.

Done when a Markdown file with a fenced `lua` block and an HTML file with a `script` block color the embedded text in both
sample heads, and a test pins the resolution of an included scope that the set lacks.

### EDITOR-236 - Fall back from a semantic token to the TextMate scopes of its type
**Value 50 · M · feature · Nickelony.CodeKit.ColorThemes**

A theme without `semanticTokenColors` leaves a semantic token unstyled, so the TextMate colors show through and a
function that the server names reads like plain text. Visual Studio Code maps a token type to TextMate scopes with
`semanticTokenScopes` and colors the token by the first scope the theme styles. `SemanticTokenStyleSet.Resolve` takes the
same map and the token theme, and a host that builds no map takes the default one of the editor.

Done when a theme with only `tokenColors` colors a function, a type and a parameter token in both sample heads, and a test
pins the map and the order of the scopes.

### COLOR-5 - Perceptual color spaces and the contrast ratio
**Value 50 · S · feature · Nickelony.Toolkit.ColorSpaces**

`ColorSpaces` converts between RGB, HSV and HSL. Hover and pressed shades made in HSL do not look evenly
spaced, and nothing can tell whether a text color is readable on its background. Colorful covers full
colorimetry. A UI kit needs less: OKLab and OKLCH, and the WCAG contrast ratio.

Done when:
- OKLab and OKLCH convert both ways with alpha;
- a lightness step in OKLCH gives the hover and pressed shades;
- the WCAG 2 contrast ratio of two colors is one call;
- the high-contrast tests of Theming check their pairs with it.

### EDITOR-299 - A minimap part that the host places apart from the marks strip
**Value 45 · M · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

`OverviewRuler` is one control in one column: the minimap sits in front of the strip of marks, so it is always next to the
text on the side where the host places the ruler, and a minimap on the left of the text would carry the strip of marks, the
viewport band and the only vertical scroll strip to the left with it. Visual Studio Code keeps the minimap on either side of
the text and the overview ruler on the right. The shape is a second element that the host places in its own column, fed
by the same ruler (the surface, the row plan, the slider and the drag stay in one place), so the strip of marks stays at the
right edge whichever side the minimap takes. `MinimapOptions` then gets a side option, an enum with `Right` as its default,
which is additive.

Done when a host can place the minimap left of the text and the strip of marks right of it, a drag of the slider and a click
in the minimap reach the whole document, and a test runs in WPF and in Avalonia.

### EDITOR-296 - Bundled grammars, a one-line install and TextMateSharp 3 for the TextMate bindings
**Value 45 · M · feature · Nickelony.CodeKit.TextMate.Wpf/Avalonia**

AvaloniaEdit.TextMate installs with one call and brings grammars and themes. Our bindings make the host
supply both, so a host starts more slowly with ours on Avalonia. TextMateSharp 3.0 replaces the native
Oniguruma wrapper with a managed regex. The range `[2.0.4, 3.0.0)` keeps us on 2.x, and no TextMateSharp type
appears in our public API, so the move is internal.

Done when:
- each binding has a one-call install that takes an optional grammar and theme set;
- an opt-in package carries the common grammars and themes;
- the bindings run on TextMateSharp 3 once it is stable, with the native wrapper gone from the package graph.

### REPO-61 - Validate each package against its published 1.0
**Value 45 · S · process · Repository**

Depends on: publication of 1.0.

The public API analyzer catches a changed signature, but not a dropped target framework, a changed
dependency, or an assembly that left a package.

Done when every package builds with `EnablePackageValidation` and `PackageValidationBaselineVersion` set to the
published 1.0.0, a deliberate break fails the build in a test branch, and the release guide names the setting.

### DRAGDROP-2 - Enable a drag from XAML alone with default list reordering
**Value 40 · M · feature · Nickelony.Toolkit.DragAndDrop**

gong-wpf-dragdrop is quick to adopt: an attached property such as `IsDragSource="True"` gives default reordering
of a list with no code behind. Ours spans trees, windows, the operating system and each UI engine, but every
adoption starts in code.

Done when:
- attached properties in each engine make an items control a drag source and a drop target;
- the defaults reorder within one list and move or copy between lists through the existing policies;
- a sample list uses them with no code behind.

### EDITOR-238 - Show the target of a link on hover in rendered Markdown
**Value 35 · S · feature · Nickelony.CodeKit.Markdown**

A link whose text names one site can lead to another, and the rendered text shows only the label. A tooltip or a status
text with the target on hover, the way a browser shows it, lets the person see where a link goes before they activate it,
and the host can turn it off.

Done when hovering a link in a hover popup and in a chat answer shows its target in both sample heads, and a test pins that
a link with no openable target shows none.

### ASYNC-1 - An async lock with cancellation, and throttle beside the debouncer
**Value 35 · S · feature · Nickelony.Toolkit.AsyncCoordination**

Hosts reach for Nito.AsyncEx for an async lock and for Rx for throttle, which runs an action at most once per
interval while calls keep coming; the debouncer waits for calls to stop.

Done when:
- an async lock takes a cancellation token and releases through `IDisposable`;
- a throttle on the UI dispatcher contract runs the first call and then at most one call per interval;
- tests cover cancellation while waiting, and a burst against the interval.

### LOC-3 - Ordinal plurals and a select form in the language files
**Value 35 · M · feature · Nickelony.Toolkit.Localization**

The localizer selects the CLDR cardinal form for a count. A language file cannot word "1st, 2nd, 3rd", and a
text whose wording depends on gender or another variant needs one key per variant in the host's code. Project
Fluent and SmartFormat offer both.

Done when:
- the reader takes the `$plural` ordinal and `$select` objects that the localization guide states, instead of skipping them;
- an ordinal call selects the CLDR ordinal form of the language;
- a select call picks a variant by a named value, with `other` as the fallback;
- the localization guide shows both, with a Polish and an English example.

### LOC-4 - Validate a plural text by the kind of its extra arguments
**Value 25 · S · feature · Nickelony.Toolkit.Localization**

`CompositeFormatValidation.ValidatePlural` fills every argument slot with an integer, so a plural text whose extra argument is a
date or a floating-point number cannot have its format specifiers judged by that kind, as `ValidateWithSamples` does for a
single format string.

Done when:
- `ValidatePluralWithSamples(PluralText, string, params object?[] samples)` validates every form with the count as `{0}` and the
  samples from `{1}`;
- a test pins a date specifier that passes with a date sample and is refused with the integer count form;
- the localization guide names it beside `ValidatePlural`.

### THEMING-10 - Read `tokenColors` given as the path of a theme file
**Value 30 · S · feature · Nickelony.CodeKit.ColorThemes**

`"tokenColors": "<path>"` ends the whole read with an issue and loses the editor colors with it, where Visual Studio Code
loads the JSON theme file that the path names. The reader resolves the path against the folder of the file, as it does an
`include`, and reports a path that cannot be read as an issue at the member.

Done when a theme whose `tokenColors` is a path reads with the rules of the named file and a test pins a missing file and a
cycle.

### EDITOR-271 - Keep the code-block actions of a whole-message render in the chat transcript
**Value 30 · S · feature · Nickelony.CodeKit.Markdown.Wpf/Avalonia**

A chat message whose text holds a footnote or a link reference definition is rendered as one document when it completes, because a
reference resolves only in the document that holds its definition. That render shows each code block without the insert, propose and
copy buttons that the blocks of a streamed render have. The whole-message render keeps the blocks' hooks by giving each code block of
the model the same actions as `ChatCodeBlockHooks` gives the streamed ones, so a message with a footnote loses nothing it had while it
streamed.

Done when a completed message with a footnote and a fenced block shows the buttons of its hooks in both sample heads, and a test in
each binding pins that the buttons call the hooks with the block's code.

### EDITOR-297 - Count a definition inside a list item that the list indents past three spaces
**Value 25 · S · fix · Nickelony.CodeKit.Chat**

`StreamedMarkdown.HasDefinitions` tells a view that a message defines a link reference or a footnote, so the view
renders the whole text as one document after the message completes. The check of a definition line refuses any line
that is indented four or more spaces, so a real definition inside a list item whose content starts at column 4 or
later, such as one under `1.  item`, never sets the flag, and a reference to it stays unresolved in the blocks that
render alone. The case is rare in chat text, and no host has reported it. The fix reads the content column of the open
list item and counts a line that is indented by that column plus at most three spaces.

Done when a message with a definition under `1.  item` sets `HasDefinitions`, a line indented by four spaces outside a
list item leaves `HasDefinitions` false, and a test pins each.

### THEMING-12 - Raise `Changed` from the Avalonia `MotionPreference` when the Windows setting changes
**Value 20 · S · feature · Nickelony.Toolkit.Theming.Avalonia**

The WPF `MotionPreference` raises `Changed` when the person turns animations off in Windows, and the Avalonia one raises it
only when the host sets its override, so a running animation keeps going until the host asks again.

Done when changing the setting in Windows raises `Changed` once in the Avalonia sample head, and the WPF and Avalonia heads raise it
when the person changes the setting.

### THEMING-11 - Read a `.tmTheme` property list as a token theme
**Value 20 · M · feature · Nickelony.CodeKit.ColorThemes**

Visual Studio Code loads a `.tmTheme` file as a token theme, and many themes ship only in that form. The reader parses the
property list into the same token rules as `tokenColors`, so such a theme imports as a `ColorTheme` with the default editor
colors of its kind, and a path in `tokenColors` can name one.

Done when a `.tmTheme` file imports with its rules in both sample heads and a test pins its scope selectors and font styles.

### EDITOR-234 - Mark letters that imitate Latin letters
**Value 55 · M · feature · Nickelony.CodeKit.Editor**

A letter of another script that looks like a Latin one, such as the Cyrillic `а` in place of `a`, makes an
identifier read as another. A new `CharacterMarkKind` with an option of its own in `CharacterMarkOptions`, off by
default, marks it from a table of letters and the Latin letters they imitate, which the package carries as data from
the Unicode confusables list. A letter common in a locale that the host names is exempt, because Visual Studio Code
found that without that rule every Cyrillic string of a Russian program is marked.

Done when the kind marks a confusable letter in an identifier, leaves a host's locale letters alone, and draws in
every binding.

### EDITOR-291 - Let a host exempt characters from the character marks
**Value 35 · S · feature · Nickelony.CodeKit.Editor**

`CharacterMarkOptions` enables or disables whole kinds, and a host cannot leave one character alone. A zero-width
joiner or non-joiner between two characters that it joins, as in an emoji or an Indic sequence, is replaced by a box
under the default options, which breaks the glyph. The options gain an allow-list of characters, as the
`allowedCharacters` setting of Visual Studio Code has, and the scan leaves a joiner between two joinable characters
unmarked. The table also gains U+200E, U+200F, U+061C and U+00AD.

Done when an emoji joiner sequence in a string draws whole under the default options, a character on the list is
unmarked, and the four added characters are marked.

### EDITOR-292 - Expose the Avalonia editor to UI Automation through a text pattern
**Value 60 · L · feature · Nickelony.CodeKit.Editor.Avalonia**

The WPF editor exposes a document with value, text and scroll patterns, and the Avalonia editor exposes nothing:
UI Automation lists the tab with no document or edit element, so a screen reader and a test client can neither read
nor set the text of an Avalonia document. The peer is missing in AvaloniaEdit, so the binding supplies one that
reports the text and the lines of the document, the caret, the selection and the visible range, and raises the events
that a text change and a caret move make.

Done when a UI Automation client reads the text, the caret and the selection of an Avalonia editor in the sample, a
test reads them from the peer, and a caret move raises a text selection change.

### EDITOR-293 - Let a client invoke a row of the lists and a sticky heading
**Value 40 · M · feature · Nickelony.CodeKit.Editor, Nickelony.CodeKit.LanguageFeatures**

The Problems, References and Hierarchy rows offer only a selection pattern to UI Automation, and selecting one
navigates nowhere, so a client cannot activate a row the way a double click does. The Hierarchy rows spell expansion as
`[-]` and `[+]` text instead of an expand and collapse pattern, and the headings of the sticky scroll strip cannot be
invoked at all. Each of these gets an invoke pattern that does what its click does, and the Hierarchy rows an expand
and collapse pattern with the state of the node.

Done when a client invokes a Problems, References or Hierarchy row and a sticky heading and the editor navigates to it,
expands and collapses a Hierarchy row, and a test pins each pattern in the WPF and Avalonia bindings.

### WS-69 - Leave online-only files alone in a search of many files
**Value 45 · S · platform · Nickelony.Toolkit.FileSearch**

`Nickelony.Toolkit.FileSearch` reads each file it searches, so a search over a synced folder downloads every
online-only file of the folder. The walkers already recognize the recall-on-data-access attribute. A search skips
such a file by default and reports how many it skipped, and an option lets the host read them.

Done when a search over a synced folder in the synced-folder test category downloads nothing and reports the
skipped files, and the option reads them.

### TREELIST-13 - A solution view: named groups of project folders in one tree
**Value 72 · L · feature · Nickelony.Toolkit.TreeList.Files**

`FileTreeSource` lists the files below one root folder. Visual Studio's Solution Explorer shows a solution as
one tree: the solution at the top, solution folders that exist only in the solution file, a node per project,
and below each project the folders and files of the project's folder, without `bin` and `obj`. A host that is not a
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

`SolutionViewSpikeTests` builds this view from the public members of the package and fixes how it composes.
The source keys a row by project and path, so one file in two projects has two rows. It follows the file
operation service itself and tells each project source which folders changed, because a `FileTreeSource` that
followed the service for each project would report every move wherever it went. It keeps one `FileTreePolicy`
for each project over one service and gives each the drop request of its own target row. When several roots
hold the new path of a moved item, the project of the drop target receives it. The type of this entry replaces
those tests.

Done when the samples show the repository's `Nickelony.slnx` as a solution tree in each sample head, and a structure
that a host builds without a solution file, with two projects in named groups, in the same view.

### TREELIST-19 - Error and Warning decoration kinds
**Value 45 · S · feature · Nickelony.Toolkit.TreeList**

`TreeListDecorationKind` has `None` and `Dimmed` only, so a problems source can show a count but cannot color the row of
a file with errors or warnings, and `PropagateKindToAncestors` has nothing to carry to its folders. Visual Studio Code
colors such rows (`list.errorForeground`, `list.warningForeground`) and propagates the color to the folders above. Two
new kinds, `Warning` and `Error`, ordered above `Dimmed` so the strongest wins on an ancestor, with a
`TreeListResourceKeys` text color each and a DarkUI bridge mapping, let a host such as TombIDE (`ExplorerProblemBadges`)
set the kind and `PropagateKindToAncestors` and get folder colors without its own walk; the count on folders stays the
host's. The enum already says it can grow, so this is additive.

Done when a decoration of kind `Error` on a file colors the file row and every ancestor row, and a test of the
tracker shows `Error` winning over `Warning` and `Dimmed` on a shared ancestor.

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

The same happens after every edit that settles, not only after a refresh: the answer for the new text lists its
lenses without titles, so the row of each lens collapses until its resolve returns. The line grows by a row
and shrinks by it again, so the text below the lens jumps up and back, in both sample heads. Resolving only the
lenses on show keeps the jump to the lines in view, and it does not remove it.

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

Done when the sample shows its references and its search results in the control in every binding, next and previous result move through the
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

### WATCH-2 - Rescan when a folder event arrives under a file-name filter
**Value 60 · M · feature · Nickelony.Toolkit.FileWatching**

A folder that is renamed, moved in or moved out under a file-name filter such as `*.cs` reports nothing for the files
below it, because the native event names the folder and the filter matches no folder. A host calls `RescanAsync` by hand,
which the watching guide lists under its limits; Visual Studio Code rescans the folder by itself. The supervisor would
rescan the folder when a folder event arrives that no specification matches, and dispatch the delta of the tracked
snapshot for it.

Done when a test moves a folder of matching files into and out of a watched root under a `*.cs` specification and
the changes arrive without a call of `RescanAsync`, and the limit leaves the guide.

### WATCH-3 - Notice a removed or renamed root when nothing changes below it
**Value 35 · S · feature · Nickelony.Toolkit.FileWatching**

A watcher checks that its root exists when a batch arrives, so a root that is removed or renamed while nothing changes
below it is noticed only at the next change. A timer on the debounce interval that checks the root while the watcher is
active would report it at once, at the cost of one folder probe for each tick.

Done when a test renames the root of an idle watcher and the failure callback runs without a change, and the cost of
the probe is stated in the guide.

### WS-70 - Send will-save from the save path of the document views
**Value 55 · M · feature · Nickelony.CodeKit.Documents.Views**

A host that keeps its documents in a `DocumentViewCoordinator` hands the provider to a `DocumentSynchronizer`,
which reports each commit as a save through `IDocumentSynchronizationTarget.MarkDocumentSaved` and never calls
`IWillSaveTarget`. A server's `textDocument/willSaveWaitUntil`, such as format on save, therefore never
runs for such a host unless it wires the call by hand. `IWillSaveTarget` and `DocumentSaveReason` sit beside
`IDocumentSynchronizationTarget`, so the save path can drive them with a type test. It needs a hook before
the write, which `AttachedDocumentChangeKind` lacks: the commit calls `WillSaveDocumentAsync` with the
text it is about to write and the `DocumentSaveReason` of its cause (a command, the autosave delay or the
loss of focus), applies the returned edit to the document, and writes the result. A target that does not
implement the contract, or a server that answers late, leaves the write as it is.

Done when a test commits a document through a coordinator over a target that answers an edit, and the file on
disk holds the edited text and the target saw the kind of the cause.

### KEYS-38 - Match a character stroke by the symbol that the press types
**Value 45 · M · feature · Nickelony.Toolkit.KeyBindings**

A character stroke names a key, not a symbol: `Ctrl+Slash` is the key that the platform calls `Slash`, which on Windows is
the `#` key of a German layout, and the user who wants the symbol `/` reaches it through Shift or AltGr on that layout. A third kind of
stroke names the symbol that the press types, so `Ctrl+/` follows the layout that types a slash and fires on the press whose
`KeySymbol` or translated character is that symbol, whatever key and modifier produce it. The kind joins the text form, the document form and
the conflict rule of [`docs/KeyPositionDesign.md`](docs/KeyPositionDesign.md), and the key binding editor can capture it.

Done when a binding by symbol fires on the layouts that type the symbol by different keys, tests simulate
such layouts, the settings round-trip the form and the sample binds one.

### SETTINGS-1 - Keep the comments and the layout of a settings file on a save
**Value 45 · L · feature · Nickelony.Toolkit.Settings**

A save of `JsonSettingsStore` writes the form of the document, so a comment in a file that the serializer lets the store
read is lost on the next save, and so is the layout of a hand edit. Visual Studio Code edits `settings.json` in place
with the JSONC `modify` function and keeps both. The store edits only the properties whose value changed, in the text of
the file it last read, and falls back to writing the document when the text no longer parses.

Done when a save over a file with line comments, block comments and trailing commas changes only the edited properties,
a three-way merge keeps the comments of the other writer, and the guide no longer states the loss.

### INTEL-60 - Show the tooltip of an inlay hint on hover and run the command of a label part
**Value 45 · M · feature · Nickelony.CodeKit.LanguageFeatures.Wpf/Avalonia**

Visual Studio Code resolves the tooltip of an inlay hint when the pointer rests on it and shows it, and it runs the
command of a label part on a click, which is how a hint that names a type goes to that type. `InlayHintGenerator`
draws no tooltip, and `InlayHintController.ResolveAsync` has no caller in the bindings, so a host hit-tests
`InlayHintGenerator.Hints` and resolves a hint by hand. An `InlayHint` carries its label as one string, so a label
part with a command has no place in the model either.

Done when a test with a provider that implements `IInlayHintResolver` hovers a hint in each editor binding and sees its
tooltip resolved once and shown, a click on a label part that carries a command runs it through a callback of the
factory, and the sample shows both.

### INTEL-61 - Run the command of an inline completion after it is accepted
**Value 30 · S · feature · Nickelony.CodeKit.LanguageFeatures, Nickelony.Lsp.Provider**

A language server can attach a command to an inline completion, which a client runs after it inserts the suggestion.
`InlineCompletionItemPayload.Command` reads and writes it, but `InlineCompletionProvider` maps only the text and the
range, so `InlineCompletionItem` has no place for it and an accepted suggestion never runs it. `InlineCompletionItem`
carries the command, the provider maps it from the payload, and the controller runs it after an accept through the
command runner of the host, as `CompletionItemAdapter` does for `CompletionItem.Command`.

Done when an accepted inline completion whose item carries a command runs it through the runner of the host, an item
without one runs nothing, and a test pins both.

### UNDO-2 - Name a history for people in a refusal message
**Value 55 · S · feature · Nickelony.Toolkit.Undo**

A refusal names the history that blocks a step by its key, so a host that keys its histories by a document URI,
a tree or a level shows `'file:///c:/work/a.lua'` or the type name of the key to the user. `UndoTrackerOptions`
takes a formatter from a key to a display name, and the messages of `UndoResult` and the escapes of a refused step
use it, so a host that has a title for each context gets the messages in those titles.

Done when a refusal that names a history of the sample shows the file name, a test sets a formatter and reads the
name in `Message`, and a tracker without a formatter keeps today's text.

### UNDO-3 - Say in an UndoResult whether the step was dropped
**Value 50 · S · feature · Nickelony.Toolkit.Undo**

A refusal keeps a blocked step and drops an obsolete one, and `UndoResult` carries the message of both alike, so a
host that shows "Undo refused" cannot tell the user whether pressing it again can ever work. The result gains a
flag for a step that left the history, and the command result and the status line of the sample read it.

Done when each refusal sets the flag from what the history did, a test pins a blocked and an obsolete refusal, and
the sample says that the step is gone.

### UNDO-4 - Check a redo of a tree operation before it moves anything
**Value 40 · S · design · Nickelony.Toolkit.FileOperations**

`FileOperationUndoEntry` has a check for the undo and none for the redo, so the redo of a move of several items onto a
name that was taken since runs, stops after a step and sets a barrier, where the undo answers blocked before it changes
anything. The redo reads the destination names first and answers blocked with the name that is taken.

Done when the redo of a move whose second destination was taken meanwhile is refused with that name and leaves every
item where it is, and the steps of the entry stay on the redo list.

### UNDO-5 - Report the size of the mirror, text and files entries
**Value 40 · S · perf · Nickelony.CodeKit.Documents.Views**

`UndoHistoryOptions.MaxEstimatedBytes` counts `EstimatedBytes`, and the mirror entry of an editor, the text entry of a
document and the files entry of a workspace edit report none, so a history of large documents is bounded by its depth alone
and a few steps of a megabyte file hold the memory of many. Each entry reports the size of the text it holds: the two
snapshots of a mirror entry share their structure, so the entry reports what it adds, and the files entry reports the
content it keeps for the files it changes.

Done when a history with a byte budget drops the oldest entries of a large document, tests pin the estimate of each of
the three entries, and the sample sets no budget.

### UNDO-6 - Refuse a step whose check throws instead of failing it
**Value 35 · S · design · Nickelony.Toolkit.Undo**

A check that throws ends the run as `Failed`, drops the step and records a barrier in every history it was on, although a
check changes nothing. A check that cannot read a file because the disk is not ready would end the history of the
document. The run refuses with the message of the exception and keeps the step, as it does for a blocked check, and
reports the fault to the tracker.

Done when a throwing check leaves the step on its list with a refusal that carries the message, and a test pins the
fault report.

### CLIENT-61 - Round-trip a strict real server in the real-process tests
**Value 35 · M · test · Nickelony.Lsp.Client**

The real-process tests run a fake server that this repository wrote, so a server that is strict about the wire shape
(a tower-lsp server such as Biome or Deno rejects a `params` member on `shutdown` and `exit`) shows its first
disagreement to a host and not to a test. A test that starts a strict real server, runs the handshake, one request
and the stop, pins the interop of the wire.

Done when the real-process tests start such a server where one is installed, skip with the reason where none is,
and pass the handshake, one request, the graceful `shutdown` and `exit`, and a restart.

### CLIENT-62 - Wait for the queued disposal of a failed session before a fixed-port restart connects
**Value 30 · S · design · Nickelony.Lsp.Client**

Suspected and not reproduced. `StartupCoordinator` disposes a session inline only when it detaches the session itself. After a
JSON-RPC disconnect that left the process alive, the detached session waits in the queue of `FailedSessionDisposer`,
so a restart through `TcpLanguageServerTransport.Launch` can begin while the old server still holds its fixed port during
the exit grace. The restart then waits, bounded, for `QueuedDisposalTask` before the transport connects.

Done when a test with a server that holds a fixed port through its exit grace shows the restart connecting to the new
server, or a measurement shows the race cannot occur and the entry is deleted.

### WINDOW-3 - Verify the WPF fit on monitors of different DPI
**Value 35 · S · platform · Nickelony.Toolkit.Windowing.Wpf**

`FitToScreens` creates the window handle at the DPI of the primary monitor and then places it with `SetWindowPos`
at the saved pixel size. A move onto a monitor of another DPI may send `WM_DPICHANGED`, which WPF answers with a
suggested, rescaled size, so the size that a host saved on a secondary monitor could drift at each start. The
drift has not been reproduced, because it needs two monitors of different DPI.

Done when a drive on such hardware saves the bounds of a window on the secondary monitor, restarts it three
times and reads the same size each time, or a second `SetWindowPos` of the size after the DPI change fixes the drift.

### MSGBOX-4 - Copy the text of a message box on Ctrl+C
**Value 30 · S · feature · Nickelony.Toolkit.MessageBox**

The Win32 message box copies its caption, text and buttons to the clipboard on Ctrl+C, and the box of this
package does not. Ctrl+C on a box that holds the focus puts the same text on the clipboard in WPF and Avalonia, and a
host that shows a prompt with an input leaves the keys of the input alone.

Done when Ctrl+C copies the caption, the text and the button captions in the window and the overlay presentation of
WPF and Avalonia, and a focused input still copies its own selection.

### DOCKING-20 - Name the dock tabs, the auto-hide anchors and the tab close buttons for assistive technology
**Value 40 · M · feature · Nickelony.Toolkit.Docking.AvalonDock.Wpf, Nickelony.Toolkit.Docking.Dock.Avalonia**

UI Automation reads the tool tabs of AvalonDock as `AvalonDock.Layout.LayoutAnchorable`, its auto-hide anchors as
`AvalonDock.Controls.LayoutAnchorControl`, and the tab close buttons of Dock.Avalonia as
`Avalonia.Controls.Shapes.Path`. The templates belong to the two docking libraries, and the adapter names only the
document tabs of AvalonDock, through a style. A style of the adapter for the tool tabs and the anchors, and a name for the
close button in the Dock.Avalonia template, give each tab and each button the title of its panel, such as "Close Explorer".

Done when each tab, anchor and close button reads its title through UI Automation in the WPF and the Avalonia sample, and
a test reads each name from the peer.

### THEMING-20 - Let the selection of the Avalonia quick pick and tree list follow the accent of the host
**Value 35 · S · feature · Nickelony.Toolkit.QuickPick.Avalonia, Nickelony.Toolkit.TreeList.Avalonia**

The selected row of the quick pick uses a fixed blue in the light and dark themes, and the Fluent controls of the same
window follow the system accent, so a window with a red accent shows a blue palette selection beside red tabs and
headers. The explorer panel of the dark theme is a fixed `#252526` beside an editor that takes its color from the
theme of the host. A key that names the accent, which a host maps to its own accent or leaves at the fixed color, keeps
a host without Fluent readable.

Done when a window with a custom accent shows the palette selection in that accent, a window without the accent
keys shows the fixed colors, and both are pinned by a test.

### DRAGDROP-1 - Announce the drop hint through a live region
**Value 30 · M · feature · Nickelony.Toolkit.DragAndDrop**

The hint beside the pointer and the refusal text are drawn only, so a screen reader hears neither the reason a drop
is refused nor the effect a drop would have. A live region on the hint of the indicator raises a UI Automation
notification when the text changes, in WPF and Avalonia, without moving the focus.

Done when a UI Automation client listening during a drag receives the text of the hint of a refusal and of an
accepted drop in both sample heads.

### UNDO-7 - Remove the histories that GetOrCreateHistory made for files that were never opened
**Value 30 · S · perf · Nickelony.CodeKit.Documents.Views**

`DocumentHistoryTracker.GetOrCreateHistory` creates a history for each file that a workspace edit touches or a host asks about,
and one that no view ever opened keeps no entry and stays in the tracker for the life of the host. A history that holds
nothing and has no recorder is removed when the operation that asked for it ends.

Done when an edit over a thousand files that no view opens leaves no empty history behind, and a test pins that a history
with an entry stays.

### UNDO-8 - Join the keystrokes of a linked range into one typing run
**Value 30 · M · feature · Nickelony.CodeKit.Documents.Views.Wpf/Avalonia**

A keystroke inside the linked ranges of a snippet or a linked rename edits several places in one update, so the
recorder finds no single-character change and each keystroke is a step of its own, where plain typing is one step. The
recorder joins the updates that insert or delete the same character at the same relative place of each linked range.

Done when typing a word into a snippet placeholder with linked copies undoes in one step in every binding.

### EDITOR-263 - Move the problems of a document through an edit without two full texts
**Value 30 · M · perf · Nickelony.CodeKit.Editor**

`ProblemTracker.HandleTextChanged` builds a `TextLineMap` of the text before and of the text after each edit, so a host
materializes both full strings per keystroke, which costs about 11 ms in a 2 MB document with one problem. A move API over
the edits themselves, or over two snapshots, would map each problem through the changes and read no more of the text than
the lines the edit touches.

Done when a host feeds the edits of the editor to the tracker without building a string of the whole document, and a test
compares the moved problems with those of `HandleTextChanged` after random edits.

### EDITOR-250 - Step through earlier queries in the query box of the find bar
**Value 30 · S · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

The query box of the find bar keeps no history, so a person who wants an earlier query types it again. Up and Down
in the query box step through the queries the bar has run, as the find widget of Visual Studio Code does, from a
bounded list that the bar keeps for as long as it lives, and a step past the newest query returns the text that was
being typed.

Done when Up and Down step through the earlier queries and back in the WPF and Avalonia bindings, a query that is
already the newest enters the list once, and the list holds no more than its bound.

### UNDO-9 - Drop or generate the API sketch of the undo design note
**Value 25 · S · docs · Nickelony.Toolkit.Undo**

Section 7 of `docs/UndoHistoryIntegrationDesign.md` repeats the signatures of the public surface, and each
change of the surface makes it wrong until someone edits it by hand. The section links the API reference and
the baseline files, or a guard test compares the sketch with `PublicAPI.Unshipped.txt`.

Done when no signature of the note can differ from the code without a test failing, or the note holds none.

### QUICKPICK-1 - Buttons on a quick pick row
**Value 45 · M · feature · Nickelony.Toolkit.QuickPick**

A row of the quick pick has no button, so the open editors mode cannot close a tab from its row, and the files mode
cannot remove a path from the recently opened group. A `QuickPickItem` takes buttons, each with an icon key, a
tooltip and a tag; a click raises the provider's `ButtonClickedAsync` with the item and the button, and the provider
decides whether the popup stays open and whether the list is built again. The WPF and Avalonia presenters draw the
buttons at the end of the row and keep the keyboard path through the row unchanged.

Done when the open editors mode closes a tab from its row and keeps the popup open, the files mode removes a
recently opened path from its row, and both presenters have a test that clicks a button.

### MCP-1 - Send the result of a command as structured content
**Value 45 · M · feature · Nickelony.Toolkit.Commands.Mcp**

A command that declares a result schema answers a `run_command` call as JSON text, so a client that reads the
2025-06-18 revision of the protocol sees a string and not a typed value. The descriptors of the four tools declare an
`outputSchema`, and a successful answer carries the value as `structuredContent` beside the text that older clients
read. The error answers stay text.

Done when a client that asks for the tools list reads an `outputSchema`, a successful `run_command` answer
carries `structuredContent` that validates against the schema of the command, and a client that ignores it still
reads the text.

### MCP-2 - Tell a command which agent runs it
**Value 45 · S · feature · Nickelony.Toolkit.Commands.Mcp**

The bridge knows the name that a client gave itself, and only `CommandMcpApprovalRequest.ClientName` carries it to the
host. A command that an agent runs cannot read who runs it, so `UndoCommandOptions.ResolveAuthor` has no answer, and the
steps of a person and of every agent on one server belong to one author. The bridge notes the session and the name of
the client in the flow of a run, and a member of the server reads both there, so a host answers `ResolveAuthor` from it.
Two clients can give the same name, so the session tells them apart.

Done when two clients of one server change a history through commands, each step names the client that made it, and an
undo of one client leaves the step of the other.

### EDITOR-300 - Set up the common editor features in one call
**Value 40 · M · design, feature · Nickelony.CodeKit.Editor.Wpf/Avalonia, Nickelony.CodeKit.LanguageFeatures.Wpf/Avalonia**

A host that wants the usual code editor composes each feature from its own type: the surface style, the gutter,
auto-closing, the change markers, the bookmarks and, with language features, the completion presenter. Each takes
a line or two, but together they take 20 to 30 lines over several concepts, which is the largest gap between the
readmes and a drop-in setup. A setup call over the existing types, such as `EditorSetup.Apply(editor, options)`,
would attach the common features and return an `IDisposable` that removes them, and the granular types stay for a
host that wants only a part.

The call has to make the choices a host makes now: where the bookmarks are saved, which margins it adds, and which
theme it applies. Take each default from what the editor setup of Tomb Editor writes, so the call removes code a
real host repeats, and leave a feature out when that host and the sample hosts set it up differently.
The call changes the rule of the [binding patterns guide](docs/EditorBindingPatternsGuide.md) that an all-in-one setup
is host code, so that guide changes with it.

Done when a design note in `docs/` names the parts and the defaults, the readme of each editor binding starts with
the call, disposing its result removes every part it added, and a test of each binding checks the call.

### QUICKPICK-2 - Pick several rows of a quick pick
**Value 35 · M · feature · Nickelony.Toolkit.QuickPick**

A quick pick accepts one row. A provider that offers a set, such as the files to stage or the tabs to close, has no
way to take several, and a host builds a dialog for it. A provider declares that its mode picks many, each row shows a
check box that Space toggles, and the accept call carries the picked items in the order of the list.

Done when a mode of the sample picks several rows with the keyboard and the mouse, the accept call carries the
picked items, and a provider that does not declare it behaves as before.

### COMMANDS-1 - Claim a single run by the preset target
**Value 35 · S · feature · Nickelony.Toolkit.Commands**

A single-run command turns a second run away, but the claim is keyed by the id of the descriptor, so a preset of the
command and the command itself, which run one handler, can run at the same time. The claim is keyed by
`PresetTargetId ?? Id`, so the preset and its target exclude each other, and a preset reports the command as busy
while its target runs.

Done when a test starts the target and then its preset and reads `Unavailable` for the preset, and the same with the
two swapped.

### UNDO-12 - Record a save as of the moment the file was written
**Value 35 · S · design · Nickelony.Toolkit.Undo**

`UndoHistory.MarkSaved` counts from its call, and a call during an undo or a redo counts the step that runs as the run
leaves it, because the history cannot know how far the entry has come. A host that wrote the file before the entry
changed the document reads `IsDirty` as `false` after the run, although the file holds the state before the undo. The
documentation of `MarkSaved` tells the host to wait for the run. An overload takes a mark that the host reads from the
history before it writes the file. A mark from before the run counts the step as it was then, and a mark from the time
of the run leaves the history dirty, because the file can hold a part of the change.

Done when a save whose mark was read before an undo leaves the history dirty once the undo ends and clean after its
redo, a save whose mark was read during the undo leaves it dirty in both states, and the call without a mark behaves as
before.

### COMMANDS-2 - Split the tool set of the agent bridge and the interim list of the quick pick controller
**Value 30 · S · design · Nickelony.Toolkit.Commands.Mcp, Nickelony.Toolkit.QuickPick**

`CommandMcpToolSet` holds the argument reader, the turn of the actions and the four tools in one class, and
`QuickPickController` holds six fields and three methods for the interim list of a streaming provider next to its
query and selection logic. An internal argument reader and an internal turn gate leave the tool set with the tools,
and an internal interim list leaves the controller with the query and the selection, each behind the same public
surface.

Done when each class keeps its public surface and its tests, and each of the three internal types has a test of its
own.

### UNDO-13 - Keep a capture that begins during a run from restoring a half-done state
**Value 30 · S · design · Nickelony.Toolkit.Undo**

`UndoHistory.BeginCapture` is never refused, so one that begins while another flow undoes a step at its places reads the
state that the running entry has reached by then. The undo of the captured step brings that state back, which the
document never had at rest, and the history can report it as saved. `TryBeginCapture` is refused there, and the guide
names it for a host with several flows. The history can note which run was in flight when a capture read its state, and
add no step for it after that run moved its own, as it does for a capture over which something ended. A host without
places then loses the step of every drag that begins during a run, so the work decides which loss is the smaller one.

Done when a capture that began in the middle of an undo by another flow no longer restores the half-done state, and one
that began during an undo that was refused commits its step as before.

### QUICKPICK-3 - Take the palette icon from the icon id of a command first
**Value 25 · S · feature · Nickelony.Toolkit.QuickPick.Commands**

The palette shows the icon of a command by its `Category`, while a menu shows it by `IconKey`, so a command that sets
`WithIcon` shows its icon in the menu and the category icon in the palette. The palette takes the `IconKey` of the
descriptor and falls back to the `Category`, and the icon factory of the host keeps receiving one key.

Done when a command with an icon id shows it in the palette, a command without one shows its category as before, and
a test reads the icon key of both rows.

### UNDO-10 - Create an undoable command that takes no arguments
**Value 20 · S · feature · Nickelony.Toolkit.Undo.Commands**

`UndoableCommandFactory.Create` takes an arguments type and a result type, so a command with no arguments needs a record that
holds nothing. An overload for a handler without arguments builds the same descriptor.

Done when a command with no arguments registers through the overload, runs, and records its entry in the group of the run.

### WS-71 - Create the parent folder of a commit, a save-as and a rename
**Value 15 · M · feature · Nickelony.CodeKit.Documents**

A commit, a save-as or a rename into a folder that does not exist fails with the write or move failure, because the
store never creates the folders above a path, so every host writes "create the folder, then save" by hand. VS Code
creates the missing folders. An option on the request, off by default, asks the store to create the missing
folders through `IDocumentFileSystem.CreateDirectoryAsync` before the write or the move, under the same gate and
reservation as the operation, and reports a failed creation as the failure of the operation.

Done when a save-as and a rename into a missing folder create it and succeed with the option, and fail as today
without it.

### FILES-1 - Match a glob and a device name in one place
**Value 25 · M · design · Nickelony.Toolkit.FileEnumeration**

Three matchers read glob syntax: `GitIgnoreFilter` has its own, `PathGlobFilter` calls `MatchesSimpleExpression`, and
`EditorConfigGlob` builds a `Regex`. Two checks name the reserved device names: `FileNamePolicy.ReservedDeviceName`
knows the superscript digits and `StateFileNameValidation.IsDeviceName` does not. One engine and one check would keep
the rules from drifting.

Done when one glob engine serves the three filters with their current test suites unchanged, and one device-name check
serves the file name policy and the state file names.

### PROVIDER-75 - Keep a pushed report beside a pulled one
**Value 20 · M · design · Nickelony.Lsp.Provider**

A document of a server that pulls diagnostics and also publishes them holds one cache that both paths write. The pull stores
with the tracked version, and a published payload that carries no version is dropped once a pulled report is stored, so the
pushed diagnostics never show. Visual Studio Code keeps the two in separate collections and shows both. The change keeps a
pulled and a pushed set per document and merges them in the report that the host reads.

Done when a test pulls a report and then receives a published payload without a version for the same document, and
`GetDiagnostics` lists the diagnostics of both.

### REPO-60 - Resolve the Stanza path in the benchmark child build inside a worktree
**Value 15 · S · test · benchmarks**

The BenchmarkDotNet child build cannot find the Stanza analyzer project when the benchmarks run from a git worktree,
whether `StanzaRepoRoot` arrives as a `-p:` property or as an environment variable, so a worktree can run the
benchmarks only in process. The child build takes the path from the parent build.

Done when `benchmarks/README.md` runs a benchmark from a worktree with a private Stanza copy, and the child build
resolves the analyzer project.

### DIALOGS-1 - Write the text of an editable combo box before Enter accepts a WPF dialog
**Value 20 · S · feature · Nickelony.Toolkit.Dialogs.Wpf**

`DialogFrame` tells its content that Enter is about to accept and then writes the text box that holds the keyboard focus
to its source, because a WPF text box writes its text only when it loses the focus. An editable `ComboBox` keeps its text in
an inner text box whose text is no binding, and the `Text` binding of the combo box updates on the loss of the focus too, so
a typed value that Enter accepts reaches the view model one step late. The frame finds the editable combo box that owns the
focused text box and updates the source of its `Text` binding the same way.

Done when a test types into an editable combo box whose `Text` binds to the view model, presses Enter, and the dialog
accepts with the typed text.

### DIALOGS-2 - A page of the dialogs in the samples
**Value 30 · M · feature · Nickelony.Toolkit.Dialogs.Wpf, Nickelony.Toolkit.Dialogs.Avalonia**

The samples show the message box and the modal, and no sample opens a dialog of a view model. A page per engine, over the
source that the samples share, opens a dialog with validation and a busy state in a window and in an overlay, a tool window,
a dialog that opens another, `CloseAll` for the session, and the three pickers, each from a view model through
`IDialogService`, so a host sees the whole flow and the agent bridge can drive it.

Done when both samples open each dialog from their page, the agent bridge drives a dialog to accept and to cancel, and the
guide links the page.

### FILES-2 - Refuse a link in the target folder of an archive extraction and bound its size
**Value 45 · S · feature · Nickelony.Toolkit.ArchiveExtraction**

`ArchiveExtractor` confines every entry name to the target folder, and it checks the name only. A symbolic link or a
junction that already sits in the target folder is followed, because the atomic writer publishes onto the target of
the link, so an archive can write outside the folder through a link that the folder holds. An archive that expands
to far more than its own size fills the disk, because nothing bounds the bytes an extraction writes. The path of an entry
and the trimming of a path prefix also read a name with backslashes through `Path.Combine` and `Path.GetFileName`, which
split on backslashes on Windows only, so an entry `a\b.txt` is one file on Linux and macOS and a file in a folder on
Windows.

The check of the target folder should use `LocalPath.IsFolderOrDescendantThroughLinks` (PATH-3, plan item 9.48) on the
destination of each entry. It resolves the folder and the destination, counts a destination whose links cannot be
followed as outside, and never opens a path on a volume that the folder does not name.

Done when an extraction refuses an entry whose folder or file in the target is a link, an option bounds the total
bytes and the entry count with a clear refusal, an entry path and a trim with backslashes read the same on each
platform, and a test pins each.

### FILES-4 - Tar and compressed tar in the archive extractor
**Value 40 · M · feature · Nickelony.Toolkit.ArchiveExtraction**

Depends on: FILES-2, because the "huge size claim" test needs the bound on the bytes of an extraction that FILES-2 adds.

`ArchiveExtractor` reads zip files in this version, and a host that unpacks a download from a system with another habit
meets tar, `.tar.gz` and `.tgz`, or `.tar.br`. The formats are the ones that .NET 8 has built in: `System.Formats.Tar`,
`GZipStream` and `BrotliStream`. Zstandard is not built in, so it stays out. A raw zlib, gzip or Brotli stream is no
archive, because it holds one stream and no tree of names, so it is out of scope, apart from a gzip or Brotli wrapper
around a tar.

- **Detection.** `ExtractArchivesAsync` recognizes zip and gzip by their leading bytes (`PK\x03\x04` or `PK\x05\x06`, and
  `1F 8B`), a tar by `ustar` at offset 257 or a valid header checksum, which also names a tar from before POSIX, and a
  Brotli stream by the `.br` extension or an explicit format option, because Brotli has no magic number. A file that none of
  these names stays a zip, because `ZipArchive` reads from the end and a zip with a prefix, such as a self-extracting
  executable, extracts today and keeps doing so. The zip-only wording of the type is "in this version", so the detection
  is additive.
- **Entry point.** The `TarEntry` sibling of the `ZipArchiveEntry` overload of `ExtractAsync` cannot keep the two passes
  below, because `TarReader` is forward-only and the data of an entry is valid until the reader advances, unless the entries
  are read with `copyData: true`, which buffers the whole archive in memory and defeats the size bound. The tar entry point
  is therefore a reopenable source, a `Func<CancellationToken, Stream>` that the extractor opens twice, or tar stays on
  the path overload of `ExtractArchivesAsync` alone.
- **Two passes.** The guarantee that an escaping entry extracts nothing needs a planning pass and a writing pass over a
  tar stream, so a compressed tar is decompressed twice.
- **Links.** A symbolic or hard link entry is refused by default, and an option allows a link whose target stays inside
  the folder. A Unix symlink stored in a zip is written as a regular file in this version, and the guide says so.
- **Tests.** Hostile archives pin the escape of a path, the escape of a link, a huge size claim and the long names of
  the PAX and GNU extensions.

Done when a `.tar.gz` with nested folders extracts atomically with progress, every hostile case extracts nothing, and
the guide lists the formats.

### EDITOR-294 - A sample host of the find bar
**Value 40 · M · feature · samples**

No sample implements `IFindHost`, so the scopes past the document, Find All and the replacement across documents
are seen only through the tests. A host in each sample head lists the open documents and the project, steps into
the next document that has a match, lists the results of Find All in a panel and asks before it replaces across
documents, over the source that the samples share.

Done when each sample head finds, steps and replaces across its open documents and its project, and the guide links
the sample host.

### WINDOW-4 - Close a window whose gate agreed without a stop
**Value 40 · S · fix · Nickelony.Toolkit.Windowing**

A host that calls `ConfirmAsync`, gets `true` and then calls neither `StopAsync` nor `Finish` leaves the gate busy, so
each later close of the window is canceled and the window never closes. The end of a session with nothing unsaved
marks the gate as stopped without running the stop, so `IsStopped` reads `true` for a stop that did not run.

Done when a close after an agreed question without a stop asks again or closes, `IsStopped` is `true` only after
the stop ran or the documents say what it means at the end of a session, and a test pins each.

### QUICKPICK-4 - A high-contrast pair for the hover of a quick pick row
**Value 35 · S · fix · Nickelony.Toolkit.QuickPick.Wpf, Nickelony.Toolkit.QuickPick.Avalonia**

The Classic WPF theme paints a hovered row with `ControlLightColor` under the `WindowTextColor` of the row, and
Windows pairs no such colors under high contrast, so a theme can show the text of a hovered row without contrast.
The other packages pair a hover background with a hover foreground, such as `HighlightColor` and
`HighlightTextColor`. The row list also differs between the engines in its style, and the test of the hover key
of the host passes without the mapping.

Done when a hover foreground key pairs the hover background under the Classic theme in each engine, the row list
styles match, and the hover test fails without the mapping.

### EDITOR-298 - Count a problem that a build and an analysis both report once
**Value 35 · S · feature · Nickelony.CodeKit.Editor**

`ProblemTracker` keeps the problems of a source set (a build) apart from those of a document set (an analysis), so
one problem that both report is listed and counted twice, and a host that shows one count (TombIDE
`ProblemsService`) dedupes `Entries` itself over (document, range, severity, message) and cannot use `TotalCounts`
or `ShownCounts`. A merge before the host sets the problems goes stale, because the analysis set changes with every
edit while the build set does not. An option on `ProblemTrackerOptions` that treats a source entry equal to a
document entry by that key as the same problem (the document entry wins, as it moves with edits) would make
`Groups`, `Entries` and the counts agree with no host rule.

Done when, with the option, a source set and a document set that hold one equal problem give one entry and counts of
one, an edit that moves the document entry stops the match, and the default stays as today.

### EDITOR-295 - One scope route and one step check in the find widget
**Value 30 · S · design · Nickelony.CodeKit.Editor.Wpf, Nickelony.CodeKit.Editor.Avalonia**

`LimitsToSelection` and `Scope` reach the selection scope by two routes, and `HasNext` and `HasPrevious` repeat one
check in the two directions. The docs of `FindMatches` do not say what a match limit or a timeout reports. Some
comments of the find widget name Visual Studio where they mean Visual Studio Code, the doc of the breadcrumb geometry
names no unit, and `FindScopeKindTests` checks the order of the enum members only.

Done when one route sets the selection scope, one helper answers a step in either direction, the docs name the
limit and the timeout, and the scope kind tests check what each kind lists.

### WINDOW-5 - Name the threads of the close gate options and drop the fixed delays of its tests
**Value 25 · S · test · Nickelony.Toolkit.Windowing**

The delegates of `WindowCloseGateHooks` do not say on which thread they run
([C18](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md)). `WindowCloseGateTests` waits with
`Task.Delay(20)` and polls with literal counts, against T6, and the test of the bounds of a maximized owner passes
whatever the bounds are. The doc of `Window.Owner` in the placement members does not say what a hidden owner gives.

Done when each delegate names its thread, the tests wait on a signal, the maximized owner test fails on wrong
bounds, and the owner doc names the hidden case.

### FILES-3 - Keep the recycle bin tests out of the recycle bin of the user
**Value 20 · S · test · Nickelony.Toolkit.RecycleBin**

The tests of `ShellRecycleBin` recycle real files, which stay in the recycle bin of the user who runs them. A test
that empties only the items it recycled, or a recycle bin seam that the tests observe, keeps the bin of the user as
it was.

Done when a run of the tests leaves the recycle bin of the user as it found it.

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

Done when the sample opens a zone that holds a text box below a line in every binding, the zone keeps its line through edits above it, scrolls
with it and grows when its content grows, a key moves the keyboard into the zone and Escape returns it to the line, the zone adds no line to
the document, and the guide states whether the two generators moved onto the host.

### CONTROLS-1 - The input controls that WPF lacks
**Value 70 · L · feature · new WPF packages**

WPF ships no suggestion box, no filtering combo box, no drop-down button and no placeholder text, all of which Avalonia
has built in, so each WPF host builds them by hand. Tomb Editor's DarkUI.WPF holds working versions: `AutoCompleteBox`,
`SearchableComboBox` (filters as the user types and restores the selection when a search is cleared), `DropDownButton`,
and `WatermarkService` with its adorner. WPF-only packages, as `Nickelony.Toolkit.SpacedPanels.Wpf` is WPF-only because
Avalonia's panels space their children, hold them as lookless controls that read theme keys. A package is named for the
control a reader looks for, such as `Nickelony.Toolkit.DropDownButton.Wpf`, and a control that a host always takes with
another joins that package. `DropDownButton` and the placeholder text port first; `AutoCompleteBox` and
`SearchableComboBox` serve the cases of Tomb Editor and get a design of their own before they port. One addition comes
with the port:

- **Ranking** of the suggestions and of the filtered items goes through `Nickelony.Toolkit.FuzzyMatching`, in
  place of the Levenshtein distance of DarkUI.

`SearchableComboBox` has no Avalonia counterpart, so it may gain an Avalonia half later.

Done when each control has tests over its value rules and runs in the WPF sample head under the light, dark and
high-contrast themes with keyboard alone, and a Tomb Editor branch replaces the DarkUI versions with them, the
`NumericUpDown` of `Nickelony.Toolkit.NumericUpDown.Wpf` included.

### CONTROLS-4 - Finish the gestures of the numeric up-down
**Value 30 · S · feature · Nickelony.Toolkit.NumericUpDown.Wpf**

The numeric up-down covers the keyboard, the wheel and a drag to scrub, and five gestures around them are left:

- **Escape or a right click during a scrub** restores the value that the scrub began with, as Blender does, and ends the
  scrub with a cancel that a host can tell from a completed one. `ScrubSession.StartValue` already holds the value to
  restore.
- **The numpad decimal key** writes the decimal separator of the culture of the field, so a field in a culture that writes
  a comma accepts the numpad on a keyboard layout that sends a period.
- **A format string that writes group separators**, such as `N2`, refuses every keystroke typed into the text until the user
  deletes the separators. The field strips the group separator of its culture before it reads the text when the format
  writes one, or the guide says plainly that the field reads plain numbers only.
- **The leftover delta of a smooth wheel** is dropped after a pause of about 300 ms, so half a notch that one gesture left
  does not step the value on the next.
- **The automation peer** raises property-changed events for the minimum, the maximum and the read-only state of the range
  value pattern as well as for the value.

Done when a scrub canceled by Escape leaves the value it began with and raises a cancel, a de-DE field with a period on
its numpad accepts `1,5`, an `N2` field accepts an edit of its own text, a pause drops the half notch, and a test reads the
three property-changed events of the peer and the RangeValue property-changed event of the value.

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

Done when a rename of the sample that changes several files opens the preview in every binding, unchecking an edit or a file leaves its text
unchanged after Apply while the rest applies, a created or renamed file shows as a row, and Cancel changes nothing.

### EDITOR-225 - Fold by kind, fold documentation, keep the fold state and preview a collapsed fold
**Value 55 · M · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

The folding margin collapses and expands one fold at a time. Editors also collapse to the definitions of a
file, collapse and expand every documentation comment, collapse the folds of a `FoldingRangeKind` (such as
imports) when a file opens, keep the collapsed folds of a file across sessions through the workspace state,
and show the lines a collapsed fold hides in a hover over its placeholder. Passenger does each of these in
`CodeEditor.Folding.cs`.

Done when each is a command or an option in every binding, a file reopened in a new session shows the folds it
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
code lens generator paints no backdrop, in every binding.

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
string follows the grammar's scopes in every binding, the Lua sample uses the token source, and a language
without a grammar keeps the probe.

### COLOR-2 - A color picker popup for document colors
**Value 55 · M · feature · Nickelony.CodeKit.LanguageFeatures.Wpf/Avalonia**

`DocumentColorGenerator` draws a swatch beside each color that a provider lists, and a click raises
`ColorActivated`, which the sample answers with a quick pick of the presentations. Because a `Toolkit` package
references no `CodeKit` package, the popup lives in the editor bindings: it anchors the compact picker of
`Nickelony.Toolkit.ColorPicker` to the swatch, lists the presentations that `IColorPresentationProvider` returns for
the chosen color, replaces the text of the color range in one undo group per change, and restores the opening text on
Escape.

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
fill starts at the word and not at the hint, on every engine.

### EDITOR-229 - User snippets and surround with
**Value 50 · M · feature · Nickelony.CodeKit.LanguageFeatures**

Snippets come only from a completion provider. A snippet store that a host fills, with user and language
snippets that have prefixes in the shape of the snippet files of Visual Studio Code, offers its snippets in
completion, and a surround-with command wraps the selection through `$TM_SELECTED_TEXT`. Postfix templates
stay out, because they are specific to a language.

Done when a snippet file of the sample offers its prefixes in completion in every binding, and surround with
wraps the selection and leaves the caret at the first stop.

### EDITOR-207 - Offer the choices of a snippet placeholder
**Value 45 · M · feature · Nickelony.CodeKit.LanguageFeatures.Controllers**

A choice placeholder (`${1|one,two,three|}`) inserts its first choice, and the snippet session offers no list of the
others, because `SnippetPlaceholder.Choices` reaches no popup. Visual Studio Code opens a completion list of the
choices when Tab lands on the stop, and the pick replaces the stop's text and its mirrors. The completion popup of
the bindings could list them, so the work follows the lookless restyle of that popup.

Done when Tab onto a choice stop in the sample lists its choices in every binding, a pick replaces the stop and its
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
Both extend `TaskbarProgressHandle` behind its state and fraction.

Done when the progress and each state show on the dock of macOS and on a KDE panel.

### EDITOR-226 - Problem counts above the scroll bar and annotations after a line
**Value 45 · M · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

The overview ruler marks the problems of a document, but nothing shows their counts or jumps to the next one,
and a host has no way to draw its own text after the end of a line. A strip above the scroll bar shows the
counts per severity and moves to the next problem on a click, and a host-fed annotation after a line draws its
text and opens a hover of its own. A TextMate time budget per line colors a line past it plainly, if a
measurement shows TextMateSharp does not bound a long line already.

Done when the bindings show the counts and jump through the problems, an annotation a host adds after a line
shows its hover, and a line past the TextMate budget keeps the editor responsive.

### THEMING-5 - Read the selected editor text in high contrast whatever colored it
**Value 45 · M · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

In a Windows high-contrast theme the WPF editor fills a selection with `Highlight` and draws its text with
`HighlightText`, but a token that the semantic colorizer draws (a call such as `print`, `require`, a link)
keeps its own color above the selection foreground and reads poorly on the fill. The Avalonia editor still
draws its high-contrast selection as a 40 percent tint with the syntax colors, so keywords under it read
poorly too. Both were seen under the Night Sky theme in the live check of the samples.

Done when, under a high-contrast theme, every selected token reads at 4.5:1 against the selection fill in every
binding, and outside high contrast the selection keeps the syntax colors.

### PATH-2 - Order file names as the file managers do
**Value 45 · S · feature · Nickelony.Toolkit.LocalPaths**

`FileTreeSource` and `FileListTracker` order names with `StringComparison.OrdinalIgnoreCase`, so `file10.txt`
sorts before `file2.txt`, where Windows Explorer and the Finder show `file2.txt` first. A comparer in
`Nickelony.Toolkit.LocalPaths` would compare runs of digits by their value and the rest by the case rule of
the platform, as Tomb Editor's `NaturalComparer` does, and the file tree and the file picker would use it.

Done when the comparer orders numbered, padded, mixed-case and Unicode names as Explorer does, with tests, and
the file tree and the file picker of both sample heads use it.

### PATH-4 - Examine the parts of a path without following links before the open
**Value 42 · S · feature · Nickelony.Toolkit.LocalPaths**

`LocalPath.IsFolderOrDescendantThroughLinks` refuses a path that is spelled on another drive, server or share than the
folder's, but on Windows it then opens the path, and the open follows every link on the way. A symbolic link on the
volume of the folder that points to a share is therefore followed, so the check can contact that server and
authenticate to it. Creating such a link needs the right to create symbolic links, so the hole is narrow, but a shared
folder can hold one. Other platforms have one root and refuse nothing by volume:
on macOS `/net/<host>` and on Linux an autofs mount contact a host when they are opened.

Before the open, the check would examine the existing parts of the path one by one without following links (the
attributes and the reparse data of each part), and refuse a symbolic-link target whose drive or share the gate would
refuse. The open then happens only for a path whose every link stays on the volume of the folder.

Done when a symbolic link on the folder's own volume that points to a share that the folder does not name is outside
without a connection to that share, a test with a canary pipe or a listener shows that nothing connected, a link to a
place on the folder's own volume still resolves, and the guide and the remarks of both members drop the sentence that
says a link can reach a server. Source: the PATH-3 follow-up review of 2026-11-30.

### EDITOR-227 - Follow heading anchors and relative links, and load images, in rendered Markdown
**Value 40 · M · feature · Nickelony.CodeKit.Markdown**

Rendered Markdown follows a link whose scheme the options allow and shows a placeholder for an image. A
`#heading` link scrolls to the heading inside the rendered document by GitHub's slug rule, a relative link
resolves against the folder of the document, and an image loads through a host resolver, the open folder by
default, instead of the placeholder.

Done when the sample's README preview follows a heading link and a relative link and shows an image in every
binding, and a resolver that refuses an image leaves the placeholder.

### EDITOR-228 - Resolve simple conflicts by word and join changes across the panes of a diff
**Value 40 · L · feature · Nickelony.CodeKit.Editor.Wpf/Avalonia**

The merge view resolves a conflict only by taking one side, and the diff panes show their changes side by side
with no visual link. Word-level resolution takes a conflict whose sides change different words of a line
(Passenger `ThreeWayMerge.ResolveSimply`); bands join each change across the panes; the side editors of the
merge view scroll level; find works inside a diff; and a command jumps from a change to the source file.

Done when a conflict whose sides change different words resolves with one command in every binding, the bands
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
exist in every engine, and a WPF sample switches into and out of high contrast through the helper.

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
**Value 35 · M · feature · Nickelony.CodeKit.Documents.Views.FileOperations**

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
passes unchecked, and the Classic check reads only `Color` attributes. The key table of the theming
guide omits the find matches, the diff and merge tints and the diagnostic tag colorizer, and its guard checks
only the surfaces it already lists; three readmes lack the high-contrast rule, and the guide repeats the 1.35
line-height ratio that `EditorSurface` owns.

Done when the state guard reads both directions, the Classic check reads every value kind, and the guide and
readmes list every key and the high-contrast rule once.

### REPO-46 - Show the close glyph of a document tab in the Light theme of the WPF sample
**Value 30 · S · design · Nickelony.Samples.Wpf**

The WPF sample sets `Vs2013LightTheme` on its docking manager for the Light theme, and that theme of AvalonDock draws
the close glyph of a tab for a blue active tab, so on the white selected tab of the sample the glyph is faint. The
chrome of the tab belongs to AvalonDock and its theme, and `docs/DockingGuide.md` already tells a host to check the
glyph against its tab colors, so the fault is the choice of the sample and not the adapter. The sample picks a light
theme whose glyph reads on its selected tab, or sets a glyph brush from its own keys.

Done when the close glyph of the selected and the unselected tab reads in the Light theme of the WPF sample, checked
by a capture, and the guide states which theme the sample takes.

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
comment scanner and the snapshot line table without gating a build. The completion popup sizing probe has no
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

A label of several thousand characters costs a score matrix that grows to `FuzzyMatcher.MaxCells` cells,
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

### MODAL-1 - Scope an overlay to one element or tab instead of the whole window
**Value 6 · M · feature · Nickelony.Toolkit.Modal.Wpf/Avalonia**

An overlay covers the content of its whole owner window, so a modal about one document or one tab of a docking layout
dims and disables everything else too. A host that wants the user to keep working in the other tabs while one asks a
question has no overlay host narrower than the window. The overlay would take an element as its scope, lay itself over
that element and disable only its subtree, with the stacking and the focus return of `OverlayScope` per element.

Done when a modal can be shown over one element of a window in each engine, the rest of the window stays usable, and
the tests of the stacking and the focus return run for an element scope.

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

### TEST-1 - Find the race of the refreshed code-action menu tests under a full run
**Value 30 · S · test · trigger-gated · Nickelony.CodeKit.LanguageFeatures.Wpf.Tests**

Trigger: a full `dotnet test` run that fails one of them again, or a way to reproduce the failure.

`CodeActionPresenterTests.RequestAsync_ReplacedActionsWithRefreshOpenMenu_FocusesTheFirstItemWhenItsTitleIsGone` and
`..._KeepsTheHighlightedActionByItsTitle` of the shared `Editor.LanguageFeatures.Tests` pass in a loop under CPU load,
and each failed once, one in a full solution run and one in a run of their class alone, with the focus on another item
than the title says. The suspect is the real pointer: a test in another process parks the real cursor over a spot
where the popup of this test appears, and a WPF menu item takes the keyboard focus on mouse enter, which the
activation helper of the tests does not drop for a popup. The fix removes the pointer from the test, for example by
dropping the mouse messages of the popup window as the helper does for mouse buttons, and does not widen a wait.

Done when a full run and a run with a second WPF test process that moves the cursor both pass the two tests twenty times
in a row.

### TEST-2 - Find the race of the restart test of a canceled request under a full run
**Value 30 · S · test · trigger-gated · Nickelony.Lsp.Provider.Tests**

Trigger: a full `dotnet test` run that fails it again, or a way to reproduce the failure.

`RestartStartedByACanceledRequest_StillCompletesAndReopensTheDocument` failed once in a full solution run and passed
alone, in a loop of five runs, and in a rerun of its whole project. A test that passes alone and fails under load
holds a race, so the fix removes the race and does not widen a wait.

Done when the test passes twenty full runs in a row.

### CORE-2 - Stateful backward search for `FindReplaceOperations`
**Value 30 · S · perf · trigger-gated · Nickelony.CodeKit.Editor**

Trigger: the next find and replace feature, or a host that steps through matches backward.

`FindPreviousMatch` rescans the document prefix and materializes matches on every call. Hosts that navigate matches in reverse repeatedly
(Tomb's find/replace view) should cache one `FindAllMatches` enumeration or consume a stateful search helper. Revisit with the next
find/replace feature.

### EDITOR-1 - Code-action document text copy
**Value 30 · M · perf · measurement-gated · Nickelony.CodeKit.LanguageFeatures.Controllers**

Trigger: a measurement on a large document, or a host report of large-file typing latency.

`CodeActionEditorContext` carries a document snapshot, so a settled request whose builder reads no text copies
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

### DOCKING-22 - Confirm the focus return of Dock.Avalonia after a floating window closes
**Value 30 · S · test · trigger-gated · Nickelony.Toolkit.Docking.Dock.Avalonia**

Trigger: a run of the Avalonia sample with a tool panel that floats into a window of its own.

In WPF the keyboard focus belongs to the whole thread and is lost with the source of a closed window, so the AvalonDock
presenter returns it to the editor. The Dock presenter sets only the focus of the Dock model, and the headless tests
cannot show the keyboard focus, so no run shows whether Avalonia loses it too when a floating window closes. If it does,
the hook needs an Avalonia counterpart of `GetFocusTarget`.

Done when a run of the Avalonia sample shows where the keyboard focus stands after a floating window closes, and the
presenter and a test return it to the editor if it is lost.

### DOCKING-21 - Clear the remembered activation of a floating window when its close is canceled
**Value 25 · S · feature · trigger-gated · Nickelony.Toolkit.Docking.AvalonDock.Wpf**

Trigger: a host that keeps a floating window open at the unsaved prompt and reports the focus moving.

`EditorAvalonDockPresenter` remembers that a floating window was active at any of its `Closing` events, and it returns
the focus to the editor when the window closes. AvalonDock cancels the first close of a window and closes it again once
the tabs agree, when the window may be inactive already, so the memory has to outlive the first event. After a close
that the host cancels at the unsaved prompt the memory stays, so a later close of the then inactive window moves the focus
off the host element that holds it, such as a toolbar text box. Resetting on a later close or on deactivation drops the
focus return of the ordinary close and fails two existing tests, so a reset has to tell the cancel of the host from the
second close of AvalonDock.

Done when a test that cancels a close at the unsaved prompt, focuses a text box of the host window and closes the then
inactive window leaves the focus in the text box, and the existing focus tests pass.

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

### EDITOR-79 - `TextDocumentLineStateCache` incremental line map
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

Done when a row that is wider than the viewport has its whole text reachable, covered by a test on every engine.

### PROC-1 - Descendant lifetime binding on POSIX
**Value 20 · L · platform · trigger-gated · Nickelony.Toolkit.Subprocess**

Trigger: a host that runs a tool with detached descendants on Linux or macOS and needs its output at once.

`ProcessRunnerOptions.KillDescendantsWithRun` ends the descendants of a run on Windows through a job object of the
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
`CommandRunner.CommandRunCompleted` loop over the invocation list and contain each subscriber with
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
per document of a folder delete and a folder rename. Capture once per operation if a hot host profile shows it.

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
`TextAreaNavigationExtensions.AttachGoToDefinitionOnClick`, `AutoClosingService` and `AutoClosingSession`. The shape is a neutral
pointer event (the offset under the pointer, the modifiers and the button) and a typed-text event as virtual members of
`CodeEditor` with default implementations, so a derived class written before them still compiles, and the engine mapping of a
point to an offset stays in the adapter. Each controller factory then moves to `Nickelony.CodeKit.LanguageFeatures.Controllers`,
and the factory of each binding goes.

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

### V2-4 - Split `CommandKit` and `QuickPick` into families of their own
**Value 20 · L · design · Nickelony.Toolkit**

If a brand or a repository split calls for it, the command runner, the key bindings and the quick pick leave
the `Toolkit` family, which renames their packages and namespaces and rewrites the guard tables. Do it only
with a reason beyond placement, because the family rule already places these packages.

Done when the packages carry the new ids and the old ids are retired through the retirement route of the
evolution policy.
