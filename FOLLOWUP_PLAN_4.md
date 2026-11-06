# Fourth follow-up plan: the last work before 1.0

Temporary handoff file at the repository root, written on the owner's request on 2026-10-28. It is not committed,
and the owner deletes it when every box is ticked. Nothing in it may leak into code, comments, guides, READMEs or
BACKLOG.md: no phase number, no item number, no decision id, no review id, no "plan" wording.

## 1. Purpose and cut rule

The final review's holds are fixed and the release floor holds (`temp/followup3/review/REPORT.md` section 10).
This plan takes what is left in BACKLOG.md and in the review findings that never reached it, and keeps only the
work that has to land before 1.0. After publication a breaking change costs a major version, while an additive
change ships in any minor release, so the plan holds:

1. every change of a public name, shape, member kind or namespace that would break a compiled host after 1.0
   (phase 2);
2. the defaults and contract statements that 1.0 freezes: a default changed after 1.0 changes what an existing
   host sees, and a growth route the docs leave unstated is read as closed (phase 3);
3. defects a host or user reaches in ordinary use, and diagnosed Edge defects whose fix is local (phase 4);
4. tests and guards that cannot fail, and the owner's clean-before-publish directive (phase 5);
5. doc sentences the code contradicts, and the security notes a 1.0 host needs (phase 6);
6. the backlog bookkeeping and the release itself (phases 7 and 8).

New features stay out, as do performance work, internal refactors, test-layout moves and every trigger-gated
item: each is additive and ships in a minor release. Section 5 lists where every backlog entry went.

## 2. Rules for the executor

- `AGENTS.md` is binding, and so are the owner's standing rules:
  - Never run `format.ps1`, `dotnet format` or CSharpier; the owner formats. Every report says that formatting
    was not run.
  - Never run `git checkout`, `git restore`, `git stash`, `git reset` on the working tree, `git clean`, or
    `git push`, and never use `sed -i`. Move files with `git mv`. Staging and unstaging are allowed.
  - Never touch `AGENTS.md`, `format.ps1` or `.editorconfig`.
  - A public change updates `PublicAPI.Unshipped.txt` and every doc it makes wrong in the same commit. Breaking
    changes are allowed: delete rather than obsolete.
  - Build and test before a commit, and keep failures that were already there apart from new ones.
- Commit per checkbox: finish the item, verify it, tick it here, commit it. An item that cannot finish gets a
  `Status <date>:` line under it instead of a tick. Commit trailer:
  `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Write the message with the Write tool; PowerShell
  `Set-Content` adds a BOM.
- Agents: Sonnet does the work (high or xhigh effort), never Haiku. Reviews run on Sonnet at xhigh.
- Worktrees: the Agent tool's own worktrees branch from the stale `main` and sit under `.claude/worktrees`, where
  the documentation guard reads their copy of `AGENTS.md` and fails. So the coordinator creates each worktree from
  `develop` outside the repository (`git worktree add -b fix/<topic> C:\lsw<n> develop`), the agent sets
  `$env:StanzaRepoRoot = 'C:\NoStanza'` so that parallel builds do not share the Stanza checkout, and commits on
  its branch. The coordinator cherry-picks the commits onto `develop`, runs the full gate with the analyzers, and
  removes the worktree (`rd /s /q \\?\<path>` when a path is too long).
- Gate: `dotnet build .\Nickelony.slnx`, `dotnet test .\Nickelony.slnx`, and the guards
  (`--filter TestCategory=Repository`). A behavior fix brings a regression test that fails before the fix.
- Adopter: tomb-gate4 (`C:\Users\Nicke\source\repos\tomb-gate4`) is updated once, after the library settles
  (8.3). Each breaking item names in its report the adopter files it breaks, found by grep. The overhaul's
  `temp/overhaul/renames.tsv` (with its `# adopter:` notes), `temp/overhaul/behavior.md` and
  `temp/overhaul/adopter-check.txt` hold what the adopter needs from the renames; a breaking item here adds its
  own rows and lines to them.
