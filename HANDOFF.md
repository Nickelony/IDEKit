# Handoff

What stays with the owner after [RELEASE_PREP_PLAN.md](RELEASE_PREP_PLAN.md). The plan's decision D7 settles the open
calls of the 2026-11-08 health check, Batch 5 takes the handoff items worth doing, and the rest were dropped as churn
or are already recorded in `BACKLOG.md`. Delete this file once these steps are done.

## Owner steps

- The repack with a new preview number, which also replaces the `preview.43` default of `VersionSuffix` in
  `Directory.Build.props`.
- The push of branch `overhaul`.
- The tomb-gate4 update. The plan adds `CommandDescriptor.MaxIdLength`, `CommandDescriptor.IsValidId`,
  `QuickPickPresenterHooks.ReportFault`, `QuickPickItem.Tag` on command palette items, `FuzzyMatchExtent` with the
  `FuzzyMatcher.Score` overload that reports it, `SymbolicLinkResolver.Resolve`, and
  `CancelPendingChordOnFocusLoss`. Changes an adopter meets:
  - A type that implements `IKeyBindingDispatcher` must add `CancelPendingChord`.
  - `KeyBindingOutcome.Unspecified` is `Unknown`, and `CommandRunOutcome` and `FileWatcherStartOutcome` gain an
    `Unknown` member, which an exhaustive `switch` without a default must handle.
  - `ProcessRunOutcome`, `ChildProcessBindOutcome`, every `Document...Outcome` enum of the document store and the view
    coordinator, `TextEditConversionOutcome`, `FormattingOutcome` and `CodeActionExecutionOutcome` gain `Unknown = 0`
    and renumber the members after it, so an exhaustive `switch` without a default must handle `Unknown` and no
    numeric value of them may be stored. `DocumentReplacementTargetOutcome` gains `Unknown = 0` for a result no
    operation returns, and the member that reported an undeterminable target state is now `StateUnknown`. In tomb-gate4,
    `TombLib.Scripting.UI/Editing/TextWorkspaceEditApplier.cs` (lines 75, 113, 123, 182) and
    `Tests/TombEditor.Tests/ScriptingStudio/TextWorkspaceEditApplierTests.cs` (line 286) use the old `Unknown` and
    change to `StateUnknown`.
  - A command id longer than `CommandDescriptor.MaxIdLength` is refused.
  - An atomic write through a symbolic link writes the link's target and keeps the link, and the replace ignores
    metadata-merge errors.
  - A workspace state folder or state file that is a link ends the write as `Failed`; a recovery file that is a link
    leaves the content in the staged file and the outcome `PublishStateUnknown`.
  - A quick pick `Refresh` while typed text is unanswered activates the first row instead of keeping the active one.
  - On Avalonia, a `KeyRepeatGate` forgets its held keys when focus moves into a popup of its scope, because the
    release of a key there never reaches the scope.

## Dropped

These findings are not filed, for the reason each bullet gives:

- **Names that already fit their role.** `FuzzyMatcher` and the matcher mode names (decision D7), `CommandMcpToolSet`
  (a set of tools that answers as one unit), `CommandRunState` (the live state of one run), `NoResult` (the result type
  of a command that returns nothing, beside `NoArguments`), `FileWatchSupervisorSpecification` (what one supervisor
  watches and builds), and `...Hooks` beside `...TestHooks`, which the vocabulary table defines apart.
- **Splits.** `QuickPickController`, `QuickPickRanker`, `CommandMcpToolSet` and `Nickelony.Toolkit.Subprocess` each
  hold one job; a split would move code without making it clearer.
- **Unifications with different semantics.** The three debouncers, the WPF and Avalonia memory of a consumed press,
  the shadowed-prefix maps of the key bindings, and one case-folding rule across the matchers.
- **Small duplicates without a home.** The surrogate-safe cut of a string, which five packages of three families
  write, has no package that all of them reference, and a same-path helper on `LocalPath` has one caller.
- **Surface nobody asked for.** `Succeeded` on more result types, `TextFileCodec.TryDecode` and a `Handled` helper
  for the key-binding outcome.
- **A raised `LangVersion`.** C# 12 is the version that .NET 8, the floor, supports; a later version on that target
  is not supported.
- **Costs no one meets.** A key press's 32-byte chord, the full re-sort of the file list on a pool thread, one walk and
  one `FileSystemWatcher` per specification, the debouncer's timer move per event, the tracker's marker scan, a missing
  state file's three first-chance exceptions, the staged-file flush (it runs after an asynchronous write, so on a pool
  thread), the eager request text of a run and the MCP listing's per-command string.
- **Edges no host reaches.** A `|` in a command id, an unreachable catch, a stale tracked entry after a version skip,
  the `/c:/` hoist on Unix, a passed-through `PublishStateUnknown`, Avalonia's `Handled` check before `Admit`, an
  elevated second administrator on the MCP pipe, MCP attachment totals, and the number of bindings in an override
  document.
- **Tests and docs of little worth.** The MCP absence checks that wait on a delay, a checked-in benchmark project, the
  resolution of a bare `FileName` (framework behavior), and the internal limits the commands guide states.

## Recorded elsewhere

The rest already have a `BACKLOG.md` entry: PROVIDER-13 (the rescan delta and the supervisor split), PROVIDER-36 (the
first capture), PROVIDER-59 (a deleted root), WS-67 (the shared walker policy), KEYS-25 (the pending-chord interface),
CORE-31 (marshaling `FilesChanged`), AGENT-10 and AGENT-15 (draining command runs), and REPO-39 (repeated csproj
properties).
