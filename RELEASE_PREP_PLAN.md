# Release preparation plan

The items of the 2026-11-08 Toolkit health check (`overhaul` at `4af3ca64`) that land before 1.0. Each finding id
(`AC-`, `KB-`, `QP-`, `LF-`, `SF-`, `XC-`, `PF-`) is the health check's; the evidence for each is in
`temp/healthcheck2/digest.md`. What does not land here is in [HANDOFF.md](HANDOFF.md).

## How it runs

- One Sonnet implementer per batch works through its items in order, on branch `overhaul`, and commits each item on
  its own after the build and the tests that cover it pass. Nothing is pushed.
- An Opus reviewer reads the diff of each batch and answers whether each item landed, helps, regresses nothing, and
  updated every doc and comment it touched. The coordinator checks each finding against the code before a fix.
- Nobody runs `format.ps1` or `stanza-format`. The build stays at 0 warnings and 0 errors, with the Stanza analyzers on,
  so a `///` block is wrapped by hand.
- A change to the public surface updates `PublicAPI.Unshipped.txt` in the same commit.
- Tick an item when it is committed and verified; a review fix gets a Status line under its item.

## Decisions

- **D1.** The command palette sets `QuickPickItem.Tag` to the `CommandDescriptor`, so the documented use holds and a host
  needs no key lookup (QP-D1).
- **D2.** An MCP tool call refuses a top-level key that its schema does not list, and an `id` longer than 256
  characters, with `InvalidArguments` (AC-C1, AC-S2).
- **D3.** `File.Replace` ignores metadata-merge errors, because a save that keeps the content but drops an ACL merge is
  better than a save that fails on every network share (SF-1). The guide says so.
- **D4.** A recovery capture reuses the fingerprint of an unchanged entry when its length and last write time match and
  that write time is older than the start of the capture that produced it by at least two seconds. A newer write time,
  which a coarse file-system clock can hide, is fingerprinted again. The guide states the trade-off (PF-1).
- **D5.** Read-only destinations keep today's behavior and are documented (SF-3); D8 settles symlinks.
- **D6.** On Windows the directory enumeration reports the length and write time that the directory index holds, and
  NTFS updates that index lazily for a file written through a handle that is still open, so the enumeration can show an
  old length and time. A capture therefore confirms a reuse candidate with a stat of the file (one
  `GetFileAttributesEx`, as `FileInfo` does) before it reuses the held fingerprint; a file that is not a reuse candidate
  is fingerprinted anyway. On Unix the enumeration's length and time come from `lstat` and are current, so no extra stat
  is needed.

- **D7.** The handoff's calls are settled: `FuzzyMatcher` and the filter-mode names stay, because subsequence matching
  is what "fuzzy" means in a picker and the package name already covers the other matchers; no result type gains
  `Succeeded`, because `Outcome` already says it without a per-type meaning to agree on; the MCP pipe keeps admitting
  the token owner, because a second elevated administrator already controls the machine; a failed run keeps sending
  its exception message, and the threat model says so; the first capture keeps hashing every file, and PROVIDER-36
  keeps that cost.
- **D8.** `AtomicFileWriter` writes through a symbolic link: it resolves the destination to its final target and stages
  and publishes beside that target, so a linked file keeps its link on every platform (SF-2).
- **D9.** The key-binding adapters cancel a pending chord when the attached element loses focus or its window
  deactivates, so a chord never completes in a place the user did not start it (KB-18).

- **D10.** Nothing has shipped, so a rename that makes a name follow the vocabulary table or the framework design
  guidelines lands now: an `...Outcome` enum names its zero value, `Unknown` when no operation returns it, and a static
  group of checks ends in `...Validation` (CONVENTIONS N1, N7).

- **D11.** Every public `...Outcome` enum of the repository starts with `Unknown = 0`, which no operation returns, so a
  result built or read without an outcome never reads as a success. An enum that a method returns directly and whose
  zero value is the natural answer, such as `KeyStrokeDispatchOutcome.NotHandled`, carries a row with its reason in the
  guard that keeps the rule.

## Batch 1 - Release holds and correctness

