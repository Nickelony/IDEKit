# Handoff

The findings of the 2026-11-08 Toolkit health check (`overhaul` at `4af3ca64`) that
[RELEASE_PREP_PLAN.md](RELEASE_PREP_PLAN.md) does not take. Each id is the health check's, and the evidence for each is
in `temp/healthcheck2/digest.md`. "Recorded" names the `BACKLOG.md` entry that already holds the item. File the rest in
`BACKLOG.md` when you agree with it, and delete this file once it is empty.

## Your calls

- **QP-N1, QP-N2.** `FuzzyMatcher` is a subsequence scorer inside a package whose name covers three matchers, and
  `QuickPickFilterMode.Fuzzy` maps to `FuzzyMatchMode.Text`. A rename such as `SubsequenceMatcher` is breaking; the three
  matchers also fold case three ways.
- **KB-10.** `KeyBindingOutcome.Unspecified` is never returned. Delete it, or keep the zero-value guard its remarks give.
- **XC-25.** `Succeeded` exists on `FileWatcherStartResult` and `ProcessRunResult` only. Adding it to the other result
  types needs a meaning per type, such as whether a missing state file is a success.
- **AC-S1.** The MCP pipe admits the owner of the process token, which is the Administrators group for an elevated
  process. Admitting `identity.User` instead narrows it to the user; the plan documents today's behavior.
- **AC-S3.** A failed run sends the host's exception message to the agent verbatim. Add a redaction option, or a
  threat-model sentence.
- **SF-2.** Resolving a symlinked destination before staging changes what a save on Unix writes; the plan documents
  today's behavior.
- **PF-1, first capture.** A capture with no change now reuses fingerprints, but the first capture still opens and
  hashes every file: about 10 s at 50,000 files on a machine with real-time scanning, off the UI thread, while
  `EnsureWatcherStartedAsync` waits. A first capture could fingerprint only the files written within the reuse margin
  of its start and store a marker for the rest. That needs a reserved value or a flag on the public
  `FileSnapshotEntry.ContentFingerprint`, and an apply that honors the reuse rule, or an attribute-only event turns a
  marker into a false `Changed` at the next recovery. Recorded PROVIDER-36 holds the rest of the capture cost.
- **XC-32.** `Directory.Build.props` pins `VersionSuffix` to `preview.43`; set it at the repack.

## Correctness

- **LF-1.** A deleted watch root on Linux and macOS may leave a watcher that raises no error and reports nothing.
  Suspected; add a real-watcher test to Recorded PROVIDER-59.
- **LF-3.** `RescanAsync` dispatches the delta with the caller's token after the capture published, so a host that
  honors a cancellation loses the delta. Recorded PROVIDER-13.
- **Edges.** KB-1 (a custom resolver can grow the chord buffer past 8 strokes and throw), KB-2 (a comment overclaims
  the consistency of a racing `Validate`), KB-3 (Avalonia checks `Handled` before `Admit`), AC-C2 (a `|` in a command
  id), AC-C3 (an unreachable catch), LF-4 (a stale tracked entry after a version skip), LF-5 (the `/c:/` hoist on
  Unix), SF-4 (an update passes `PublishStateUnknown` through without a reread).

## Architecture

- **XC-21.** Debouncing is written three times (`DispatcherDebouncer`, `FileChangeDebouncer`, Lsp's
  `DocumentRefreshDebouncer`) with different semantics. A thread-agnostic `TimeProvider` debouncer in
  `AsyncCoordination.Threading` could serve the two that run off the UI thread.
- **XC-22.** `FileWalker` and `FileSnapshotWalker` repeat one enumeration policy; share it with Recorded WS-67.
- **XC-23.** `Nickelony.Toolkit.Subprocess` answers two questions, the runner and the child-lifetime guard; a 2.0 list
  item.
- **KB-7.** The memory of a consumed press is a `ConditionalWeakTable` on WPF and a `KeyRepeatGate` on Avalonia.
- **AC-A1.** `CommandMcpToolSet.cs` holds four concerns in 452 lines; split it before AGENT-8, AGENT-12 and AGENT-14.
- **AC-A2.** `IsValidId` is repeated in the MCP project, and the surrogate-safe cut of a string has five copies across
  the families.
