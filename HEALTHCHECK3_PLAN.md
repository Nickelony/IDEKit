# Health check 3 plan

The items of the 2026-11-09 Toolkit health check (`overhaul` at `035431c7`, rated 8.7/10) that land before 1.0. Each
finding id (`AC-`, `KB-`, `QP-`, `LF-`, `SF-`, `XC-`, `PF-`) is the health check's; the evidence for each is in
`temp/healthcheck3/REPORT.md` and `temp/healthcheck3/digest.md`. An item is here because it holds the release, fixes a
real defect, or is quick hygiene that leaves the code objectively cleaner. Everything else is in
[Rejected](#rejected), with the reason.

## How it runs

- The batches run in order, one Sonnet implementer per batch, on branch `overhaul`, because two builds of one tree
  collide. The implementer commits each item on its own after the build and the tests that cover it pass. Nothing is
  pushed.
- An Opus reviewer reads the diff of batches 1 and 2 after batch 2, and the diff of batch 3 after batch 3. It answers
  whether each item landed, helps, regresses nothing, and updated every doc and comment it made wrong. The coordinator
  checks each review finding against the code before a fix agent applies it.
- Nobody runs `format.ps1`. `stanza-format` may run on one touched file at a time, as AGENTS.md allows, and the hand-back
  names each file it reformatted. The build stays at 0 warnings and 0 errors with the Stanza analyzers on.
- A change to the public surface updates `PublicAPI.Unshipped.txt` in the same commit.
- Tick an item when it is committed and verified; a review fix gets a `Status:` line under its item.

## Decisions

- **D1.** The workspace state store promises only what the code does: a read fails when the content does not decode
  as the document, and an update stops on a failed read. Unknown members are dropped by the default
  `System.Text.Json` contract, so the version the host puts in the document is what keeps an older host from
  overwriting newer state, and the docs say so (SF-5).
- **D2.** The MCP pipe is described once and accurately: the current user can open it, and on Windows the Administrators
  group too when the application runs elevated. The root readme, the package readme and the NuGet description say
  that in a clause and link the threat model of the commands guide (XC-3).
- **D3.** "UI-framework-neutral" is the one term for a package or type that references no UI framework, so a host on any
  UI framework, or on none, can take it. "toolkit-neutral" is retired because "Toolkit" names a package family. The
  architecture guide defines the term once (XC-4). The root readme's catalog column is "Area", so "group" means only a
  folder group (XC-5).
- **D4.** On every platform, `FileSystemWatcherSet` starts one native watcher per distinct `IncludeSubdirectories`
  value, with no native filter, and forwards an event only when a specification of that value matches its file name.
  The runtime matches `FileSystemWatcher.Filter` in managed code on Windows too, because `ReadDirectoryChangesW` takes
  no name pattern, so a watcher per specification buys nothing. Each watcher holds its own OS handle and buffer, and
  before .NET 11 its own inotify instance on Linux, against a default limit of 128 per user, so a C# root's nine
  recursive specifications took nine instances where the merged set takes one (LF-20).
- **D5.** The snapshot walk takes its case sensitivity from the host's `LocalPathComparisonPolicy`, the same policy the
  event matcher uses, so the walked scope and the forwarded events agree under every policy (LF-21).
- **D6.** The solution's SDK need is stated in the readme rather than pinned by a `global.json`, because a pin would
  fight every SDK update on the owner's machine and in CI.

## Batch 1 - Docs

- [x] **1.1 (SF-5, SF-7)** Reword `WorkspaceStateStore` remarks and the "damaged file" and "failed read" bullets of
  `docs/WorkspaceStateGuide.md` per D1. Add one sentence that `WriteAsync` replaces a damaged or oversized file without
  reading it, which is how a host resets one, and a test that pins it.
- [x] **1.2 (XC-3)** Apply D2 to `README.md`, the `Nickelony.Toolkit.Commands.Mcp` readme and its csproj
  `<Description>`.
- [x] **1.3 (QP-1, AC-3)** `QuickPickItem.Tag` remark: the palette stores the `CommandDescriptor`, so a host reads the
  command without a lookup by id. `CommandMcpPipe.MaxInstances`: word it so it plainly means eight connected agents.
- [x] **1.4 (LF-15, SF-4)** `ProcessRunRequest.FileName` says how a bare name such as `dotnet` is found, after checking
  what `Process.Start` does with `UseShellExecute = false`. `docs/AtomicFilesGuide.md` says a write needs permission to
  create a file in the destination's folder.
- [x] **1.5 (XC-7, XC-6)** Delete the "only the input model (Avalonia.Input) is used" clause of
  `Nickelony.Toolkit.KeyBindings.Avalonia.csproj`. Delete the census of AsyncCoordination's dependents at
  `docs/ArchitectureGuide.md:327-329`, keeping the rule it supports.
- [x] **1.6 (XC-4, XC-5)** Apply D3 across the readmes, csproj descriptions, XML docs, guides and
  `Directory.Build.targets` comments; change each use only where it means that concept.
- [x] **1.7 (repo, docs/index.md)** The readme's build section says the solution needs the .NET 10 SDK (D6, checking
  `samples/` and `.github/workflows/build.yml` for the version). "Start here" in `docs/index.md` covers every Toolkit
  guide, in the shape of its other bullets.
