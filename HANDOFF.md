# Handoff

What stays with the owner after [RELEASE_PREP_PLAN.md](RELEASE_PREP_PLAN.md). The plan's decision D7 settles the open
calls of the 2026-11-08 health check, Batch 5 takes the handoff items worth doing, and the rest were dropped as churn
or are already recorded in `BACKLOG.md`. Delete this file once these steps are done.

## Owner steps

- Push branch `overhaul`. The feed in `artifacts\packages` holds the 42 packages at `1.0.0-preview.50`, packed from
  `85fd9d46`; the first pushed run is the first that executes the symlink tests (WS-60).
- Review and commit tomb-gate4's branch `Nickelony/Toolkit-preview.50`. It moves every pin to `preview.50` and adopts
  `DocumentReplacementTargetOutcome.StateUnknown`, the `ProcessRunOutcome.StartFailed` result at its three compiler call
  sites (with three new tests), and one `UiDispatcher.FromCurrent()` captured at composition. Its solution builds, and
  TombLib.Tests (940) and TombEditor.Tests (368) pass.
- Decide whether tomb-gate4 replaces its two `Levenshtein` copies with `ApproximateMatcher`: the distances agree, but
  `FormSearch` ranks an empty object name by a different end index, and four of its projects would take a new package.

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