- Names and paths: this plan runs on the names of the overhaul (`OVERHAUL_PLAN.md`), and the review ids and the
  triage table cite the paths of before it, which `temp/overhaul/renames.tsv` maps.
- Order: phases 0 to 12 of the overhaul come first. Phases 2 to 7 here then run with phase 13 of the overhaul
  alongside, and an API gap that phase finds lands here as a small library item.

## 3. Where the repository stands

- `develop` at `0f729b1d`, nothing pushed, before the overhaul. Gate then: build 0 errors with no CA or RS warning
  in `src`; 35 test assemblies, 12,343 passed, 0 failed, 29 skipped; 99 repository tests. Item 1.1 takes the
  baseline again from the tree after phase 12 of the overhaul, and the numbers in this section are the earlier ones.
- Warnings left: 887 nullable warnings (CS8602, CS8604) in test projects, 6 CA1859 and 2 MSTEST0032 in tests and
  `shared/Samples`, and the Stanza layout warnings of the fix files, which wait for the owner's format pass.
- `Directory.Build.props` sets `VersionPrefix` 1.0.0 and a default `VersionSuffix` of `preview.43`, and composes
  `Version` as prefix, dash and suffix, so no build produces a plain `1.0.0` today.
- The review triage of 2026-10-28 found 177 Low, Edge or suggestion findings open and not in BACKLOG.md: 22 that
  break public API, 4 bugs, 38 doc, 33 test, 51 internal, 18 rule and 11 feature. The table with each finding's
  file and fix is `temp/followup3/review/raw/triage-open-findings.md`; the ids below are its review ids.

## 4. Decisions

Each decision is made here with its reason, so an item does not stop to ask. The owner can overturn one before its
phase starts. The ids keep their numbers, so D10 and item 2.7 are absent: the overhaul moved the types they named.

- **D1 - Naming against the CONVENTIONS vocabulary.** Rename a public type or member when the role word of its
  name misnames its job; widen the CONVENTIONS row when the name reads right and the row is too narrow. Applied:
  - `IBookmarkSource` loses `ToggleBookmark` to an interface of its own, because a source does not act;
    `ITextCharSource` and `ITextEditVersionSource` keep their names, and the Source row is widened to data a
    reader pulls.
  - `CompletionEditorContext`, `ICodeActionCommandRunner`, `ICodeActionResolver`, `IWorkspaceSymbolResolver`
    and `MarkdownRenderer` keep their names; the Context, Runner, Resolver and Renderer rows are widened, because
    "resolve" is the LSP term and the others read right.
  - `LineDiffResult`, `AutoClosingResult` and `TextEditSkipResult` are values, not envelopes, so each is renamed
    to the noun of its value (for example `LineDiff`); the item picks each noun and lists it in its commit.
  - `LatestRequestGate.BeginRequest` becomes `Begin`, the verb of `KeyedLatestRequestGate<TKey>.Begin`.
  - The internal `TextLineIndexBuilder` becomes `TextLineMapBuilder`, so the public `TextLineMap` keeps its name.
  - The `LanguageServerClientOptions` delegates `SettingsProvider`, `ClientCapabilitiesProvider`,
    `InitializationOptionsProvider` and `SessionStartNotificationsProvider` become `...Factory`, because a
    Provider in this tree answers a request record.
- **D2 - Kept public for the adopter.** `TextEditorEditTarget` (both bindings) and `ThemeCatalog<TTheme>` stay
  public and where they are: tomb-gate4 builds its workspace view on the first and loads its Lua themes through the
  second. Their surface rows name that use, and the tier rule states the theme catalog's place in
  `Nickelony.CodeKit.Editor`. The same holds for `DocumentSymbolOutlineBuilder`, which tomb-gate4 uses in four
  files: it stays, and the guide says it serves editor hosts.
- **D3 - One startup result per caller.** `ILanguageServerClient.EnsureStartedAsync` returns a result that carries
  the readiness and the failure of that caller's start, and `LastStartupException`, a last-writer-wins property,
  goes. A caller that waited behind another start gets that start's result.