- [x] **1.8 (KB-3, KB-4, LF-25, SF-6)** One home per fact:
  - `KeyBindingsGuide.md:314-318` drops the `KeyDisplayProfile` rules its XML doc owns, and the constructor-exception
    list at `:673-680` moves to the overrides section.
  - The shadow-order paragraph lives in `KeyBindingContextDesign.md` and the guide links it; the design note's section
    5 shrinks to what the guide does not say.
  - The FileWatching readme's dependency sentence and the LocalPaths readme's rule bullets become one-line pointers to
    their guides.
  - The sidecar-versus-IDE rationale of WorkspaceState lives once, in the guide.

## Batch 2 - Code fixes and hygiene

- [x] **2.1 (LF-21)** Apply D5 in `FileSnapshotWalker` (`EnumerationOptions.MatchCasing` and `EnumerateFiles`), delete
  `IsPlatformCaseInsensitive`, and add a test that a case-sensitive policy on Windows walks only the exact-case match.
  Fix any guide sentence the change makes wrong.
- [x] **2.2 (LF-22)** Delete the null check of the struct `pathComparison` in `FileSnapshotDiffer` and its `<exception>`.
- [x] **2.3 (SF-1)** `StateFileReader` probes the `.recovered` file with `File.Exists` before it opens it, so a read of a
  missing state file throws once, not three times. Behavior is unchanged; the existing tests prove it.
- [x] **2.4 (KB-1)** `KeyBindingDispatcher` keeps the pending chord once: delete `_pendingStrokes`, derive
  `HasPendingChord` from `PendingChord`, and build the candidate from `PendingChord.Strokes`.
- [x] **2.5 (SF-8, SF-9, SF-10)** One internal home for the Windows error codes of AtomicFiles; a
  `SymbolicLinkResolver.IsLink` for the three `LinkTarget is not null` checks; CodeKit's internal `FileSystemPrimitives`
  holds an `AtomicFilePrimitives` beside `MoveDirectory` instead of mirroring its delegates.
  Status: SF-8 and SF-10 are done. SF-9 is skipped: `SymbolicLinkResolver` is public and `InternalsVisibleTo` names only test
  assemblies, so an `IsLink` that WorkspaceState could call would be new public API for a one-line check.
- [x] **2.6 (PF-2, PF-3, QP-3)** `CommandMcpToolSet.Matches` returns early for an empty filter. Words-mode
  `TryMatchEveryWord` allocates its range lists on the first hit. `QuickPickController.RankAsync` writes the ranker call
  once.
- [x] **2.7 (XC-1, AC-4)** Move `CommandRunOutcome` into `CommandRunResult.cs`, as C9 says for a class result. Import
  `System.Diagnostics.CodeAnalysis` in `CommandMcpToolSet.cs`.

## Batch 3 - Structure and the Linux watcher

- [x] **3.1 (LF-20)** Apply D4 in `FileSystemWatcherSet`. Tests: the merged set registers one watcher per
  `IncludeSubdirectories` value, forwards a matching event, drops a non-matching one, and keeps the rename filter
  right. `docs/FileWatchingGuide.md` states the rule.
- [x] **3.2 (LF-23)** Group the FileWatching sources into `Watching/`, `Changes/` and `Snapshots/` with `git mv`, and
  leave the supervisor, its specification, its hooks and the factories at the root. The namespace stays
  `Nickelony.Toolkit.FileWatching` (S2). Fix every path that a doc or a guard names.
