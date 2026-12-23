# Shared test support and environment-dependent categories

This folder holds the helpers that suites of more than one family link, such as the polling helper and the
recording logger. A helper that one family uses lives in that family's own `TestSupport` folder, and a
test project links each helper into its virtual `TestSupport\` folder. The `Wpf/` and `Avalonia/` subfolders hold
the helpers that need the types of one toolkit, so the folder root stays free of any UI toolkit. This page also
documents the categories of tests whose result depends on the machine they run on, and the policy for each
category.

## Category vocabulary

`TestCategories.cs` names the categories a run can select with `dotnet test --filter TestCategory=<name>`.
A suite that links the file uses its constants; a suite that does not writes the same strings as literals.

| Category | What it needs | In the default run |
|---|---|---|
| `Performance` | Nothing extra. The test asserts a wall-clock budget or a scaling ratio, so it is an informative smoke check rather than a deterministic assertion. | deselected by `tests/Directory.Build.props`; run it with a filter of `TestCategory=Performance` |
| `Integration` | A real external dependency (a child process, a file watcher, or a developer-supplied language server). | selected; a fast profile deselects it |
| `InteractiveWindow` | An interactive window station (a desktop session) to show real WPF content in a window. | selected; a headless run deselects it explicitly |
| `SyncedFolder` | A folder that a cloud-sync provider keeps on demand, which `NICKELONY_SYNCED_FOLDER` names, on Windows. The tests switch their process to the expose mode of the placeholder compatibility setting. | selected, and inconclusive without the folder; the build workflow deselects it |
| `Repository` | Nothing extra. The tests check the repository's own files rather than product behavior, so their result describes the checkout. | selected |
| `RepositoryReport` | Nothing extra. The tests print a measure of the repository and never fail, so a reviewer reads their output with detailed verbosity. | selected |

The default run selects every test but the `Performance` category, because the budgets vary with the machine and
its load, and a run of many projects in parallel can break them. `tests/Directory.Build.props` sets
`VSTestTestCaseFilter` to `TestCategory!=Performance`, a project that sets its own filter keeps it, and a filter on the
command line replaces it. The deterministic functional coverage of the same scenarios stays selected, such as the count of
notifications or of operations, and the budgets are checked on demand on a quiet machine with
`dotnet test --filter TestCategory=Performance`. Only a test that asserts a wall-clock budget or a scaling ratio carries the
category, and it asserts nothing else: the count, the allocation and the behavior that a measured scenario also checks are a
test of their own that the default run keeps. A bound of several seconds that only guards against a hang is no budget and
does not carry it.

Every other category stays selected, so the release baseline stays honest. A fast or hermetic run can deselect a
category with `--filter TestCategory!=<name>`.

`tests/Directory.Build.props` points every test project at `tests/test.runsettings`, which turns on the vstest
hang detection (the blame data collector) with a test timeout of five minutes and no dump. The timeout bounds one
test, not the session: a test that runs longer kills the test host, and the run ends with a non-zero exit code and
`Test Run Aborted`, while a long suite on a loaded machine is never cut off as long as its tests keep finishing.
The console does not name the hung test; the `Sequence_*.xml` file that the run lists under `Attachments` does,
as the one test with `Completed="False"`. A run has no session timeout, because a session timeout stops a healthy
run silently, with a `Passed!` summary of the tests that finished first. `tests/test.fast.runsettings` sets the
category filter and repeats the hang detection, because a settings file passed on the command line replaces
`tests/test.runsettings` as a whole.

The `Integration` category has two profiles:

- The default `tests/test.runsettings` keeps the category selected. The release gate, the full run whose numbers
  verify a release, runs the real child process, file watcher, and language-server checks and reports their
  count in the run totals.
- The `tests/test.fast.runsettings` sets `TestCaseFilter` to `TestCategory!=Integration`, and the test command
  selects it with its settings switch. The real-dependency tests are deselected, so they never report as
  inconclusive.

The category is set per test, so the fast profile runs every other test in the suite.

Some categories keep their own note next to their tests, because a decision applies to them alone:

- The LuaLS live suite is dormant by design: no archive is bundled, so the tests are inconclusive until
  `NICKELONY_LUA_LANGUAGE_SERVER_ARCHIVE` names one (`tests/Lsp/Nickelony.Lsp.Lua.Tests/Integration/README.md`).
- The Roslyn live suite is dormant by design too: no server is bundled, so its tests are inconclusive until
  `NICKELONY_ROSLYN_LANGUAGE_SERVER` names an existing `Microsoft.CodeAnalysis.LanguageServer.exe`, such as the one
  the C# extension of Visual Studio Code installs under `.vscode/extensions/ms-dotnettools.csharp-*/.roslyn/`.
- Each Roslyn live test writes a scratch C# project into a temporary folder that targets the framework of the SDK
  that `dotnet --version` reports, so the suite is inconclusive without a `dotnet` SDK as well
  (`tests/Lsp/Nickelony.Lsp.Roslyn.Tests/Integration/`).
- `TemporaryFolder.CreateCaseSensitive` gives a folder that holds two names differing only in case. A test
  that uses it is inconclusive on a Windows without `fsutil` and on macOS, where the default volume ignores case.
- The interactive-window-station category for hosted WPF tests is described below.
- The `SyncedFolder` tests read a synced folder, as the next section describes.

## Synced folder

A folder that a cloud-sync provider such as OneDrive keeps on demand holds placeholders: a process in the default mode sees
each one as an ordinary file, and a process in the expose mode, as Windows PowerShell runs, sees every file and folder with
the reparse-point attribute. The walkers of the repository list the folder in both modes, which the `SyncedFolder` tests
check in the expose mode. Each test enters `SyncedFolderTestHost`, which switches its process to that mode, restores the
mode on disposal, and ends the test as inconclusive when the folder is missing.

- Set `NICKELONY_SYNCED_FOLDER` to the folder, and run `dotnet test --filter TestCategory=SyncedFolder`. Without the
  variable every test of the category is inconclusive and reads no folder.
- A test reads metadata only. The host lists entries and attributes and opens no file, and a test that reads a folder
  through a library picks a folder whose files the library never opens, because opening a file that the provider keeps
  online only downloads it. `FindOnlineOnlyFolder` finds such a folder.
- The folder needs one solution file at its top level, one project file in a folder of its own, and a folder whose files
  are all online only. A test that lacks one of them is inconclusive.
- The build workflow deselects the category, because a hosted runner has no such folder.

## Interactive window station (hosted WPF)

Some tests render real WPF content and must show it in a window: they go through
`WpfTestHost.ShowInHostWindow`, `ShowHostedEditor`, or `ShowEditorWithMargin`. `ShowInHostWindow` comes from
`WpfToolkitTestHost` in `tests/TestSupport/Wpf`, and the other two from the `WpfTestHost` of
`tests/CodeKit/TestSupport`, which derives from it. Showing a window needs an interactive window station, which a
desktop session provides but a headless agent or a service account does not.

On a session without one, WPF throws `Win32Exception` while the window is shown or while the first
dispatcher work runs. That failure belongs to the environment, not to the test, so the shared helper
converts it into an **inconclusive** result that carries the underlying error, instead of a failure with
WPF's low-level message.

The consequence is that **on such a session the hosted tests drop their coverage**, and the run still
reports success. On a session with a desktop, they run and assert normally.

The build workflow deselects the `InteractiveWindow` category, so the hosted tests run on a developer machine
only. Every test of `Nickelony.Toolkit.Docking.AvalonDock.Wpf.Tests` shows a real floating window
through its host, so no test of that project is headless-safe and each of its classes carries the category. Run the
project on a desktop session before a change to the adapter. The tests of the engine-free
`Nickelony.Toolkit.Docking.Tests` open no window, so the build workflow runs them.

A hosted window never holds the real foreground, so a test that needs it active calls
`TestWindowActivation.Activate`. From then on Windows cannot change that state: a foreground change in another
process, such as a parallel test run, neither deactivates the window nor closes a popup over it that closes on
a click outside it.

The window and such a popup also ignore the buttons of the real mouse, because a test raises its clicks as WPF
events and a real click comes from a user at the desktop.

The helper takes its window procedure off a window when WPF disposes the window's source, because WPF cannot
unhook while another procedure runs ahead of its own.

Each `[STATestClass]` test runs on a fresh STA thread that ends with the test. A WPF test project aliases
`STATestClassAttribute` to `WpfTestClassAttribute` (in `tests/TestSupport/Wpf`), so a class keeps writing
`[STATestClass]` and the attribute shuts the dispatcher of the thread down after the test, its cleanup and its
disposal have finished.

WPF keeps hidden windows for every thread that uses a dispatcher, and a thread that ends with one of them
alive can bring the whole test host down. A message that another thread sends to the window as the thread
exits runs the managed window procedure of WPF on a thread the runtime has already detached, which fails with
a `NullReferenceException` whose message lookup recurses. The host reports `Encountered infinite recursion
while looking up resource 'Arg_NullReferenceException'` and loses the rest of the assembly. It shows rarely,
because the message must arrive in the instant the thread exits.

A test that leaves a window of its own alive, such as a host window that no `using` closed or an open popup, fails after
its body passes, with the window named. Close each window in the test. `TestLayoutGuardTests` checks that every WPF
test project carries the alias and links the three files of the attribute.

The policy for the category:

- The release gate runs the hosted tests from a session with an interactive window station (a desktop
  session); the release verification numbers are recorded from such a run.
- Styled painting, margin rendering, and wheel/scroll behavior are asserted only where a desktop
  session exists. A green headless run is not evidence for those paths.
- The filter of a headless run is `--filter TestCategory!=InteractiveWindow`. The hosted classes carry
  `[TestCategory(TestCategories.InteractiveWindow)]`, so a headless leg reports them as **excluded** instead of
  silently inconclusive.
- The category is per class, so a class that mixes hosted and non-hosted tests loses both on a headless leg.
  The desktop release gate runs every class, so nothing is lost there.
- The helper keeps its `Assert.Inconclusive` conversion as an exact fallback. A hosted test on a session without a
  window station (the default leg on a headless machine) reports the environment failure as inconclusive instead of
  a red test.
- Every other exception still propagates, so a product regression cannot masquerade as a headless skip.
- No test moves or clicks the real cursor, and none sends real input (`SetCursorPos`, `mouse_event`, `SendInput`,
  `keybd_event`). A mouse event carries no position, and `GetPosition` reads the cursor of the desktop, so an element
  that reads the position of the pointer takes the call that reads it from an internal constructor. A test hands it
  a scripted position and raises the routed events itself.
- The editor margins and the overview ruler take a `PointerPrimitives`, and a test gives them a `ScriptedPointer` (in
  the `TestSupport` folder of the `Nickelony.CodeKit.Editor.Wpf.Tests` project) that rests over a point of an element.
  The completion popup takes a `CursorPrimitives`, because its tooltip asks whether the cursor of the desktop is over
  its window, and a test scripts that cursor in screen pixels.
- Such a test needs no `[DoNotParallelize]`, because it shares no desktop pointer.

The KeyBindings WPF adapter suites (`Nickelony.Toolkit.KeyBindings.Wpf.Tests`) are outside this category on purpose. They
construct `KeyEventArgs` over a stubbed `KeyboardDevice` and `PresentationSource` and never create an HWND.
They need an STA thread (they carry `[STATestClass]`) but no interactive window station, so they carry no
`InteractiveWindow` category and run in the default headless leg. The non-visual `KeyCodeConversionTests`
keeps `[TestClass]` for the same reason.

The sample suites in `tests/Samples` open the main window of each sample head. The classes of the shared sample tree that
show a window carry the category in the WPF suite only, so they report as excluded on a headless run. The Avalonia suite
starts its own headless session, so it needs no desktop.

## Avalonia headless rendering

The Avalonia suites run on the headless session (`Avalonia.Headless`) of `AvaloniaToolkitTestHost` in
`tests/TestSupport/Avalonia`, which starts the `AvaloniaTestApp` that the compiling project supplies. The plain one
of that folder carries the Fluent theme. The AvaloniaEdit suites compile the one of `tests/CodeKit/TestSupport`
instead: its app builder (`AvaloniaTestApp.BuildAvaloniaApp`) enables the Skia renderer with
`UseHeadlessDrawing = false`, so the shared bitmap helpers (`TestBitmapRendering.Avalonia`) render an element into
a `RenderTargetBitmap` and scan real pixels.

The AvaloniaEdit render tests therefore assert like the WPF ones instead of reporting inconclusive. A scenario that
observes a behavior only WPF has is compiled for WPF alone behind `#if !AVALONIA`, with the divergence stated in a
comment. The Skia package is a test-only dependency and never flows into a shipped package.