- **D4 - Options bags in the K1 shape.** `FormattingOptions`, `DocumentOpenOptions` and
  `RegexHighlightingDefinitionOptions` become init-only, validated bags with a `Default`, and the positional
  constructors go, because a positional parameter added after 1.0 breaks a compiled caller. tomb-gate4 builds
  `DocumentOpenOptions` in 13 files, which 8.3 updates.
- **D5 - No public constant that a caller compiles in.** `IndentationDetector.MaximumScannedLineCount`,
  `IndentationOperations.MaximumSize` and `TextIncrementalEditCalculator.MaximumDiffLineCount` become static
  read-only properties. `KeyBindingOverrides.CurrentVersion` already is one, and the item states which document
  versions the store reads.
- **D6 - Defaults that 1.0 freezes.**
  - A completion window closes when a later answer has no items (INTEL-38): the option defaults to closing,
    because a window that keeps the items of an earlier position commits the wrong text.
  - A workspace edit that carries a document version is checked against the store by default (INTEL-27), because
    an edit planned against older text corrupts the document.
  - The Roslyn project auto-load gets a bound by default (review S8-2, S8-sugg-7): the walk is unbounded today and
    the server evaluates MSBuild in whatever folder it is given. The item measures a large tree, picks the bound,
    and the Roslyn guide gives the trust rule.
  - The trigger characters of a provider keep opening completion by default (INTEL-40 stays out), because that
    is what LSP asks for, so the option it proposes is additive.
- **D7 - The growth contract.** The evolution section of `docs/ArchitectureGuide.md` states:
  - every public `...Outcome` enum can grow, so a host switch keeps a default branch, unless its remarks say the
    set is closed by definition;
  - a `...FailureCodes` string set is open;
  - each host-implementable interface grows by a default member or a sibling interface;
  - a hooks or profile type grows by an optional init-only property, never a `required` one;
  - the version policy: lockstep versions across the packages, the persisted formats and log event ids as
    contracts, and dependency majors.
  Each enum and interface states its rule in its remarks where it differs from the default.
- **D8 - Splits that remove members.** `KeyBindingPlatformProfile` splits into a primary-modifier record and a
  labels record (KEYS-43), and `HoverPopupTheme` and `SignatureHelpPopupTheme` merge into one popup theme in each
  binding (S5-2), because both remove public members and so cannot wait.
- **D9 - Cancellation on the supervisor.** `FileWatchSupervisor.EnsureWatcherStartedAsync`, `RescanAsync` and
  `FileSnapshotTracker.CaptureTrackedSnapshot` take a `CancellationToken` (A2-sugg-5), so a canceled provider start
  releases its gate.
- **D11 - Test warnings are fixed, not suppressed.** The 887 nullable warnings come from a few shared patterns
  (most in the Documents, Documents.Views, Lsp.Provider, Lsp.Client and Toolkit.Subprocess suites); the item fixes
  each pattern at its root without a `!` the conventions forbid.
- **D12 - The 1.0 version.** `Directory.Build.props` composes `Version` from the prefix alone when the suffix is
  empty, and the release sets the suffix empty. The install lines drop `--prerelease`, and "preview" leaves the
  pages (A4-8).
- **Out by decision:** the client-profile split of `LanguageServerProfile` (S7-sugg-6, a redesign the
  `Create(profile, roots, client)` remarks already explain), `BuildSettings` taking `object` (S8-sugg-2, loses
  the type), dropping `required` from the defaulted profile hooks (S7-3, additive after 1.0), the specification
  factories moving to the hooks (S2-sugg-7), distinct startup failure codes (A4-S3, additive once D7 opens the
  code set), and `IKeyBindingResolver`, which the dispatcher takes as its extension point.

## 5. Backlog disposition

### In this plan