- [x] **1.1 (QP-D1)** `CommandQuickPickProvider.CreateItem` sets `Tag = descriptor`; a test reads it back.
- [x] **1.2 (AC-C1, AC-S2)** `list_commands`, `describe_command` and `run_command` refuse an unknown top-level key and an
  overlong `id` with `InvalidArguments` that names the allowed keys; tests cover a misspelled `arguments` and a
  257-character id.
  Status: review fixes F1-F3 applied in this commit (the id limit is `CommandDescriptor.MaxIdLength`).
  Status: review fix H2 applied (the guide says only a descriptor id has the length limit).
  Status: review fix H3 applied.
- [x] **1.3 (AC-D3)** `CommandMcpPipe.cs` and `docs/CommandsGuide.md` say the pipe admits the owner of the process token,
  which is the Administrators group for an elevated process, instead of "the user's SID".
  Status: review fix F4 applied in this commit.
- [x] **1.4 (QP-C1)** A `Refresh` that arrives while a typed query is pending or running leaves the first row active;
  a test drives the case.
- [x] **1.5 (LF-2)** `FileWatchSupervisor` links a lifetime token into the baseline and recovery captures, so a dispose
  stops a running walk; a test disposes during a capture.
  Status: review fixes F5 and F7 applied in this commit; F6 needed no test, because the existing RescanAsync dispose-during-capture test reaches the catch filter (a probe that disabled the filter failed it).
- [x] **1.6 (SF-1)** `AtomicFilePrimitives` passes `ignoreMetadataErrors: true`; `docs/AtomicFilesGuide.md` states it (D3).
- [x] **1.7 (SF-2, SF-3, SF-D4)** `docs/AtomicFilesGuide.md` states the symlink and read-only behavior on each platform and
  that `Written` does not promise the directory entry is on disk (D5).
  Status: review fix F8 applied in this commit.
- [x] **1.8 (AC-K1)** `LatestRequestGate.RunAsync` validates its arguments before the async body; a test checks the call
  throws.
  Status: review fix F9 applied in this commit.
- [x] **1.9 (QP-K1)** The shared presenter contains a throwing `ResolveIcon` with `CallbackContainment`, and the hooks doc
  says so; a test in each engine's presenter tests covers it.
  Status: review fixes F10-F12 applied in this commit.
- [x] **1.10 (QP-C2)** `FileQuickPickProvider.SplitQuery` trims trailing separators in a loop; a test passes 10,000
  colons.
  Status: review fix F13 applied in this commit; the new test uses a drive-letter name, because a name followed only by separators leaves the separator loop nothing to scan.

## Batch 2 - Performance

- [x] **2.1 (PF-1)** `FileSnapshotWalker` takes the attributes, the length and the last write time of each walked entry from
  a `FileSystemEnumerable`, so a walk does no stat per file; the single-path read keeps its stat.
  Status: review fixes G1, G2 and G6 applied in this commit (D6: a reuse candidate is confirmed with a stat on Windows).
- [x] **2.2 (PF-1)** A recovery capture reuses unchanged fingerprints by D4; `docs/FileWatchingGuide.md` states the rule;
  tests cover a reused entry, a changed length, a changed time and a write inside the two-second window; `BACKLOG.md`
  PROVIDER-36 is reworded to what remains, or deleted if nothing does.
  Status: review fixes G3 to G5 and G7 applied.
  Status: review fix H1 applied.
- [x] **2.3 (PF-3)** `BindingClaimRules` indexes the context-scoped claims by chord, so building a catalog is linear in
  its bindings.
  Status: review fix G8 applied.
- [x] **2.4 (PF-6)** `WordMatcher.TryMatch` allocates nothing on a miss; an allocation test pins it.
  Status: review fix G9 applied.
  Status: review fix H4 applied.