## Log assertions

`RecordingLogger` captures each entry from any thread. `Entries` holds the entries as typed records (level,
event id, message and exception message), and `Logs` renders the same entries as
`Level|Message|ExceptionMessage`. It exposes `HasEntryAtLeast(LogLevel)` for tests that only need to observe
that a diagnostic was emitted at a minimum level. That is the preferred oracle for a test that does not care
which diagnostic fired, so the render format can change without breaking it.

A test that must distinguish several diagnostics, or assert that a diagnostic is *absent*, pins the message
wording on purpose (through `Logs`). The prefix checks (`log.StartsWith("Warn|", ...)`) are the accepted cost of
that precision: a level-only check would lose the "which diagnostic, with what context" guarantee.

## Windows-only coverage

Some cases assert behavior that only exists on Windows: the kill-on-close job-object guard
(`PlatformChildProcessGuardTests` in `Nickelony.Toolkit.Subprocess.Tests`) and the lifecycle/connection races of
`Nickelony.Lsp.Client.Tests` that wait on a real child process or on process-exit signalling. Those cases carry
`[OSCondition(OperatingSystems.Windows)]`, so a run on Linux or macOS **excludes** them instead of failing:
the Windows kill guarantee and those disposal races have no cross-platform oracle, and the run reports them
as not-run rather than silently passing.