- **LF-6, LF-7.** `FileWatchSupervisor` is 649 lines (Recorded PROVIDER-13), and the debouncer and the dispatcher share
  the retry state.
- **QP-R2, QP-R3.** `QuickPickController` (760 lines) and `QuickPickRanker` (443 lines) could lose their selection and
  comparer concerns.
- **XC-34.** `LocalPath` has no same-path helper, so the bookmark sidecar compares full paths by hand.
- **KB shadowed prefixes.** About 80 lines of `KeyBindingMapBuilder` and `PublishedSnapshot` avoid one false `Pending`;
  offering the always-active bucket unconditionally would delete them.

## Names and contracts

- **AC-N1.** `CommandMcpToolSet`, `CommandRunState` and `NoResult` are internal names that mislead.
- **LF-9, LF-10.** `FileWatchSupervisorSpecification` carries factories, and `...Hooks` means owner callbacks while
  `...TestHooks` means test observers.
- **KB-9.** The pending-chord members have no shared interface. Recorded KEYS-25.
- **SF-C1.** `TextFileCodec.TryDecode` would delete the translating try/catch of its consumer.
- **QP-K2.** "No matching results" and "unsaved" are defaults written in more than one place.

## Tests

- **AC-T2.** MCP absence checks rest on `Task.Delay(300)`.
- **AC-T3.** No test calls `UiDispatcher.Schedule` from a thread that is not the dispatcher's.
- **LF-11.** No test for a failure during the first capture, nor a real-watcher test for a deleted root.
- **SF-T1.** No Linux test for a symlinked destination.
- **Benchmarks.** Nothing in `tests/` measures scoring, ranking or capture. The harness of the health check sits in a
  session scratchpad; a checked-in micro-benchmark would catch regressions. Recorded CORE-30 for the ranker.

## Docs

- **LF-15.** How a bare `FileName` resolves on each platform is undocumented; verify against the runtime first.
- **REPO-40.** About 40 percent of `docs/KeyBindingContextDesign.md` restates the API. Recorded.
- **AC-D2.** `docs/CommandsGuide.md` states the internal page size and timeouts, which drift with the code.

## Performance

- **PF-2.** The ranker sorts every match to show 1,000 and calls `TryMatch` on each tied candidate: 65 to 85 ms and
  about 20 MB of garbage per loose keystroke at 50,000 items, on a pool thread. Top K plus a cheap tie-break key.
  Recorded CORE-30.
- **PF-4.** A key press allocates 32 B for the chord.
- **PF-5.** `FileListTracker` re-sorts all items after one change, 9 to 14 ms at 50,000.
- **PF-7, LF-17.** Each specification walks the tree and owns a `FileSystemWatcher`.
- **LF-18, LF-19.** The debouncer moves its timer on every event, and the tracker scans its markers on each operation.
- **SF-P1, SF-P2.** A missing state file costs three first-chance exceptions per read, and the staged-file flush blocks
  inside an async method.
- **AC-P1, AC-P2.** The request text of a run is built eagerly, and the MCP listing builds a string per command.

## Security

- **AC-P3.** Attachments have a per-file cap and no cap on count or total.
- **SF-S1.** A planted state folder in a hostile workspace redirects the state writes.
- **KB-17.** An override document can hold any number of bindings per entry.

## Host integration

- **KB-18.** Every host cancels a pending chord on Escape and focus loss and turns the outcome into `e.Handled`; an
  adapter hook and a helper would do it.
- **CommandRunner drain.** A `Start` run cannot be canceled or awaited at shutdown; extends AGENT-10 and AGENT-15.
- **CORE-31.** Hosts marshal `FilesChanged` to `Refresh` by hand. Recorded.

## Build and language

- **XC-30.** Some csproj files repeat `TargetFramework`. Recorded REPO-39.
- **LangVersion.** `Directory.Build.props` pins C# 12; C# 13 and 14 bring `field` and `params` collections with no new
  runtime.

## Owner steps

- The format pass, the repack with a new preview number, the push, and the tomb-gate4 update.