- [x] **2.5** The health-check harness re-measures the capture, the catalog and the matcher, and the numbers go in the
  batch review brief.
  Status: measured on Release builds with 50,000 files in 2,000 folders, Windows with real-time scanning on, and the
  machine busier than at the first measurement (the bare enumeration baseline reads 79-130 ms against 65 ms before).
  The first capture is unchanged at 9.8-11.3 s against 9.4 s, because it still opens and fingerprints every file. With
  the stat that D6 adds for each reuse candidate, a capture with no change takes 1.36-1.62 s against 8.8-9.0 s (127-207
  ms before D6), `ReplaceTrackedSnapshotWithCurrent` 1.74 s against 7.5 s, and the garbage per file falls from 2.56 KB
  to 0.65 KB. The stat per file costs about 33 us on this machine (a stat of every enumerated file alone takes 1.7-1.9
  s), so it is now most of the capture. `KeyBindingCatalog` construction takes 0.08 ms at 200 bindings against 0.52 ms,
  0.32 ms at 1,000 against 11.4 ms and 0.49 ms at 2,000 against 12.9 ms, and the map build is unchanged. A
  `WordMatcher.TryMatch` miss allocates 0 B against about 100 B, at 42 ns per call against 46 ns.
  After review fix H1 (every fingerprinted file records the length and write time of its handle on Windows), the same
  set measures 1.11-1.44 s for a capture with no change and 1.31-1.42 s for `ReplaceTrackedSnapshotWithCurrent`, so
  the handle metadata costs nothing visible. The first capture took 2.5 s on a warm run and 48.9 s on a cold run
  right after the files were generated, which the real-time scanner dominates.

## Batch 3 - Cleanup and tests

- [x] **3.1 (KB-4)** One `PublishedSnapshot` lookup serves `KeyBindingService` and `BindingClaimRules`.
- [x] **3.2 (KB-5)** `KeyBindingMapBuilder` takes the service's override codec instead of building a second one.
- [x] **3.3 (KB-8)** The canonical modifier order and the single-modifier check have one internal home.
- [x] **3.4 (KB-6)** `ToKeyModifiers` moves to one `#if` file under `shared/KeyBindings`, linked into both adapters.
- [x] **3.5 (AC-A4)** `CommandRun.cs` is split into one file per type.
- [x] **3.6 (SF-X1, XC-33)** CodeKit's `FileSystemPrimitives` builds its atomic primitives from
  `AtomicFilePrimitives.Default` instead of redeclaring the default lambdas.
  Status: review fix H5 applied.
  Status: review fix J14 applied.
- [x] **3.7 (SF-A1, SF-A2, SF-N1)** The recovery procedure moves from `StateFileWriter` to `StateFileRecovery`,
  `StateFileLockSet` folds into `StateFileWriter`, and `StateFileRead` becomes `StateFileReadResult`.
  Status: review fix H8 applied.
- [x] **3.8 (LF-8)** `LocalPath` holds the rules it only forwarded to `LocalPathRules` (CONVENTIONS K4), and
  `LocalPathRules` keeps only what other types share.
  Status: LocalPathRules is deleted, because the one member another type used (the case default) moved into LocalPathComparisonPolicy; its tests moved into LocalPathTests.
  Status: review fix H6 applied.
- [x] **3.9 (QP-T1)** A test in each QuickPick engine test project shows a 1,000-row list realizes only the visible rows.
- [x] **3.10 (SF-T2, SF-T3)** AtomicFiles tests cover a read-only destination on Windows and the absence of a staged file
  after a failed publish.
- [x] **3.11 (KB-11)** The two `KeyCodeConversionTests` become one shared tree under `tests/Toolkit/KeyBindings/Shared`.
  Status: review fix H7 applied.

## Batch 4 - Docs

- [x] **4.1 (SF-D1)** The TextFiles readme says `StreamReader` does not report whether a byte-order mark was present.
- [x] **4.2 (QP-D2)** The QuickPick readme names `Nickelony.Toolkit.QuickPick.Commands` for the command palette.
- [x] **4.3 (SF-D2)** The Bookmarks section of `docs/WorkspaceStateGuide.md` becomes one sentence and a link to the editor
  guide.
  Status: review fix J4 applied.
- [x] **4.4 (SF-D3)** `docs/WorkspaceStateGuide.md` says the state name is stable for ASCII roots, and the caveat follows.
- [x] **4.5 (AC-D2, XC-27)** The Commands.Mcp readme drops the `10.0.13` literal for a pointer to the version the MCP
  package states.