| Entry | Phase | Why now |
| --- | --- | --- |
| KEYS-43 | 2 | The split removes public members (D8). |
| INTEL-38, INTEL-27 | 3 | Their defaults change (D6). |
| INTEL-37 | 4 | Ordinary typing reaches it (P2 bug). |
| EDITOR-128 | 4 | Ordinary use against LuaLS reaches it; cause unknown. |
| KEYS-45, WATCH-1 | 4 | Diagnosed defects with a local fix. |
| WS-59, KEYS-46, WS-60 | 5 | A test that cannot fail, and documented behavior no test pins. |
| REPO-17 | 5 | The build must be clean before publication. |
| REPO-1 | 5, 8 | The Linux leg has never run; the first push proves it. |
| KEYS-40 | 6 | The guide and the sample disagree; the helper stays out. |
| REPO-14, REPO-11 | 8 | The release itself; REPO-11's badge check follows publication. |

### Out of this plan, and why

- **Features (additive):** CLIENT-1, CLIENT-2, CLIENT-3, CLIENT-4, CLIENT-8, CLIENT-12, CLIENT-14, CLIENT-18,
  CLIENT-25, CLIENT-27, CLIENT-37, PROVIDER-18, PROVIDER-19, PROVIDER-37, PROVIDER-38, LUA-1, LUA-2, ROSLYN-1,
  ABS-2, ABS-3, ABS-5, CORE-6, CORE-10, CORE-12, CORE-15, CORE-16, CORE-24, CORE-25, CORE-26, WS-2, WS-11, WS-17,
  WS-18, WS-24, WS-27, WS-29, WS-48, WS-49, WS-50, WS-51, WS-52, WS-53, WS-54, WS-56, EDITOR-5, EDITOR-9,
  EDITOR-10, EDITOR-12, EDITOR-13, EDITOR-19, EDITOR-24, EDITOR-26, EDITOR-33, EDITOR-55, EDITOR-56, EDITOR-57,
  EDITOR-58, EDITOR-59, EDITOR-62, EDITOR-67, EDITOR-83, EDITOR-97, EDITOR-110, EDITOR-129, EDITOR-130,
  EDITOR-131, EDITOR-132, EDITOR-133, EDITOR-134, EDITOR-135, EDITOR-139, INTEL-3, INTEL-4, INTEL-5, INTEL-20,
  INTEL-21, INTEL-23, INTEL-28, INTEL-29, INTEL-30, INTEL-31, INTEL-32, INTEL-33, INTEL-34, INTEL-35, INTEL-39,
  INTEL-40, KEYS-3, KEYS-4, KEYS-5, KEYS-10, KEYS-12, KEYS-14, KEYS-22, KEYS-25, KEYS-29, KEYS-30, KEYS-31,
  KEYS-41, KEYS-44, KEYS-47, PROC-1, PROC-2, PROC-5, AGENT-1, AGENT-2, AGENT-3, AGENT-4, AGENT-7, AGENT-8, AGENT-9,
  AGENT-10, AGENT-11, AGENT-12, EDITOR-140, WS-61, PATH-1, FUZZY-1, LOC-1, SHELL-1, SHELL-2, SERVER-1.
  WS-48 (the store keeps the documents an apply opened) is the strongest of them; its fix is a sibling
  interface, so it ships in a minor release. AGENT-12 changes the fixed set of bridge tools, so the owner decides it;
  adding a tool is additive, so it stays out.
- **Performance:** CLIENT-16, CLIENT-32, CLIENT-38, PROVIDER-13, PROVIDER-14, PROVIDER-27, PROVIDER-29,
  PROVIDER-35, PROVIDER-36, ABS-6, CORE-1, CORE-2, CORE-3, CORE-5, CORE-7, CORE-18, WS-4, WS-8, WS-26, WS-30,
  WS-36, EDITOR-1, EDITOR-7, EDITOR-16, EDITOR-29, EDITOR-34, EDITOR-39, EDITOR-44, EDITOR-47, EDITOR-49,
  EDITOR-60, EDITOR-69, EDITOR-77, EDITOR-79, EDITOR-103, INTEL-1, INTEL-7, INTEL-9, INTEL-10, INTEL-12, INTEL-19,
  KEYS-13, KEYS-17, KEYS-18, KEYS-24, KEYS-35, KEYS-36, PROC-3.