The policy for the category:

- Windows-only coverage is asserted from a Windows session; the release verification numbers include it.
- The same OS condition gates the Windows-only `FileWatcherTests` cases in `FileWatching.Tests` (real
  `FileSystemWatcher` error raising) and the `FileSnapshotTrackerTests` cases that need a Windows path
  identity, the pipe-descriptor and connection-limit cases of `Commands.Mcp.Tests`, and the sharing-mode retry cases of
  `Documents.Tests`.
- The same condition gates the permission cases of `DocumentStorePermissionTests`, which deny the current user access
  to a file or folder inside the test's own temporary folder through an access-control rule, remove the rule in
  cleanup, and report themselves inconclusive where the denial does not hold.
- A non-Windows run reports the cases as excluded, so the gap is visible in the test count instead of being
  inferred. `docs/ClientInternals.md` records the platform split for the lifetime guard.
- A test that needs Windows carries the attribute and not an `Assert.Inconclusive` guard in its body, because the
  attribute excludes the test before it runs.
- The `linux` job of `.github/workflows/build.yml` runs the suites that carry these cases on every push, so its
  test count shows the excluded cases.
- Closing the gap needs a Linux/macOS crash guard (`prctl(PR_SET_PDEATHSIG)`). It is open work in the
  non-Windows child-process lifetime guard entry of [BACKLOG.md](https://github.com/Nickelony/Toolkit/blob/main/BACKLOG.md);
  until then the non-Windows guard is the documented no-op.

## Test class organization

- A test class that shows WPF content (through `WpfTestHost`, or a hosted margin/editor helper) is annotated
  `[STATestClass]` so it runs on an STA thread; a class that only exercises non-visual logic uses
  `[TestClass]`. For example, `BookmarkTrackerTests` uses `[TestClass]`, while the margin suites use
  `[STATestClass]`.
- In a WPF project the attribute shuts the dispatcher of the thread down when the test ends, as the
  [interactive window station](#interactive-window-station-hosted-wpf) section describes.
- One type's large suite is one partial class over `{Type}Tests.{Aspect}.cs`, and the class attribute is declared
  once, on the primary file (for example `MarkdownRendererTests.cs`). A suite that drives one facade through one
  feature is `{Facade}{Feature}Tests` in that feature's test folder, and a suite across several types ends in
  `ScenarioTests`.
- `[DoNotParallelize]` marks a test that must not run alongside others. The `Nickelony.CodeKit.Editor.Tests` suite sets
  `[assembly: Parallelize(Workers = 4, Scope = ExecutionScope.MethodLevel)]` in its `AssemblyInfo.cs`, so
  the attribute is meaningful there; in a suite that sets no assembly-level `[assembly: Parallelize]` it
  has no effect until parallelization is enabled.

## Load-sensitive failures

A test that waits for an asynchronous effect polls its condition or awaits its completion signal. A test that
drives several operations waits for the effect of each before it issues the next, so the load of a parallel
full-solution run changes how long a test takes and not what it asserts. A red run therefore means a regression, with
one exception: a `Performance` test asserts a wall-clock budget or a scaling ratio, and heavy load can break it. Rerun a
failing `Performance` test alone before treating the run as a regression.

A test that passes alone and fails under load holds a race. Remove the race; do not widen its wait.

## Soak tests

A soak test runs several tasks at once over a real folder for a bounded time, then checks the invariants of the
contracts: the store soak of `Nickelony.CodeKit.Documents.Tests` and the coordinator soak of `Nickelony.CodeKit.Documents.Views.Tests`. A soak carries no
category, so the default run and CI select it. It logs its seed, and each task derives its operations from the seed and
its index. Set `NICKELONY_SOAK_SEED` to the logged value to repeat the operations of a failed run; the interleaving of the
tasks still varies, so rerun it more than once.

## Random sessions

`UndoSessionTests` of `Nickelony.Toolkit.Undo.Tests` plays random sessions from fixed seeds and compares each with a
plain model. The default run plays 10,000 sessions of each kind in a few seconds. Set `NICKELONY_UNDO_SESSIONS` to
play another number, such as 300,000 after a change of the rules. A failure prints the shortest session that still
breaks, with its seed.

Four tests of the same class play every session of four calls over a small set of calls. Set
`NICKELONY_UNDO_SESSION_LENGTH` to 5 after a change of the rules, which takes minutes and not seconds.

`UndoStressTests` lets many threads work on the same histories, which finds what depends on the order of the threads. The
default run takes a few seconds. Set `NICKELONY_UNDO_STRESS_MINUTES` to let it run for that many minutes after a change of
a lock or of a run.

## Where a test helper lives

A helper lives in the nearest `TestSupport/` folder that every project compiling it shares:

- `tests/TestSupport` holds the helpers that several families link; its `Wpf/` and `Avalonia/` subfolders hold the
  ones that need the types of one toolkit.
- The `TestSupport` folder of a family (`tests/CodeKit`, `tests/Lsp`, `tests/Toolkit`) or of a `Toolkit` group
  (`tests/Toolkit/QuickPick`, `tests/Toolkit/KeyBindings`) holds the helpers that several of its projects link.
- A project's own `TestSupport/` holds the rest.

A `TestSupport` folder adds what names its own types to a toolkit helper by deriving from it. `WpfToolkitTestHost` and
`AvaloniaToolkitTestHost` are abstract holders of static members, and the `WpfTestHost` or `AvaloniaTestHost` of a folder
derives from one, so a call through the folder's type reaches the toolkit members and its own. A folder
whose controls need more than the plain `AvaloniaTestApp` compiles its own in place of it, under the same name.

A test project never links a file from another project's own folder, and a `TestSupport` folder holds no test
class other than an assembly initializer. The [repository
conventions](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#vocabulary-table) own the names a helper or
a test double takes. A double starts with `Fake`, `Recording`, `Scripted`, `Gated`, `Throwing` or `Stub`, a
subclass written for a test starts with `Test`, and a host or helper type ends with `TestHost`, `TestHelpers` or
`TestExtensions`.

## Fakes

A double that looks like another one keeps its own type only for a difference that a test depends on, and its summary
states that difference. The `ILanguageServerClient` doubles in `tests/Lsp/TestSupport` and the dispatcher doubles
follow this rule: `FakePumpedDispatcher` and `FakePumpedUiThread` share one queue-and-clock engine, so a test reaches the
same behavior through an `IUiDispatcher` or through a synchronization context and a `TimeProvider`.

The file-watching doubles are shared by the FileWatching, QuickPick.Files and Provider suites because all of them drive a
watch supervisor. The QuickPick.Files suite has no snapshot tracker to record, and it also takes the clock:

- `FakeTimeProvider` is a clock and timer source that fires only when a test calls `Advance`.
- `StubFileWatcher` answers `Start` with a configured result and never observes the file system.
- `RecordingFileWatcherFactory` records each watcher creation, with the dispatch delegate and the failure callback of the
  framework, and hands out queued watchers, or a passive stub when none is queued. A root can switch to a real
  `FileWatcher` or throw on creation. It is the one capture of file watchers.
- `RecordingFileSnapshotTracker` counts the calls a supervisor makes to its snapshot tracker and answers scripted
  snapshots. With `PublishesCaptures` a finished capture replaces the tracked snapshot, as the real tracker does.

## Owner thread

A component that belongs to one thread, such as `TreeListController`, gets its loads and its source changes back on
the thread that created it through the captured synchronization context. A test host installs no context, so a
continuation resumes on any pool thread, and the component then runs on several threads at once, which a UI thread never
does. A test project that drives such a component aliases `TestClassAttribute` to the `OwnerThreadTestClassAttribute` of
`tests/Toolkit/TreeList/TestSupport` in its project file, so each test runs on a thread that pumps a
`FakePumpedUiThread` context while the test awaits.

- A host builds its component with a `SynchronizationContextDispatcher`, so a change that a pool thread raises is posted
  to the owner thread.
- A test waits with `TestPolling.UntilOnCallerContextAsync`, which evaluates its condition on the owner thread, and
  never blocks that thread with `SpinWait` or `Wait` on work that returns to it.
- Work that opts out of the context, such as `ConfigureAwait(false)` or `Task.Run`, still runs on the pool, as it
  does under a toolkit.

## Choosing a wait

- A negative assertion waits out `TestPolling.AbsenceWindow` when its flow exposes no quiescence observation.
- In provider tests, `WaitForBackgroundTasksAsync` is the quiescence observation for the work the provider starts in the
  background: it returns once every task the provider observes has finished, so the assertion that follows does not
  depend on a wall-clock window.
- `WaitForBackgroundTasksAsync` does not cover a timer, such as the refresh debounce, or work that a gate the test
  holds keeps pending, because that work keeps the count above zero.
- In dispatcher tests, `PumpUntil` waits for a condition that must become true. `PumpUntilIdle` is the
  quiescence observation for a posted or resumed continuation. It drains the queued work, so the assertion
  does not depend on a wall-clock window.
- A timer-driven negative assertion has no barrier, so it pumps for a bounded duration with `PumpFrames`, the
  last resort.