- [x] **4.6 (AC-D1)** The C# blocks of `docs/CommandsGuide.md` concatenate into one program that compiles, checked by a
  scratch compile outside the tree.
  Status: the 12 C# blocks compile as one program (usings hoisted to the top, types to the bottom) in a scratch project
  outside the tree with 0 errors and 0 warnings; the guide now declares `dispatcher`, which the undo example used without
  declaring. The scratch program ends with a `return 0;` of its own, because the relay example returns an exit code.
  Status: review fix J1 applied (the dispatcher example says it runs on the UI thread of a host with a message pump).
  Status: review fix J2 applied (the relay example and the Commands.Mcp readme use the samples' blocking form).
- [x] **4.7 (AC-K2, AC-N2)** `IUiDispatcher.Schedule` and `Post` say a throwing callback reaches the dispatcher's
  unhandled-exception path, the AsyncCoordination readme sentence on callbacks is made true, and `UiDispatcherPriority`
  states its order.
  Status: review fix J3 applied.
- [x] **4.8 (KB-13)** The AltGr and auto-repeat facts have one home in `docs/KeyBindingsGuide.md`; the readmes and XML docs
  keep a sentence and a link.
  Status: review fix J5 applied.
- [x] **4.9 (KB-14, KB-15)** The key-bindings guide says a stroke that breaks a pending chord is dropped, and the
  `Dispatch` remarks state the resolver contract once.
- [x] **4.10 (LF-13)** `docs/FileWatchingGuide.md` gains a short section on how a change travels from the native event to
  the owner.
  Status: review fix J6 applied.
- [x] **4.11 (LF-12)** `docs/LocalPathsGuide.md` owns the case policy, the identity rule and the URI rules, and the
  LocalPaths readme becomes a front page; `docs/toc.yml` and `docs/index.md` link it.
  Status: review fix J7 applied.
- [x] **4.12 (XC-28)** `docs/index.md` drops its second guide list and the restated no-meta-package rule.
- [x] **4.13 (XC-29, XC-31)** The KeyBindings adapter csproj comments say the adapters share the key table, and the package
  descriptions use "UI-framework-neutral".
- [x] **4.14 (QP-D4, AC-D4)** The hard sentence of `docs/QuickPickGuide.md` is rewritten, and the AsyncCoordination
  readme drops its type inventory.
  Status: review fix J8 applied.
- [x] **4.15 (AC-S3)** The threat model of `docs/CommandsGuide.md` says a failed run sends its exception message to the
  agent (D7).
- [x] **4.16 (REPO-40)** `docs/KeyBindingContextDesign.md` keeps its rationale and rejected alternatives and drops the
  sections that restate signatures, XML docs and internal member names; `BACKLOG.md` REPO-40 is deleted.
  Status: review fix J9 applied.

## Batch 5 - Handoff items worth doing

- [x] **5.1 (SF-2, D8)** `AtomicFileWriter` resolves a symbolic-link destination to its final target before staging;
  tests cover a linked destination (on Unix, and on Windows when the process may create links); the 1.7 text of
  `docs/AtomicFilesGuide.md` and `BACKLOG.md` WS-60 follow.
  Status: review fix J10 applied. `FileStampReader` read the length and time of the link itself, which is zero bytes for a
  file link on Windows (checked on the Office symlinks of this machine), so `ShapeDiffers` was true for every linked
  document and every save of one ended as `ExternalFileConflict`; the stamp, the write result and the move result now read
  the file the link finally points at.
- [x] **5.2 (PF-2)** `QuickPickRanker` keeps only the top `MaxItemCount` rows per pass and breaks ties with a value it
  computes while scoring, so `TryMatch` runs for the shown rows alone; the existing ordering tests stay green, the harness
  re-measures a loose query over 50,000 items, and `BACKLOG.md` CORE-30 is reworded or deleted.
  Status: the ranker scores every item with the new `FuzzyMatcher.Score(..., out kind, out extent)`, keeps the best `MaxItemCount`
  candidates of each group with a heap, sorts those, and builds the ranges of the listed rows alone. Measured on Release builds
  with 50,000 file-path items, `MaxItemCount` 1000 and a busy machine: Fuzzy mode `s` 96 ms to 12.5 ms and `ser` 148 ms to 27 ms,
  Path mode `s` 90 ms to 28 ms and `ser` 107 ms to 30 ms; the garbage per item falls from 403-427 B to 95-96 B.
  Status: review fix J11 applied. Each scored candidate goes straight into the bounded heap of its group, so the candidate
  list is gone, and the multi-piece `Score(..., out extent)` reuses the thread-static position lists. Re-measured with the
  harness (50,000 items, a busy machine): a query that matches nothing allocates 1 KB against 2.0 MB, a loose query allocates
  56 B per item against 95 B, and Fuzzy mode `s` takes 10.9 ms and `ser` 25 ms.
- [x] **5.3 (KB-18, D9)** Both key-binding adapters cancel a pending chord on focus loss and window deactivation; tests
  in each adapter's test project; the key-bindings guide says so.
  Status: review fix J12 applied.
- [x] **5.4 (KB-1, KB-2)** `KeyBindingDispatcher` treats a pending chord at `KeyChord.MaxStrokeCount` strokes as no prefix,
  so a custom resolver cannot make it throw, with a test; the `KeyBindingService` comment on a concurrent `Validate` says
  what it guarantees.
- [x] **5.5 (SF-S1)** A workspace state store refuses to write into a state folder that is a symbolic link or junction,
  with a test, so a hostile workspace cannot redirect the state writes; `docs/WorkspaceStateGuide.md` says so.
  Status: review fix J13 applied.
- [x] **5.6 (AC-T3)** A test calls `UiDispatcher.Schedule` from a thread that is not the dispatcher's, in the shared
  dispatcher tests.

- [x] **5.7 (KB-10, D10)** `KeyBindingOutcome.Unspecified` becomes `Unknown`, and `CommandRunOutcome` and
  `FileWatcherStartOutcome`, which have no zero member, gain `Unknown = 0`; the enum stability tests, the public API
  baselines and every doc that lists the members follow.
- [x] **5.8 (SF-N2, D10)** The internal `StateFileNames`, which only checks names, becomes `StateFileNameValidation`.
- [x] **5.9 (AC-A2)** `CommandDescriptor` gains a public static `IsValidId`, which checks the characters and
  `MaxIdLength`; `CommandDescriptor.Build` and the MCP bridge call it, and the bridge's copy is deleted.
- [x] **5.10 (QP-K2)** The default "No matching results" text of `IQuickPickProvider.EmptyText` and of
  `QuickPickControllerOptions` has one internal home.

## Closing

- [x] **6.1** The whole solution builds with 0 warnings and 0 errors, and `dotnet test .\Nickelony.slnx` passes; a
  failure that the change did not cause is reported apart.
  Status: at the end of the plan, `dotnet build --no-incremental` gives 0 warnings and 0 errors, and `dotnet test`
  gives 15,358 passed, 0 failed and 57 skipped across 46 assemblies, built against Stanza `529703f8`; the fourteen skips added since
  the start are symlink tests on a machine that may not create links.
- [x] **6.2** `BACKLOG.md` PROVIDER-59 adds that a deleted root on Linux and macOS may leave a watcher that reports
  nothing, which a real-watcher test should cover.
- [x] **6.3** A final Opus review reads the whole diff for docs that the batches made wrong and for regressions across
  batches.
  Status: the final review found one Medium, a FileWatching guide sentence that said a walk needs no stat on Windows,
  and four Low doc gaps; all are fixed in `b7b6e079`. Its two code findings are 6.4 and 6.5.
- [x] **6.4** The Avalonia `ScopeFocusSubscription` counts a popup of the scope as inside it, following the popup's
  parent and `Popup.PlacementTarget` as the WPF one does, so focus that moves into a context menu or a flyout of the
  scope keeps the pending chord; a test opens a context menu in the Avalonia adapter tests. `KeyRepeatGate` shares the
  class but counts a popup as outside, because a key release that goes to a popup never reaches the scope: it
  forgets its held keys when focus moves into one.
  Status: review fix K1 applied.
- [x] **6.5** The link resolution of `AtomicFileWriter` and of CodeKit's `FileStampReader` has one home: a public static
  resolver on `Nickelony.Toolkit.AtomicFiles` that both call, so a stamp and a write cannot disagree about which file a
  link names; the public API baseline and the AtomicFiles guide follow.
  Status: review fix K2 applied.

## Batch 7 - Outcome zero values

- [x] **7.1 (D11)** CONVENTIONS N7 states the zero-value rule, and a guard in `Nickelony.Repository.Tests` fails on a public
  `...Outcome` enum whose zero member is not `Unknown`, with an allow-list row for each exception and its reason.
  Status: review fix L4 applied.
  Status: review fix L6 applied.
- [x] **7.2 (D11)** The remaining Toolkit outcome enums follow the rule or carry a row: `ProcessRunOutcome`,
  `ChildProcessBindOutcome`, `KeyStrokeDispatchOutcome`.
  Status: `ProcessRunOutcome` and `ChildProcessBindOutcome` gain `Unknown = 0`, because their zero values claimed a
  shell launch and a bound process; `KeyStrokeDispatchOutcome` keeps `NotHandled` and carries a row.
- [x] **7.3 (D11)** The CodeKit outcome enums follow the rule or carry a row; the enum stability tests, the public API
  baselines, the switches and the docs that list members follow.
  Status: 22 enums gain `Unknown = 0` with explicit values for the rest; `DocumentReplacementTargetOutcome` renames its
  returned state-undetermined member `StateUnknown`, so no operation returns its `Unknown = 0`.
  Status: review fix L1 applied.
  Status: review fix L2 applied.
  Status: review fix L3 applied.
  Status: review fix L5 applied.
- [x] **7.4 (D11)** The Lsp outcome enums follow the rule or carry a row, the same way.
  Status: no Lsp package declares a public outcome enum; the three it declares are internal, and D11 covers public enums.
- [x] **7.5** An Opus review reads the Batch 7 diff, and the full gate passes.
  Status: the review findings L1 to L6 are applied; the build has 0 warnings and 0 errors, and the full test run gives
  15,360 passed, 0 failed and 57 skipped across 46 assemblies (the quick pick virtualization test failed once under parallel load
  and passed when its assembly ran alone).

## Batch 8 - Repack and adopter

- [x] **8.1** `VersionSuffix` becomes `preview.50`, the feed is emptied and repacked from the settled tree, and one
  package of each family and each editor engine is spot-checked as `docs/ReleaseGuide.md` step 5 says.
  Status: the feed holds 42 packages and their symbol packages at `1.0.0-preview.50`, packed from `85fd9d46`. The
  nuspecs of Toolkit.Commands, CodeKit.Editor.Wpf, CodeKit.Editor.Avalonia, Lsp.Client and KeyBindings.Avalonia name
  every in-repo dependency as `[1.0.0-preview.50]`, bound the engines below the next major, and carry the README and the
  icon.
- [x] **8.2** tomb-gate4 moves to `1.0.0-preview.50` on a new branch: the edits of `temp/healthcheck/adopter.md` and the
  adopter list of `HANDOFF.md` are applied, and its solution builds and its tests pass.
  Status: branch `Nickelony/Toolkit-preview.50` of tomb-gate4, uncommitted. `Tomb Editor.sln` builds with 0 errors against
  the preview.50 feed; TombLib.Tests passes 940 and TombEditor.Tests 368 (0 failed, 0 skipped). Edits: the version pins;
  `StateUnknown` in `TextWorkspaceEditApplier` and its test; `ProcessRunOutcome.StartFailed` handled in `ScriptCompiler`,
  `NGCompiler` and `TR4Compiler`, with a fake-runner test for each; `UiDispatcher.FromCurrent()` captured once at
  composition. Left undone: the `ApproximateMatcher` replacement of `Levenshtein` (it needs a new package reference in
  four projects, and `FormSearch` would rank an empty name differently because the old end index was the query length
  there); the `FileWatcherStartOutcome` and `CommandRunOutcome` `Unknown` members, `CancelPendingChord`, the quick pick
  and the command id limit need no edit because tomb-gate4 uses none of them.