- **Internal refactor and hygiene (no public effect):** REPO-23, REPO-24, REPO-26, CLIENT-28, PROVIDER-9,
  PROVIDER-15, PROVIDER-48, PROVIDER-50, PROVIDER-51, PROVIDER-54, WS-47, WS-55, EDITOR-48, EDITOR-64, EDITOR-68,
  EDITOR-72, EDITOR-89, EDITOR-138, INTEL-13, INTEL-36, REPO-27, REPO-28, CLIENT-39, PROVIDER-55, AGENT-5 (the sample only).
- **Tests that add coverage:** CLIENT-15, PROVIDER-43, PROVIDER-52, WS-5, EDITOR-30, EDITOR-35, EDITOR-41,
  EDITOR-81, EDITOR-114.
- **Bugs that wait for a trigger or are opt-in:** PROVIDER-5 (a storm of renames), EDITOR-8 (no host swaps
  documents yet), EDITOR-37 and EDITOR-38 (opt-in options whose defaults stay) and AGENT-6 (a bug of the sample's
  rename, with no library member involved).
- **Docs and decisions:** REPO-9, REPO-10 (the owner's width choice, apart from wording), WS-23, EDITOR-28.
- **Platform:** CLIENT-36 (the non-Windows guard is documented as a no-op; an opt-in guard is additive).

### Review findings not in BACKLOG.md

The plan takes the review findings that break public API (phase 2), the bugs (phase 4), the tests and guards that
cannot fail (phase 5) and the false or missing contract sentences (phase 6). Phase 7 files the rest: the internal,
test-layout, rule and feature findings, and the doc findings that improve a page without correcting it.

## 6. Phases

### Phase 1 - Pre-flight

- [ ] **1.1 Baseline.** Record the gate on the tree after phase 12 of the overhaul (build, warnings by id, test
      totals, guards) in `temp/followup4/baseline.md`, and confirm that `C:\lsxb` and `C:\lsxp` are gone or the
      owner keeps them. Done when the baseline file exists.

### Phase 2 - The 1.0 shape: breaking changes

Each item updates the PublicAPI baselines, the samples, the guides and READMEs, and the surface guard rows it
touches, and lists the tomb-gate4 files it breaks.

- [ ] **2.1 Startup result (D3).** Replace `bool EnsureStartedAsync` and `LastStartupException` on
      `ILanguageServerClient` with a per-caller start result, and move the provider and the samples onto it.
      Done when two callers whose starts fail differently each see their own failure, covered by a client test.
- [ ] **2.2 Options bags (D4).** Convert `FormattingOptions`, `DocumentOpenOptions` and
      `RegexHighlightingDefinitionOptions` to the K1 shape, and drop the sentence of ABS-2 that names the positional
      form. Done when `OptionsShapeGuardTests` holds the three without an allow-list row.
- [ ] **2.3 Constants (D5).** Turn the three public constants into static read-only properties and state the
      versions the override store reads. Done when no public `const` is left outside a protocol name class such as
      `LspMethodNames`, checked by a guard.
- [ ] **2.4 Names (D1).** Apply every rename and row change of D1, with `git mv` for the files. Done when the
      vocabulary report lists none of the D1 names, and the CONVENTIONS rows match.
- [ ] **2.5 Splits (D8).** Split `KeyBindingPlatformProfile` and merge the two popup themes per binding. Done when
      both are in, and the parity guard holds for the merged theme.
- [ ] **2.6 Supervisor tokens (D9).** Add the tokens and pass the provider's start token through. Done when a
      canceled provider start releases the start gate while a capture runs, covered by a test.
- [ ] **2.8 Adopter rows (D2).** Rewrite the surface rows of `TextEditorEditTarget` and `ThemeCatalog<TTheme>`
      with the adopter's use, state the theme catalog's place in the tier rule, and say in the guide that
      `DocumentSymbolOutlineBuilder` serves editor hosts. Done when the rows cite the use and the guards pass.

### Phase 3 - Defaults and the growth contract

- [ ] **3.1 Close on an empty answer (INTEL-38, D6).** Add `CompletionControllerOptions.ClosesOnEmptyAnswer`,
      default `true`. Done as the entry says, with the default inverted.
- [ ] **3.2 Versioned workspace edits (INTEL-27, D6).** Carry the server's document version through
      `TextDocumentEdit`, check it against the store version the request synchronized, and report a moved version
      as a `DocumentChanged` plan issue, on by default with an option to turn it off. Done as the entry says.
- [ ] **3.3 Roslyn auto-load bound (D6).** Measure the project walk on a large tree, set the default bound of
      `AutoLoadProjectsMaximum`, make the walk cancelable, and add the trust rule to the Roslyn guide. Done when the
      default is bounded, the measurement is in the item's report, and the guide states the rule.
- [ ] **3.4 Growth contract (D7).** Write the evolution text, the remarks of each enum and interface whose rule
      differs, and the README sentence on what the versions promise (A3-5, A3-sugg-1, A3-q3, A4-S5, A4-8). Done when
      every public `...Outcome` enum and every host-implementable interface is covered by the default or its own
      remark.

### Phase 4 - Defects

- [ ] **4.1 INTEL-37** as the entry says.
- [ ] **4.2 EDITOR-128.** Drive both sample heads against LuaLS with the provider log and the presenter's refusals
      recorded, find the cause, then fix it or document it. Done as the entry says.
- [ ] **4.3 KEYS-45** as the entry says.
- [ ] **4.5 WATCH-1.** Start the watcher outside the supervisor lock with a disposed flag and a rule for a failure
      another thread reports during the start; prove it with a fake watcher that reports from another thread, run
      in a loop. Done as the entry says.
- [ ] **4.6 Joiner miscounted as a failed start (A2-11).** Gate `RegisterFailedStartupAttempt` in
      `ProviderLifecycleCoordinator` by `ownsAttempt`, as the cancellation catch is. Done when a joiner whose watch
      restore throws counts no failed start, covered by a test.
- [ ] **4.7 A resolve that reaches a restarted server (S8-1).** Fence the code-action and completion resolves on
      the connection generation, as `WorkspaceSymbolOffer` does. Done when a resolve across a restart returns the
      fallback without a request to the new server, covered by a test.
- [ ] **4.8 Caret-to-pointer parity (A1-4).** Give `TryMoveCaretToMousePosition` the same bounds rule in both
      bindings. Done when the shared editor tests pin the rule for each engine.
- [ ] **4.9 WS-62.** Reproduce the empty views of the soak test from its seed or under a stress run, because a view that
      misses the last text of its document would lose work. Done as the entry says.

### Phase 5 - Tests, guards and a clean build

- [ ] **5.1 Test warnings (D11).** Fix the nullable, CA1859 and MSTEST0032 warnings of the test projects and
      `shared/Samples`. Done when the full build reports none of them.
- [ ] **5.2 REPO-17** as the entry says.
- [ ] **5.3 Tests that cannot fail.** WS-59; `LatestRequestGateTests...NeverApplyMoreThanOneWinner` counts its
      winners (A2-7); the unconditional `Assert.Inconclusive` placeholders of the Avalonia suites are replaced by a
      stated divergence or deleted (S4-A4). Done when each fails with its guarded behavior removed.
- [ ] **5.4 Guards that pass vacuously.** Make `ReferenceUsageGuardTests` credit only a resolved type use (X3-5);
      read the build targets a guard names instead of their text (X3-6); require a guide for each `scenario:` row
      (X3-9); fix the type-line count and the dead clause (X2-1, X2-2); reword the `DidChangeConfigurationParams`
      row (S6-3). The found-at-least-one floors of `EngineParityGuardTests`, `NamespaceCycleGuardTests` and
      `TestClassGuardTests` (X3-7, S9-edge-1) are in place already. Done when each guard fails on a planted
      violation.
- [ ] **5.5 Pins.** KEYS-46 and WS-60, as the entries say.
- [ ] **5.6 REPO-1.** Root the Toolkit.FileWatching, Lsp.Provider and Lsp.Provider.Abstractions suites at a
      temporary path and add them to the `linux` job. The push in 8.5 proves the job. Done when the suites pass on Windows from a temporary
      root and the job lists them.

### Phase 6 - Docs the code contradicts, and the 1.0 notes

- [ ] **6.1 False sentences.** Correct each against the code: the folder-graph root (S7-note-1), the wire
      exposures (S6-note-1), the linked-source cases (S4-note-1), `{Feature}ContextConversion` (S8-note-1), the
      "host-owned" bridge in the build targets (S3-note-4), CONVENTIONS S1 (X2-4), the quick-pick import row (X2-5),
      "final line terminator" (X1-4), the restore-failure claim against NU1608 (A4-S1), the event overlap and
      disposal rules of the provider events (S7-sugg-5), and the census lists of `EditorBindingGuide.md` (A1-C1).
      Done when each sentence matches the code it describes.
- [ ] **6.2 KEYS-40.** Make the guide and the sample agree on the chord-cancel triggers. Done when they agree.
- [ ] **6.3 Security notes.** A threat-model paragraph in `docs/ConsumerIntegration.md` (the trust prompt, the
      Roslyn project load, `serverExecutablePath`), the UNC and device-path behavior of server URIs (A4-6), and the
      Avalonia major the packages need (A4-S6). Done when each has one home and the other pages link it.
- [ ] **6.4 BACKLOG text.** Replace "P12 drive" with a plain description (A3-sugg-8), move CORE-26 under its
      package (S1-note-4), and say how `didSave` reaches the provider in CLIENT-18 (A3-sugg-7b). Done when the
      guards pass and no backlog entry names a plan id.

### Phase 7 - Backlog bookkeeping

- [ ] **7.1 File the rest of the review.** File the open review findings that this plan does not take, one entry
      per theme (internal duplication, test layout, vocabulary rows, host ergonomics, page structure), each with the
      ids' files and fixes. Done when every open finding of the triage is in an entry or in this plan.
- [ ] **7.2 Delete what landed.** Delete each entry this plan completed, and check that the header's additive
      statement holds for every entry left. Done when no entry names landed work.

### Phase 8 - Closing the release

This phase starts only after item 13.6 of the overhaul passes.

- [ ] **8.1 Follow-up review.** Two Sonnet xhigh reviewers read only the diff of this plan (from the commit that
      ends phase 12 of the overhaul to `HEAD`), one for behavior and one for structure and docs, under
      REVIEWING's "Closing a release". Done when no finding of Medium or above is open.
- [ ] **8.2 [owner] Format pass** over the changed files, then the gate once more.
- [ ] **8.3 Adopter.** Update tomb-gate4 to the settled API on its local branch, build it and run its tests, from
      the tables of the overhaul and the rows this plan added (section 2). Done when it builds with 0 errors and its
      tests pass.
- [ ] **8.4 Version (D12).** Compose `Version` from the prefix alone when the suffix is empty, set the suffix empty
      for the release, and drop `--prerelease` from the install lines. Done when `dotnet pack` produces `1.0.0`
      packages.
- [ ] **8.5 [owner] REPO-14 and the push.** Repack the feed from the settled tree, spot-check it, push once item
      14.1 of the overhaul (the repository rename and the icons) is done, and confirm the Windows and Linux jobs
      pass (REPO-1).
- [ ] **8.6 [owner] Publish**, then REPO-11's badge check, and delete this file.

## 7. Open questions for the owner

- `AGENTS.md` does not say that the build needs the .NET 10 SDK (review S9-note-1). The file is the owner's.
- D1 to D12, without D10, stand unless the owner overturns one before its phase starts.
