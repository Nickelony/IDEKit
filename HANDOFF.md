# Handoff

What stays with the owner after [RELEASE_PREP_PLAN.md](RELEASE_PREP_PLAN.md). The plan's decision D7 settles the open
calls of the 2026-11-08 health check, Batch 5 takes the handoff items worth doing, and the rest were dropped as churn
or are already recorded in `BACKLOG.md`. Delete this file once these steps are done.

## Owner steps

- The format pass over the files the plan changed.
- The repack with a new preview number, which also replaces the `preview.43` default of `VersionSuffix` in
  `Directory.Build.props`.
- The push of branch `overhaul`.
- The tomb-gate4 update: the plan adds `CommandDescriptor.MaxIdLength`, `QuickPickPresenterHooks.ReportFault` and
  `QuickPickItem.Tag` on command palette items, and refuses command ids past 256 characters.

## Dropped

These findings cost more to change than they return, so they are not filed:

- **Renames and splits.** `FuzzyMatcher` and the matcher mode names, the internal names `CommandMcpToolSet`,
  `CommandRunState` and `NoResult`, `FileWatchSupervisorSpecification`, the two senses of `...Hooks`, and splitting
  `QuickPickController`, `QuickPickRanker`, `CommandMcpToolSet` or `Nickelony.Toolkit.Subprocess`.
- **Unifications with different semantics.** The three debouncers, the WPF and Avalonia memory of a consumed press,
  the shadowed-prefix maps of the key bindings, and one case-folding rule across the matchers.
- **Small duplicates.** The `IsValidId` check of the MCP bridge, the surrogate-safe cut of a string, the two
  "No matching results" defaults, and a same-path helper on `LocalPath`.
- **Surface nobody asked for.** `Succeeded` on more result types, `TextFileCodec.TryDecode`, a `Handled` helper for the
  key-binding outcome, and a raised `LangVersion`.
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