- [x] **3.3 (XC-9)** Move `RecordingOverrideStore.cs` and `FuzzyScorerTestHelpers.cs` from `tests/TestSupport` to
  `tests/Toolkit/TestSupport`, with the namespace the test rules give that folder, and update each linking project and
  `tests/TestSupport/README.md`.
- [x] **3.4 (KB-5)** The chord fixtures and the `Chord`, `Entry` and `Overrides` helpers of the three KeyBindings
  builder and detector test files have one home in the KeyBindings test support folder.

## Closing

- [x] **4.1** The Opus reviews of batches 1-2 and 3 ran, and each verified finding is fixed or rejected here with a
  reason.
  Status 2026-11-09: review fixes R1-R11 applied in 0a2ad80c, 4ec92e83 and e2ed9cd0.
  Status 2026-11-09: batch 3 review fixes T1-T6 applied in b1651aeb, 85fd4883, 1dfaf6aa and 8542aff2.
  Status 2026-11-09: the follow-up review of the fixes found nothing that holds the release; its Low items are fixed in
  the closing commit, where the snapshot walk reads `*.*` as `*` as the watcher does, so the two select the same files.
- [x] **4.2** Final gate: `dotnet build .\Nickelony.slnx --no-incremental` at 0 warnings and 0 errors, and
  `dotnet test .\Nickelony.slnx` with no failure outside the ones `BACKLOG.md` REPO-41 records.

## Rejected

| Finding | Why it is dropped |
| --- | --- |
| V2-5 asynchronous store saves | A save writes a small file on a user's rebind; making it async turns `Apply` and the recent-item record async for every host with no measured cost to fix, and an additive `SaveAsync` stays possible after 1.0. |
| V2-9 `FileWatchSupervisorSpecification` rename | No better name fits: it states what one supervisor watches, and its factories are inputs of that watch, not options or one call's request. |
| V2-9 `StopGate` namespace | `Requests` holds the admission gates; a namespace for one type would be the island the architecture guide warns against. |
| V2-9 `PrimaryModifierProfile.Default` | In both profiles `Default` is the parameterless instance, which is consistent; `ForCurrentPlatform` serves the platform choice. |
| QP-2 move the CodeKit modes out of the quick pick guide | The guide states that it covers them, and a host wiring quick open reads every mode in one place. |
| XC-2 rename the internal process factory | An internal test seam; a `...Launcher` name would collide with the public launcher it serves. |
| LF-24 flatten `RecoverFileWatcher` | PROVIDER-13 rewrites that path; refactoring it first is work done twice. |
| PF-1 parallel snapshot walk | 1.1 s for 50k unchanged files on a loaded machine, off the UI thread; parallelism adds risk to the walker for a background rescan. PROVIDER-36 keeps the opt-out. |
| PF-5 full re-sort per change | 10 ms off the UI thread at 50k files. |
| AC-1 nested `StopGate` scopes | No caller admits twice in one flow. |
| AC-2 reject helper in `CommandRunner` | Three short branches; a helper is churn. |
| KB-2 split the `Dispatch` remark | One contract in one paragraph; the length rules are aims. |
| KB-6 data rows for the conflict scenarios | Each assertion already names its scenario. |
| QP-4 empty-query sort | Measured at 6-9 ms for 50k items. |
| SF-3 hide the staged temporary file | Only a crash leaves it, and the guide says so. |
| Unix mode test for the staged file | It belongs to ATOMIC-1, which fixes the behavior it would test. |
| XC-8 redundant `TargetFramework` | REPO-39 owns it. |
| SF-9 `SymbolicLinkResolver.IsLink` | The resolver is public, so the helper would be new public API that wraps one BCL check. |
| Literal single-path specification under a case-sensitive policy on Windows | Only a host that picks a case-sensitive policy on a case-insensitive file system and names a file in the wrong case reaches it. |
| Rename `KeyChordTestHelpers` | It holds the chord, entry and override helpers of one test project; a longer name buys nothing. |
| The noun "UI toolkit" | D3 retires the adjective "toolkit-neutral"; "UI toolkit" for WPF or Avalonia reads plainly. |
| Subprocess runner and guard, `RootFolderWatchSupervisor` reuse, `LoggedServerText` copies | 2.0 ideas; each needs a new shared piece or package (D18). |
