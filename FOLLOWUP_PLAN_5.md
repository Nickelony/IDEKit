# Fifth follow-up plan: the last work before 1.0

Temporary handoff file at the repository root, written on 2026-11-01 for the owner. It replaces
`FOLLOWUP_PLAN_4.md`, which the owner deletes, and every claim in it was rechecked against branch `overhaul`
at `3535662a`, the tree after `OVERHAUL_PLAN.md` through its phase 12. It is not committed, and the owner
deletes it when every box is ticked. Nothing in it may leak into code, comments, guides, READMEs or
BACKLOG.md: no phase number, no item number, no decision id, no review id, no "plan" wording.

## 1. Purpose and cut rule

The overhaul is done through its phase 12 except the owner's format pass (12.5), and its API review is closed:
no High or Medium finding of `temp/overhaul/api-review-11.1.md` is open, and this plan does not reopen one.
This plan takes what is left in BACKLOG.md and in the review findings of `temp/followup3/review/` that never
reached it, and keeps only the work that has to land before 1.0. After publication a breaking change costs a
major version, while an additive change ships in any minor release, so the plan holds:

1. every change of a public name, shape, member kind or namespace that would break a compiled host after
   1.0 (phase 2);
2. the defaults and contract statements that 1.0 freezes: a default changed after 1.0 changes what an existing
   host sees, and a growth route the docs leave unstated is read as closed (phase 3);
3. defects a host or user reaches in ordinary use, and diagnosed Edge defects whose fix is local (phase 4);
4. tests and guards that cannot fail, and the owner's clean-before-publish directive (phase 5);
5. doc sentences the code contradicts, and the security notes a 1.0 host needs (phase 6);
6. the backlog bookkeeping (phase 7);
7. the entries that 1.0 freezes although the backlog called them additive: an entry the table of
   `docs/ArchitectureGuide.md` classes as breaking, a default that its additive form would lock until 2.0, and
   a small entry whose additive form leaves a permanent wart (phase 7A, decision D13);
8. the release itself (phase 8).

New features stay out, as do performance work, internal refactors, test-layout moves and every trigger-gated
item: each is additive and ships in a minor release. Section 5 lists where every backlog entry went.

## 2. Rules for the executor

- `AGENTS.md` is binding, and so are the owner's standing rules:
  - Never run `format.ps1`, `dotnet format` or CSharpier. The owner formats once, at the end (item 8.2), over
    the diff of the overhaul and of this plan together, so the executor writes the words and leaves the layout
    alone, and every report says that formatting was not run.
  - Never run `git checkout`, `git restore`, `git stash`, `git reset` on the working tree, `git clean` or
    `git push`, and never use `sed -i`. Move files with `git mv`. Only named files are staged. Unstage a new
    file with `git rm --cached` and any other with `git restore --staged <file>`, which touches the index only.
  - Never touch `AGENTS.md`, `format.ps1` or `.editorconfig`. The overhaul's allowance to edit `AGENTS.md` and
    `.editorconfig` covered that plan only.
  - A public change updates `PublicAPI.Unshipped.txt` and every doc it makes wrong in the same commit.
    Breaking changes are allowed: delete rather than obsolete.
  - Build and test before a commit, and keep failures that were already there apart from new ones. The soak
    test of the view coordinator (item 4.9) and the two tests of REPO-27 fail now and then under load, so
    rerun them alone before judging them.
- Branch and tree: all work happens on branch `overhaul`, in the main tree, with no worktree. One agent or one
  scripted step runs at a time. `develop` is the tree from before the overhaul, so a branch or worktree cut
  from it carries the old names, and a worktree below the root puts a second copy of `AGENTS.md` in front of
  the documentation guard.
- Gate: `powershell -NoProfile -File temp/overhaul/gate.ps1 -Tag <t>` builds `Nickelony.slnx`, runs every test
  assembly and writes `temp/overhaul/gate/<t>-summary.txt`; it takes about two minutes and runs with the
  Stanza analyzers off. Name the tag `f5-` plus the item number, so a run does not overwrite one of the
  overhaul. Add `-NoIncremental` after a `git mv`, `-Stanza` to count the layout warnings, and
  `-Filter 'TestCategory=Repository'` for a change to docs only. A behavior fix brings a regression test that
  fails before the fix. A test that renders WPF content needs an interactive desktop, and on a headless
  session it reports inconclusive.
- The documentation guard reads this file: every `*.md` below the root is scanned except `docs/_site`,
  `docs/api`, `.codebase-memory` and `temp`, so the banned phrases, the British spellings and the typographic
  dashes of `DocumentationGuardTests` apply here too. Tick a box with the Edit tool, which keeps CRLF.
- Commits: one per checkbox. Finish the item, verify it with the gate, tick it here, then commit through a
  Bash heredoc with `git commit -F -`, ending the message with the attribution line that the session gives.
  Never push. `OVERHAUL_PLAN.md`, `FOLLOWUP_PLAN_4.md`, this file and `temp/` stay uncommitted. The
  coordinator ticks and commits; a delegated agent does neither. An item that cannot finish gets a
  `Status <date>:` line under it instead of a tick. Each item deletes or rewrites the BACKLOG entry it lands in
  its own commit, because the entry is false from then on, and item 7.2 checks the rest.
- Agents: Haiku for a simple task, Sonnet for most work, and Opus only for very complex work such as a
  checkpoint review, where Sonnet is considered first; effort is high or xhigh, never max. The base of each
  brief is `temp/overhaul/brief-common.md`, read with three changes: the plan is this file, an agent never
  commits and never edits a plan file, and the gate is the one above.
- Adopter: tomb-gate4 (`C:\Users\Nicke\source\repos\tomb-gate4`, branch `Nickelony/IDEKit-preview.48`) is
  updated once, after the library settles (item 8.3). Each breaking item names in its report the adopter files
  it breaks, found by grep. The overhaul's `temp/overhaul/renames.tsv` (with its `# adopter:` notes),
  `temp/overhaul/behavior.md` and `temp/overhaul/adopter-check.txt` hold what the adopter needs from the
  renames; a breaking item here adds its own rows and lines to them.
- Names and paths: this plan runs on the names of the overhaul, and the review ids and the triage
  table (`temp/followup3/review/raw/triage-open-findings.md`) cite the paths of before it, which
  `temp/overhaul/renames.tsv` maps.
- Order: the overhaul's phases 0 to 12 are done except its format pass, which runs as item 8.2. Phases 1 to 7
  here run on the settled names, and an API gap that phase 13 of the overhaul (the Tomb Editor proof, which
  runs only on the owner's go) finds lands here as a small library item with the next free number of its
  phase. Phase 8 starts only after item 13.6 of the overhaul passes, and item 14.1 of the overhaul (the
  repository rename and the icons) is done before the push of item 8.5. The owner gave the go for phase 13 on
  2026-11-01, for after phase 7: it runs in `C:\Users\Nicke\source\repos\Tomb-Editor` on `Nickelony/NEW-WPF`
  with local commits only, on `net8.0-windows`, and a recorded acceptance run stands in for the owner watching.
  The run then stops before phase 8 and reports what that phase still holds. While the owner is away, the
  executor decides what is best for the codebase and records each decision in its report. The owner added
  phase 7A on 2026-11-02, after that run: it starts on the owner's go, runs before phase 8, and needs no
  format pass. The format pass moved to a later date because Stanza is changing, so nothing before item 8.2
  may depend on it, and every build of this plan runs through the gate, which keeps the Stanza analyzers off.
- Working folder: `temp/followup5/` holds the baseline, the adopter check and each measurement of this plan.

## 3. Where the repository stands

- Branch `overhaul` is at `3535662a`, 30 commits above `6063cd8c`, the checkpoint that the owner pushed as
  `temp/pre-overhaul-checkpoint`. Nothing else of the overhaul is pushed, and `develop` still holds the tree
  from before it.
- The last full gate (`temp/overhaul/gate/12.4-summary.txt`, commit `b40c33ec`): build 0 errors; 41 test
  assemblies, 13,030 tests, 13,001 passed, 0 failed, 29 skipped; `Nickelony.Repository.Tests` holds 127 of the
  tests. `3535662a` changes the guard tests after it, so item 1.1 takes the numbers
  again.
- Warnings (`temp/overhaul/gate/stanza-build.log`, Stanza analyzers on): 897 distinct compiler warnings. 887
  are nullable warnings (874 CS8602 and 13 CS8604), all in test projects, and most are in the Documents (291),
  Lsp.Provider (236), Documents.Views (150), Lsp.Client (73) and Subprocess (57) suites. 7 are MSTEST0032 in
  test projects, and 3 are CA1859 in `shared/Samples`, which both sample heads compile. No CA or RS warning is
  in `src`, and the DocFX build reports none (`temp/overhaul/gate/docfx.log`).
- The same log holds 1,867 distinct Stanza layout warnings (ZA) in 460 files, which wait for the owner's
  format pass. 50 of them are ZA0301 or ZA0302, and none is in `ConnectionState` or `NavigationLocation`, the
  members that BACKLOG.md names for REPO-17.
- `Directory.Build.props` sets `VersionPrefix` 1.0.0 and a default `VersionSuffix` of `preview.43`, and
  composes `Version` as prefix, dash and suffix, so no build produces a plain `1.0.0` today.
- The review triage of 2026-10-28 found 177 Low, Edge or suggestion findings open and not in BACKLOG.md by its
  headings, and its tables hold 175 rows: 22 that break public API, 4 bugs, 38 doc, 33 test, 50 internal, 17
  rule and 11 feature. The overhaul settled
  some of them (section 5), and each id that an item below carries was read against the tree.
- BACKLOG.md holds 230 entries.

## 4. Decisions

Each decision is made here with its reason, so an item does not stop to ask. The owner can overturn one before
its phase starts. The ids keep their numbers, so D10 and items 2.7 and 4.4 are absent.

- **D1 - Naming against the CONVENTIONS vocabulary.** Rename a public type or member when the role word of its
  name misnames its job; widen the CONVENTIONS row when the name reads right and the row is too narrow.
  Applied:
  - `IBookmarkSource` loses `ToggleBookmark` to an interface of its own, because a source does not act;
    `ITextCharSource` and `ITextEditVersionSource` keep their names, and the Source row is widened to data a
    reader pulls.
  - `CompletionEditorContext`, `ICodeActionCommandRunner`, `ICodeActionResolver`, `IWorkspaceSymbolResolver`
    and `MarkdownRenderer` keep their names; the Context, Runner, Resolver and Renderer rows are widened,
    because "resolve" is the LSP term and the others read right.
  - `LineDiffResult`, `AutoClosingResult` and `TextEditSkipResult` are values, not envelopes, so each is
    renamed to the noun of its value (for example `LineDiff`); the item picks each noun and lists it in its
    commit.
  - `LatestRequestGate.BeginRequest` becomes `Begin`, the verb of `KeyedLatestRequestGate<TKey>.Begin`.
  - The `LanguageServerClientOptions` delegates `SettingsProvider`, `ClientCapabilitiesProvider`,
    `InitializationOptionsProvider` and `SessionStartNotificationsProvider` become `...Factory`, because a
    Provider in this tree answers a request record.
  - The internal `TextLineIndexBuilder` keeps its name, because an internal rename breaks no host and ships in
    any release.
- **D2 - Kept public for the adopter.** `TextEditorEditTarget` (both editor bindings) and
  `ThemeCatalog<TTheme>` (`Nickelony.CodeKit.Editor.Themes`) stay public and where they are: tomb-gate4 builds
  its workspace view on the first and loads its Lua themes through the second. The surface rows of
  `TextEditorEditTarget` say `adopter:` with that use, and the tier rule states the theme catalog's place in
  `Nickelony.CodeKit.Editor`. The same holds for `DocumentSymbolOutlineBuilder`, which tomb-gate4 uses in four
  files: it stays in `Nickelony.CodeKit.LanguageFeatures.Controllers`, and the guide says it serves editor
  hosts.
- **D3 - One startup result per caller.** `ILanguageServerClient.EnsureStartedAsync` returns a result that
  carries the readiness and the failure of that caller's start, and `LastStartupException`, a last-writer-wins
  property, goes. A caller that waited behind a start that succeeded gets a ready result. A caller that waited
  behind a failed start makes its own attempt and gets that attempt's result. A caller canceled while it waits
  gets no result.
- **D4 - Options bags in the K1 shape.** `FormattingOptions`, `DocumentOpenOptions` and
  `RegexHighlightingDefinitionOptions` become init-only, validated bags with a `Default`, and the positional
  constructors go, because a positional parameter added after 1.0 breaks a compiled caller. They are the only
  options bags with a positional constructor, so CONVENTIONS K5 loses its positional case. tomb-gate4 names
  `DocumentOpenOptions` in 13 files and constructs it in 6, and names `FormattingOptions` and
  `RegexHighlightingDefinitionOptions` in one file each; item 8.3 updates them.
- **D5 - No public constant that a caller compiles in.** The nine public `const` members outside the name
  classes become static read-only properties, because a `const` is copied into every compiled caller and a
  later change of its value never reaches an existing host: `AutoClosingOptions.DefaultBracketAutoCloseBefore`
  and `DefaultQuoteAutoCloseBefore`, `FormattingOptions.DefaultTabSize`,
  `IndentationDetector.MaximumScannedLineCount`, `IndentationOperations.MaximumSize`,
  `MarkdownRenderTheme.DefaultCodeFontFamily` and `FontSizeUpperBound`, `OpenTabDescriptor.UnsavedIconKey`,
  and `TextIncrementalEditCalculator.MaximumDiffLineCount`. The reason applies to each, and none is a name
  that a protocol or a contract fixes. The name classes stay `const`, because such a name cannot change:
  `LspMethodNames`, the protocol names `DocumentDiagnosticReportResponse.FullKind` and `UnchangedKind`, the
  `...FailureCodes` sets, `SemanticTokenTypes` and `SemanticTokenModifiers`.
  `KeyBindingOverrides.CurrentVersion` is a property already, and the store reads only that version.
- **D6 - Defaults that 1.0 freezes.**
  - A completion window closes when a later answer has no items (INTEL-38): the option defaults to closing,
    because a window that keeps the items of an earlier position commits the wrong text.
  - A workspace edit that carries a document version is checked against the store by default (INTEL-27),
    because an edit planned against older text corrupts the document.
  - The Roslyn project auto-load gets a bound by default (review S8-2, S8-sugg-7): the walk is unbounded today
    and the server evaluates MSBuild in whatever folder it is given. The item measures a large tree, picks the
    bound, and the Roslyn guide gives the trust rule.
  - The trigger characters of a provider keep opening completion by default (INTEL-40 stays out), because that
    is what LSP asks for, so the option it proposes is additive.
- **D7 - The growth contract.** The evolution section of `docs/ArchitectureGuide.md` states:
  - every public `...Outcome` enum can grow, so a host `switch` keeps a default branch, unless its remarks say
    the set is closed by definition; this replaces the guide's sentence that an enum states when it can grow,
    because a host `switch` with no default branch is the failure that costs most;
  - a `...FailureCodes` string set is open;
  - each host-implementable interface grows by a default member or a sibling interface;
  - a hooks or profile type grows by an optional init-only property, never by a positional parameter and never
    by a `required` one;
  - a record of `Nickelony.Lsp.Protocol` grows the same way, because 66 of its 109 public types are positional
    records and CLIENT-4 and CLIENT-8 add members to them;
  - the text of a bridge answer is written for an agent and may change in a minor release, while the first
    word of an error is stable, as `docs/CommandsGuide.md` says, and the table row on observable output names
    this exception;
  - the version policy: lockstep versions across the packages, the persisted formats and log event ids as
    contracts, and dependency majors.
  Each enum and interface states its rule in its remarks only where it differs from the default, and a remark
  that repeats the default is deleted. The rule covers the enums, interfaces and hooks of `Commands`,
  `Commands.Mcp`, `KeyBindings` and `QuickPick.Commands` as it covers the rest.
- **D8 - Splits that remove members.** `KeyBindingPlatformProfile` splits into a primary-modifier record and a
  labels record (KEYS-43), and `HoverPopupTheme` and `SignatureHelpPopupTheme` merge into one popup theme in
  each binding (S5-2), because both remove public members and so cannot wait.
- **D9 - Cancellation on the supervisor.** `FileWatchSupervisor.EnsureWatcherStartedAsync`, `RescanAsync` and
  `FileSnapshotTracker.CaptureTrackedSnapshot`, with the `IFileSnapshotTracker` member it implements, take a
  `CancellationToken` (A2-sugg-5), so a canceled provider start releases its gate.
- **D11 - Test warnings are fixed, not suppressed.** The 887 nullable warnings come from a few shared
  patterns (most in the Documents, Lsp.Provider, Documents.Views, Lsp.Client and Subprocess suites); the item
  fixes each pattern at its root without a `!`, which C12 restricts to proven invariants. The 7 MSTEST0032 and 3 CA1859 warnings are
  fixed in place.
- **D12 - The 1.0 version and the baselines.** `Directory.Build.props` composes `Version` from the prefix
  alone when there is no suffix, and the release drops the default suffix. The install lines of our own
  packages drop `--prerelease`, and the word "previews" leaves `Directory.Build.targets`. The release also
  moves each `PublicAPI.Unshipped.txt` into its `PublicAPI.Shipped.txt`, as AGENTS.md says, because only a
  shipped baseline makes a later removal or change of a public member show up as an explicit `*REMOVED*` line
  in review.
- **D13 - What 1.0 freezes beyond the public names.** The owner took these on 2026-11-02 from a check of every
  backlog entry against the evolution table:
  - A fix that brings behavior to its documented contract is a patch. The table has no row for a fix, and it
    calls any behavior a host can see breaking, so read literally almost no fix could ship in 1.x. The table
    gains that row; a fix of behavior that no contract states stays breaking.
  - `AGENT-13`, `PATH-2`, `CLIENT-40` and `KEYS-44` are not additive by the table, so they land here, and the
    sentence that every entry is additive comes true at item 7A.19, in `BACKLOG.md` and in
    `docs/ArchitectureGuide.md`.
  - Defaults change now instead of staying opt-in: the refresh debounce is on (PROVIDER-27, about 150 ms by its
    measurement), the client bounds what a server sends (CLIENT-45), a process capture has a default bound
    (PROC-2), task lists and footnotes render (EDITOR-59), a failing Markdown block falls back alone
    (EDITOR-37), and the Avalonia adapter ignores AltGr by default as the WPF adapter does (KEYS-14).
  - A store's release of a document is a member of `IDocumentStore` (WS-48), because a sibling interface
    would be missed in silence by a host's store decorator and `DocumentStore` is the only product
    implementer. WS-18 and WS-27 take plain interface members for the same reason.
  - A repeated stroke in a chord is allowed (KEYS-44), because VS Code binds such chords. A held key can then
    complete a chord on Avalonia without a `KeyRepeatGate`, so the guide states that.
- **Out by decision:** the client-profile split of `LanguageServerProfile` (S7-sugg-6, a redesign that the
  `Create(profile, roots, client)` remarks already explain), `BuildSettings` taking `object` (S8-sugg-2, loses
  the type), dropping `required` from the defaulted profile hooks (S7-3, additive after 1.0 because a caller
  compiled against the required form still binds), the specification factories moving to the hooks (S2-sugg-7,
  which removes members of `FileWatchSupervisorSpecification`; a doc note is the additive form), distinct
  startup failure codes (A4-S3, additive once D7 opens the code set), and `IKeyBindingResolver`, which the
  dispatcher takes as its extension point.

## 5. Backlog disposition

### In this plan

| Entry | Phase | Why now |
| --- | --- | --- |
| KEYS-43 | 2 | The split removes public members (D8). |
| INTEL-38, INTEL-27 | 3 | Their defaults change (D6). |
| INTEL-37 | 4 | Ordinary typing reaches it (P2 bug). |
| EDITOR-141 | 4 | Typing on the last line of a document reaches it. |
| KEYS-45, WATCH-1 | 4 | Diagnosed defects with a local fix. |
| WS-62 | 4 | A view that misses the last text of its document would lose work. |
| WS-59, KEYS-46, WS-60 | 5 | A test that cannot fail, and documented behavior no test pins. |
| REPO-17 | 5 | The build must be clean before publication; it waits for the format pass. |
| REPO-1 | 5, 8 | The Linux leg has never run; the first push proves it. |
| KEYS-40 | 6 | The guide and the sample disagree; the helper stays out. |
| REPO-29, REPO-30 | 7A | Their rules decide public names and how an operation reports cancellation. |
| REPO-34 | 7A | Narrowing a dependency range after 1.0 turns away hosts on a newer major. |
| AGENT-13, PATH-2, CLIENT-40, KEYS-44 | 7A | The evolution table classes each change as breaking (D13). |
| KEYS-14, PROVIDER-27, CLIENT-45, PROC-2, EDITOR-59, EDITOR-37 | 7A | Their defaults change (D13). |
| WS-48, WS-18, WS-27, CLIENT-18 | 7A | An interface member now, against a sibling interface for good (D13). |
| CLIENT-4 (`ActiveParameter`), KEYS-41, CORE-25 | 7A | The clean form replaces a member; the additive form keeps two. |
| REPO-36, REPO-27, EDITOR-38, EDITOR-140, AGENT-6, KEYS-47 | 7A | The owner took the bugs in on 2026-11-02. |
| REPO-14, REPO-11 | 8 | The release itself; REPO-11's badge check follows publication. |

### Out of this plan, and why

- **Features (additive):** CLIENT-1, CLIENT-2, CLIENT-3, CLIENT-4 (all but `ActiveParameter`), CLIENT-8, CLIENT-12, CLIENT-14,
  CLIENT-25, CLIENT-27, CLIENT-37, PROVIDER-18, PROVIDER-19, PROVIDER-37, PROVIDER-38, LUA-1, LUA-2, ROSLYN-1,
  ABS-2, ABS-3, ABS-5, CORE-6, CORE-10, CORE-12, CORE-15, CORE-16, CORE-24, CORE-26, WS-2, WS-11,
  WS-17, WS-24, WS-29, WS-49, WS-50, WS-51, WS-52, WS-53, WS-54, WS-56, EDITOR-5,
  EDITOR-9, EDITOR-10, EDITOR-12, EDITOR-13, EDITOR-19, EDITOR-24, EDITOR-26, EDITOR-33, EDITOR-55, EDITOR-56,
  EDITOR-57, EDITOR-58, EDITOR-62, EDITOR-67, EDITOR-83, EDITOR-97, EDITOR-110, EDITOR-129,
  EDITOR-130, EDITOR-131, EDITOR-132, EDITOR-133, EDITOR-134, EDITOR-135, EDITOR-139, INTEL-3, INTEL-4,
  INTEL-5, INTEL-20, INTEL-21, INTEL-23, INTEL-28, INTEL-29, INTEL-30, INTEL-31, INTEL-32, INTEL-33, INTEL-34,
  INTEL-35, INTEL-39, INTEL-40, KEYS-3, KEYS-4, KEYS-5, KEYS-10, KEYS-12, KEYS-22, KEYS-25, KEYS-29,
  KEYS-30, KEYS-31, PROC-1, PROC-2 (its streaming seam), PROC-5, AGENT-1, AGENT-2, AGENT-3, AGENT-4,
  AGENT-7, AGENT-8, AGENT-9, AGENT-10, AGENT-11, AGENT-12, WS-61, PATH-1, FUZZY-1, LOC-1, SHELL-1,
  SHELL-2, SERVER-1. AGENT-12 changes the fixed set of bridge tools, so
  the owner decides it; adding a tool is additive, so it stays out.
- **Performance:** CLIENT-16, CLIENT-32, CLIENT-38, PROVIDER-13, PROVIDER-14, PROVIDER-29,
  PROVIDER-35, PROVIDER-36, ABS-6, CORE-1, CORE-2, CORE-3, CORE-5, CORE-7, CORE-18, WS-4, WS-8, WS-26, WS-30,
  WS-36, EDITOR-1, EDITOR-7, EDITOR-16, EDITOR-29, EDITOR-34, EDITOR-39, EDITOR-44, EDITOR-47, EDITOR-49,
  EDITOR-60, EDITOR-69, EDITOR-77, EDITOR-79, EDITOR-103, INTEL-1, INTEL-7, INTEL-9, INTEL-10, INTEL-12,
  INTEL-19, KEYS-13, KEYS-17, KEYS-18, KEYS-24, KEYS-35, KEYS-36, PROC-3.
- **Internal refactor and hygiene (no public effect):** REPO-23, REPO-24, REPO-26, CLIENT-28, PROVIDER-9,
  PROVIDER-15, PROVIDER-48, PROVIDER-50, PROVIDER-51, PROVIDER-54, WS-47, WS-55, EDITOR-48, EDITOR-64,
  EDITOR-68, EDITOR-72, EDITOR-89, EDITOR-138, INTEL-13, INTEL-36, REPO-28, CLIENT-39, PROVIDER-55,
  AGENT-5 (the sample only).
- **Tests that add coverage:** CLIENT-15, PROVIDER-43, PROVIDER-52, WS-5, EDITOR-30, EDITOR-35, EDITOR-41,
  EDITOR-81, EDITOR-114.
- **Bugs that wait for a trigger or are opt-in:** PROVIDER-5 (a storm of renames) and EDITOR-8 (no host swaps
  documents yet).
- **Docs and decisions:** REPO-9, REPO-10 (the owner's width choice, apart from wording), WS-23, EDITOR-28.
- **Platform:** CLIENT-36 (the non-Windows guard is documented as a no-op; an opt-in guard is additive).

### Review findings not in BACKLOG.md

The plan takes the review findings that break public API (phase 2), the bugs (phase 4), the tests and guards
that cannot fail (phase 5) and the false or missing contract sentences (phase 6). Phase 7 files the rest: the
internal, test-layout, rule and feature findings, and the doc findings that improve a page without correcting
it. The overhaul settled some rows, and phase 7 marks them settled instead of filing them: S1-4 (the type
moves of overhaul item 3.2), X1-note-2 (the JSON Schema package left), A1-sugg-6 and S9-sugg-2 (the command
palette became a package), and S4-note-1, S6-3, X2-2 and A4-8 (the sentence, the row, the clause and the
README text are gone).

## 6. Phases

### Phase 1 - Pre-flight

- [x] **1.1 Baseline.** Run the gate on the tree as it stands (`-Tag f5-1.1 -NoIncremental`, then
      `-Tag f5-1.1s -NoIncremental -Stanza`, so the second run keeps the logs of the first; the build logs are
      UTF-16) and record in `temp/followup5/baseline.md` the commit, the build errors and the warnings
      by id (the compiler and NU19xx findings with the analyzers off, the ZA count with them on), the test
      totals by assembly, `Nickelony.Repository.Tests` included. Done when the file exists and its totals
      match section 3 or the file explains each difference.

### Phase 2 - The 1.0 shape: breaking changes

Each item updates the PublicAPI baselines, the samples, the guides and READMEs, and the surface guard rows it
touches, adds its rows to `temp/overhaul/renames.tsv` and its lines to `temp/overhaul/behavior.md`, and lists
the tomb-gate4 files it breaks.

- [x] **2.1 Startup result (D3).** Replace `Task<bool> EnsureStartedAsync` and `LastStartupException` on
      `ILanguageServerClient` with a per-caller start result. Move its one caller,
      `ProviderLifecycleCoordinator`, and the two client doubles of `tests/Lsp/TestSupport` onto it, and
      rewrite the sentences of `docs/ClientGuide.md`, `docs/ConsumerIntegration.md`,
      `docs/LanguageServerInternals.md` and the `ILanguageServerTransport` remarks that name the property or
      the `bool`, and the example in `src/Lsp/Nickelony.Lsp.Client/README.md`. Done when two callers whose
      starts fail differently each see their own failure, covered by a client test, and a search of `src`,
      `shared`, `samples`, `tests` and `docs/*.md` finds no `LastStartupException`, which includes the internal
      coordinator property and the test names.
- [x] **2.2 Options bags (D4).** Convert `FormattingOptions`, `DocumentOpenOptions` and
      `RegexHighlightingDefinitionOptions` to the K1 shape, drop the sentence of ABS-2 that names the
      positional form, and reword CONVENTIONS K5. Add a check to `OptionsShapeGuardTests` that rejects a
      parameter list on an options record. Done when `OptionsShapeGuardTests` holds the three without
      an allow-list row (`FormattingOptions` has one today, for its missing `Default`) and fails on a planted
      options record with a positional parameter list.
- [x] **2.3 Constants (D5).** Turn the nine constants of D5 into static read-only properties, add the rule to
      CONVENTIONS, and reword C17, whose allowance for a public `const` key names `UnsavedIconKey`. A guard
      allows a public `const` only in the name classes of D5, each by a row with its reason. Done when the
      guard passes with those rows only and fails on a planted public `const`.
- [x] **2.4 Names (D1).** Apply every rename and row change of D1, with `git mv` for the files, and update the
      docs that name the renamed delegates (`docs/ClientGuide.md`, `docs/ConsumerIntegration.md`,
      `docs/ProviderAuthoring.md`, `docs/RoslynProviderDesign.md`). Done when no `PublicAPI.Unshipped.txt`
      holds `LineDiffResult`, `AutoClosingResult`, `TextEditSkipResult`, `LatestRequestGate.BeginRequest` or a
      `...Provider` delegate of `LanguageServerClientOptions`, `IBookmarkSource` declares no `ToggleBookmark`,
      and the CONVENTIONS rows say what D1 gives each of them: Context covers the editor state a controller
      captures (`CompletionEditorContext`), Runner covers a host command that a code action runs
      (`ICodeActionCommandRunner`), Resolver covers the LSP resolve of a code action or workspace symbol
      (`ICodeActionResolver`, `IWorkspaceSymbolResolver`), and Renderer covers a static class that renders
      Markdown into a toolkit tree (`MarkdownRenderer`). The Source row already covers `ITextCharSource` and
      `ITextEditVersionSource`.
- [x] **2.5 Splits (D8).** Split `KeyBindingPlatformProfile` and merge the two popup themes per binding. Done
      when both are in and `BindingParityGuardTests` holds for the merged theme.
- [x] **2.6 Supervisor tokens (D9).** Add the tokens and pass the provider's start token through
      `WorkspaceChangeDispatcher`; the sample's `SampleFileReloader` calls the supervisor too. Done when a
      canceled provider start releases the start gate while a capture runs, covered by a test.
- [x] **2.8 Adopter rows (D2).** Rewrite the surface rows of `TextEditorEditTarget` with the adopter's use,
      state the theme catalog's place in the tier rule, and say in the guide that
      `DocumentSymbolOutlineBuilder` serves editor hosts. Done when the rows cite the use and the guards pass.

### Phase 3 - Defaults and the growth contract

- [x] **3.1 Close on an empty answer (INTEL-38, D6).** Add `CompletionControllerOptions.ClosesOnEmptyAnswer`,
      default `true`. Done as the entry says, with the default inverted: a controller test with the default
      dismisses the presenter for an accepted empty answer and leaves the window for a failure, a
      cancellation, a superseded answer and `NoMatches`, and a test with the option `false` leaves it.
- [x] **3.2 Versioned workspace edits (INTEL-27, D6).** Carry the server's document version through
      `TextDocumentEdit` (the provider's `WorkspaceEditParser` drops `textDocument.version` today), check it
      against the store version the request synchronized, and report a moved version as a `DocumentChanged`
      plan issue, on by default with an option on `WorkspaceEditApplierOptions` to turn it off. Done when a
      rename whose document changed after the request is a plan issue in a test over the provider, and an
      applier with the option off applies it.
- [x] **3.3 Roslyn auto-load bound (D6).** Measure the project walk of `ProjectLoadNotificationBuilder` on a
      large tree, set the default bound of `RoslynLanguageServerOptions.AutoLoadProjectsMaximum`, cap the
      folders the walk visits, and add the trust rule to `docs/RoslynGuide.md`. The bound caps project files
      only, so a tree with few of them is walked in full without the folder cap. To make the walk cancelable,
      add a `CancellationToken` parameter to `LanguageServerProfileHooks.BuildSessionStartNotifications` and to
      the delegate that item 2.4 renames to `SessionStartNotificationsFactory`. That is a breaking change, so
      it carries its PublicAPI lines, the Lua and Roslyn profile factories, the guides and the adopter rows.
      A non-null default also reaches the initialization options and the server arguments, so the payload
      tests and the `autoLoadProjects` sentence of the Roslyn guide change with it. Done when the default is
      bounded, the walk stops at its folder cap and at a canceled token, the measurement is in the item's
      report, and the guide states the rule.
- [x] **3.4 Growth contract (D7).** Write the evolution text of D7, including its rewrite of the guide's enum
      sentence and of the table row on enums, and the remarks of each enum, interface and hooks type whose
      rule differs, among them `Commands`, `Commands.Mcp`, `KeyBindings` and
      `QuickPick.Commands` (`KeyStrokeDispatchOutcome`, `CommandKind`, `KeyBindingDispatcherHooks`,
      `CommandQuickPickHooks`, `ICommandCatalog`), the evolution table row that names the bridge answer text
      as the one observable output that may change in a minor release (`docs/CommandsGuide.md` states it
      already), the remarks that repeat the default (`KeyBindingOutcome`, `CommandRunOutcome`,
      `DocumentReloadOutcome`), the comment of `DocumentViewOutcomeConversion` that calls the store outcomes a
      closed set, and the version policy (A3-5, A3-sugg-1, A3-q3, A4-S5). Done when the guide states each bullet of D7, no
      `...Outcome` enum carries a remark that contradicts the default, each closed enum says why, and
      `LanguageServerProfile` and the hooks types say that an addition is an optional init-only property.

### Phase 4 - Defects

- [x] **4.1 INTEL-37** as the entry says: `CompletionController.HandleCharacterTyped` arms a request that runs
      `RequestAsync()` without asking `ScopeAt` again.
- [x] **4.2 EDITOR-128.** Drive both sample heads against LuaLS (`NICKELONY_SAMPLE_LUA_SERVER`, see
      `samples/README.md`) with the provider log and the presenter's refusals recorded, find the cause, then
      fix it or document it. Done as the entry says.
- [x] **4.3 KEYS-45.** Leave a command out of the always-active prefix bucket when a context-scoped claim
      shadows its chord, which is the route of the entry that its Done-when can meet. Done as the entry says.
- [x] **4.5 WATCH-1.** Start the watcher outside the supervisor lock (`FileWatchSupervisor` calls
      `TryStartFileWatcher` under `_watcherSyncRoot`) with a disposed flag and a rule for a failure another
      thread reports during the start; prove it with a fake watcher that reports from another thread, run in a
      loop. Done as the entry says (the entry's `_isStartingWorkspaceFileWatcher` is `_isStartingFileWatcher`
      in the tree).
- [x] **4.6 Joiner miscounted as a failed start (A2-11).** Gate `RegisterFailedStartupAttempt` in
      `ProviderLifecycleCoordinator` by `ownsAttempt`, as the cancellation catch is. Done when a joiner whose
      watch restore throws counts no failed start, covered by a test.
- [x] **4.7 A resolve that reaches a restarted server (S8-1).** Fence the code-action and completion resolves
      on the connection generation, as `WorkspaceSymbolOffer` does (`CodeActionOffer` carries none). Done when
      a resolve across a restart returns the fallback without a request to the new server, covered by a test.
- [x] **4.8 Caret-to-pointer parity (A1-4).** Give the WPF `TryMoveCaretToMousePosition` the text-view bounds
      rule that the Avalonia overload has. Done when the shared editor tests pin the rule for each engine.
- [x] **4.9 WS-62.** Reproduce the empty views of the soak test from its seed or under a stress run, because a
      view that misses the last text of its document would lose work. Done as the entry says.
- [x] **4.10 EDITOR-141.** Place the Avalonia signature popup at the caret on the last line of a document, where it
      opens at the top left of the text area over the tab strip; WPF places it right. Done as the entry says.

### Phase 5 - Tests, guards and a clean build

- [x] **5.1 Test warnings (D11).** Fix the 887 nullable warnings, the 7 MSTEST0032 warnings and the 3 CA1859
      warnings of the test projects and `shared/Samples`. Done when a `-NoIncremental` build reports none of
      them.
- [ ] **5.2 REPO-17.** Starts after the owner's format pass (item 8.2). The build reports 50 ZA0301 and ZA0302
      warnings now, in code that no format pass has seen, and none in `ConnectionState` or
      `NavigationLocation` that the entry names, so the members that the two fixes keep flipping show only
      after the pass. Settle each member that remains, as the entry says. Done when the Stanza-on build
      reports no ZA0301 or ZA0302. Until 8.2 the run reports this item as waiting.
      Status 2026-11-02: waiting for the owner's format pass; not started.
- [x] **5.3 Tests that cannot fail.** WS-59 types after the tick is queued, disposes the view and runs the
      tick, and fails with both `_isDisposed` checks of the publication path removed (`PublishPendingEdits`
      and `Publish`), or the redundant check in `PublishPendingEdits` goes;
      `LatestRequestGateTests.RunAsync_ConcurrentAdmissions_NeverApplyMoreThanOneWinner` counts its winners or
      takes a name that fits what it asserts (A2-7); the unconditional `Assert.Inconclusive` placeholders of
      the Avalonia editor tests and of `TextRunStyleTests` are replaced by a stated divergence or
      deleted (S4-A4). Done when each test that remains fails with its guarded behavior removed and no
      unconditional `Assert.Inconclusive` is left in those four places.
- [x] **5.4 Guards that pass vacuously.** Make `ReferenceUsageGuardTests` credit only a resolved type use, not
      a `using` or a `GlobalUsings` line (X3-5); read the build targets a guard names instead of their
      text (X3-6); require each `scenario:` row to end with the name of an existing `docs/*.md` page that names
      the type, which 48 of the 83 rows lack today (X3-9). The found-at-least-one floors of
      `EngineParityGuardTests`, `NamespaceCycleGuardTests` and `TestClassGuardTests` are in place already.
      Done when each guard fails on a planted violation.
- [ ] **5.5 Pins.** KEYS-46 and WS-60, as the entries say.
      Status 2026-11-02: KEYS-46 and the directory-link pin of WS-60 are committed. The file-link tests of WS-60 skip here because this machine may not create a symlink, so WS-60 stays open in BACKLOG.md and 5.6 adds Documents.Tests to the linux job.
- [x] **5.6 REPO-1.** Root the Toolkit.FileWatching, Lsp.Provider and Lsp.Provider.Abstractions suites at a
      temporary path, and add them and the Toolkit.Commands and Toolkit.Commands.Mcp suites to the `linux`
      job, because `docs/CommandsGuide.md` states how the bridge pipe behaves on Linux and macOS and
      `temp/overhaul/transport.md` records that those rows were read from source only. The push in item 8.5
      proves the job. Done when the suites pass on Windows from a temporary root and the job lists them.

### Phase 6 - Docs the code contradicts, and the 1.0 notes

- [x] **6.1 False sentences.** Correct each against the code: the folder-graph root (S7-note-1:
      `docs/ArchitectureGuide.md` and `FolderCycleGuardTests` say the root files stand outside the graph, and
      the guard makes the root two nodes), the wire exposures (S6-note-1: the guide names two, and
      `LanguageServerClientHooks` exposes six more wire types), `{Feature}ContextConversion` (S8-note-1,
      `docs/ProviderAuthoring.md`), the build targets (`Directory.Build.targets` lines 24, 34 and 38) that call
      the connection between an editor and the store host-owned although `Documents.Views` ships the
      coordinator and `DocumentTextViewBase`, so only the engine glue is the host's class (S3-note-4),
      CONVENTIONS S1 (X2-4: `InternalOnlyFolders` lists `Documents/Store`
      and `Documents.Views/Collaborators`, directly below a package root), the quick-pick import row (X2-5:
      its namespace column omits the three Controllers namespaces its package column names), "final-newline"
      in `FormattingOptions` (X1-4, a word choice that item 2.2 settles when it rewrites that file), the
      restore-failure comment of `Directory.Build.targets` against NU1608 together with its word "previews"
      (A4-S1), the event overlap and disposal rules of the provider events (S7-sugg-5,
      `docs/ConsumerIntegration.md`), and the census lists of `docs/EditorBindingGuide.md` (A1-C1). Done when
      each sentence matches the code it describes.
- [x] **6.2 KEYS-40.** Make the guide and the sample agree on the chord-cancel triggers. Done when they agree.
- [x] **6.3 Security notes.** A threat-model paragraph in `docs/ConsumerIntegration.md` for the
      language-server side (the LuaLS trust setting, the Roslyn project load, `serverExecutablePath`), linking
      the bridge threat model of `docs/CommandsGuide.md` instead of repeating it, the UNC and device-path
      behavior of server URIs (A4-6), and the Avalonia major the packages need (A4-S6). Done when each has one
      home and the other pages link it.
- [x] **6.4 BACKLOG text.** Replace the five "P12 drive" mentions with a plain description (A3-sugg-8), move
      CORE-25 and CORE-26 under a heading for the quick-pick package (S1-note-4), and say in CLIENT-18 how
      `didSave` reaches the provider and what its additive form is (A3-sugg-7b). Done when the guards pass and
      no backlog entry names a plan id.

### Phase 7 - Backlog bookkeeping

- [x] **7.1 File the rest of the review.** File the open review findings that this plan does not take, one
      entry per theme (internal duplication, test layout, vocabulary rows, host ergonomics, page structure),
      each with the files and fixes of its rows and no review id, and mark the rows that the overhaul settled.
      Done when every open row of the triage is in an entry, in this plan, or marked settled, refuted or out by
      decision with its reason in `temp/followup5/triage-map.tsv`. The guard that X3-S3 proposes for
      header-only shipped baselines is not filed, because item 8.7 fills them.
- [x] **7.2 Delete what landed.** Delete each entry this plan completed, rewrite an entry it completed in
      part, and check that the header's additive statement holds for every entry left. Done when no entry
      names landed work.

### Phase 7A - What 1.0 freezes

This phase starts on the owner's go and runs on the unformatted tree, so it needs no format pass. D13 holds its
decisions. Each item deletes or rewrites its backlog entries in its own commit, adds rows to
`temp/overhaul/tool/gen-renames.sh` for a public rename, adds a line to `temp/overhaul/behavior.md` for a changed
default or behavior, and names the tomb-gate4 files it breaks. A default that an item changes gets a test that
pins the new value.

- [x] **7A.1 The fix row.** Add the row of D13 to the evolution table of `docs/ArchitectureGuide.md`, and make
      its versions section name that row as what a patch release carries. Done when the table separates a fix
      of a documented contract, which is a patch, from a change of behavior that no contract states, which
      stays breaking.
- [x] **7A.2 REPO-29 and REPO-30.** These run first among the code items, because their rules decide names
      that later items touch. Write each rule or row, and apply every public rename that a rule calls for in
      the same item: `FileChange.Path` under P1, `DocumentReplacementChangeSet` under the Set row, and the
      `...Capability` and `...Response` records under N9. Choose one rule for how an operation reports that
      its caller canceled it, and change each public member that breaks the rule. Do not touch `AGENTS.md`.
      Done when both entries are done as they say and no public member contradicts a rule they wrote.
- [x] **7A.3 REPO-34.** Write the release page, read the ranges of a packed package in a test, and give
      `TextMateSharp`, `Markdig` and `Avalonia` each a bounded range, stated once. The pack in that test stays
      in a temporary folder, because the packages themselves wait for the repository rename. Done as the entry
      says.
- [x] **7A.4 PATH-2 and CLIENT-40.** Reject a colon after the volume identifier in `LocalPathRules.Normalize`
      on Windows, and treat the empty and `localhost` authorities as local on Windows. The option that rejects a
      remote authority comes with CLIENT-40. Done as the entries say.
- [x] **7A.5 AGENT-13.** Add the limit to `CommandMcpServerOptions` with its default. Done as the entry says,
      and a build of the Tomb Editor branch shows that its capture stays below the default, which needs no commit
      there.
- [x] **7A.6 KEYS-44.** Accept a repeated stroke in `KeyChord`, in its text parser and in
      `KeyBindingDispatcher.Dispatch`, whose pending check drops the buffered chord today. State in
      `docs/KeyBindingsGuide.md` what a held key does on Avalonia without a `KeyRepeatGate`. Done when
      `Ctrl+K Ctrl+K` binds and dispatches, covered by a test, and the docs that say a chord never repeats a
      stroke are corrected.
- [x] **7A.7 KEYS-14.** Make the check the entry names: how Avalonia reports AltGr on Windows, driven through
      the Avalonia sample under the idle guard with a layout that has AltGr. Then give the adapter a filter
      that is on by default, as `KeyDownHandlingOptions.IgnoreAltGr` is in WPF, and state in its remarks what the
      filter covers on Linux and macOS, which this machine cannot check. Done when a test shows an AltGr press
      dispatching no `Ctrl+Alt` stroke. If no such layout can be driven here, the item gets a Status line
      that asks for the owner's key press, and no filter lands on a guess.
- [x] **7A.8 PROVIDER-27.** Add the trailing debounce as a `LanguageServerFeatureProviderOptions` member, on by
      default at the value its measurement suggests, with a value that turns it off. Done when a test shows a burst
      starting one request per feature by default, and the entry is deleted.
- [x] **7A.9 CLIENT-45 and PROC-2.** Give the client options of CLIENT-45 default bounds, and give
      `ProcessRunnerOptions.MaxCapturedCharactersPerStream` one. Each default is large enough that a supported
      server or an ordinary tool never meets it, and the item states how it was chosen. PROC-2 keeps its
      streaming seam as an open entry. Done when CLIENT-45 is done as it says with a default bound, and a capture
      with no option set stops at the default and reports truncation.
- [x] **7A.10 EDITOR-59 and EDITOR-37.** Render task lists and footnotes in both bindings, and fall back per
      block. No option keeps the old behavior unless a host needs it. Done when a Markdown test shows each
      rendered, and a throwing node leaves the blocks around it.
- [x] **7A.11 WS-48, WS-18 and WS-27.** Add the release to `IDocumentStore`, the enumeration to `IDocumentReader`
      and the view queries to `IDocumentViewCoordinator`, as plain members. Done as the entries say, with no
      sibling interface and no type test, and every test double implements them.
- [x] **7A.12 CLIENT-18.** Model the `save` option, add a save member to `IDocumentSynchronizationTarget`, and
      send `textDocument/didSave` when the server asks for it. The rest of the entry (`openClose`, `willSave` and
      `willSaveWaitUntil`) stays open. Done when a server that requests save notifications receives one, covered
      by a client test, and the limitation list of `docs/ClientGuide.md` follows.
- [x] **7A.13 Small replacements.** Replace the raw `ActiveParameter` of `SignatureHelpResponse` and
      `SignatureInformationPayload` with a typed member that keeps the absent and `null` forms of the wire
      apart, and take that field out of CLIENT-4. Fix `KeyChord.ToString` in place of the `ToDisplayString()` of
      KEYS-41. Change `LineColumnQuery.TryParse` to read the forms of CORE-25, with no second parse entry. Done
      as each entry says, with those forms.
- [x] **7A.14 REPO-36.** A throwing cancellation callback stops `LanguageServerFeatureProvider.DisposeCore`
      before its later steps, and a release that throws skips the completion in `DirectoryOperationRunner`.
      Done as the entry says, with PROVIDER-57's test of the throwing callback.
- [x] **7A.15 REPO-27.** Reproduce both tests under load, as item 4.9 did with the soak test, which turned out to
      be a defect of the coordinator and not of the test. Fix what the reproduction shows in the product or
      the test. Done as the entry says, with the cause of each failure stated.
- [x] **7A.16 The server started from an archive.** Item 4.10 saw no signature popup in two runs where the sample
      started LuaLS from `LuaLS.zip`: the request went out and no answer came within about 6 s, and no run
      without the popup fix served as a control. Find out whether LuaLS was still loading, or whether the
      archive start differs from a start of the extracted executable. Done when the cause is stated and any
      defect is fixed with a test, or filed if its fix is additive.
- [x] **7A.17 EDITOR-38 and EDITOR-140.** Render inline code as selectable text when `AllowContentInteraction` is
      on, where select-all and copy lose it today, and keep the chip otherwise, so no option is needed. Give the
      Avalonia menu items their automation names. Done as EDITOR-140 says, and a test shows copy including
      inline code with interaction on and the chip with it off.
- [x] **7A.18 Sample bugs.** Fix AGENT-6, whose rename rewrites a dotted name, and KEYS-47, whose first rebinding
      overwrites a rejected `keybindings.json`. The samples are the worked hosts, so a host copies both. Done as
      the entries say.
- [x] **7A.19 Close the phase.** Read every entry left in `BACKLOG.md` against the evolution table again, and
      rewrite or move any that fails it. Make the statement of the backlog header and of
      `docs/ArchitectureGuide.md` true. Run the gate with `-NoIncremental`. Done when the statement holds for each
      entry left, and the gate shows 0 build errors and 0 failed tests.

### Phase 7B - What the closing reviews found

Two read-only reviews ran after item 7A.19 on 2026-11-04: one of the phase 7A diff, one of what 1.0 would freeze.
Their findings are in `temp/followup5/reviews/` (`diff-7A.md` and `backlog-settlement.md`). The owner asked for no
known bug and no unsettled name or default at 1.0, so each finding below either lands here or is settled in the
backlog with a form that stays additive. Decisions taken for the owner, each with its reason:

- **D14 Limit names.** A limit is `Max{Quantity}{Unit}`, as .NET writes it (`MaxDepth`) and as ten of the nineteen
  public limits already are. The `...Maximum` and `Maximum...` names are renamed, and CONVENTIONS gains the rule.
- **D15 Remote authorities.** `FileUriAuthority` defaults to `LocalOnly`, because a server that names a remote
  host would otherwise make Windows authenticate to it, and VS Code blocks UNC hosts unless the user allows them.
- **D16 Captured output.** `MaxCapturedCharactersPerStream` defaults to 10,000,000 characters, because the old
  default builds about 400 MB per stream and Tomb Editor also runs as an x86 process.
- **D17 Cancellation.** C21 holds everywhere: an operation whose result has an outcome reports a canceled caller
  token as `Canceled` at every point, so `PublishPendingEditsAsync` gains that outcome and `WorkspaceEditApplier`
  stops throwing before its plan.
- **D18 Tuning defaults.** The evolution table gains a row: a tuning or visual default (a timeout, a debounce, a
  cache size, a color, a metric) is not a contract and may change in a minor release. A limit that truncates
  output is not a tuning default.
- **D19 Bridge tools.** The evolution table gains a row: a new tool of the agent bridge is additive, because an MCP
  client lists the tools at run time. The docs stop counting the tools.

- [x] **7B.1 Frame header.** `FrameBoundedReadStream` passes a frame unbounded when its `Content-Length` has
      leading zeros past 18 digits, a sign, or a line longer than the tracked window. Count digits after the
      leading zeros, and throw `ServerOutputLimitException` for a `Content-Length` line that is not plain digits or
      overflows the window, and for a repeated `Content-Length`. Done when tests cover each form and a mutation of
      each rule fails one.
- [x] **7B.2 Attach and release.** `ReleaseAsync` can remove a document between the store open of
      `OpenWithViewAsync` and the registration of its view, which leaves a tab the store cannot save. Re-check in
      the dispatched registration that the store still tracks the same key, and refuse the attach otherwise. Done
      when a test with a release in that window fails before the fix, and the guides drop the paragraph about the window.
- [x] **7B.3 Cancellation (D17).** `PublishPendingEditsAsync` reports a canceled token as a `Canceled` outcome and
      `WorkspaceEditApplier.ApplyAsync` reports it as `Canceled` before its plan too. Done when tests cancel at each
      point and C21 names no exception to itself.
- [x] **7B.4 Synchronization options.** Honor `openClose: false` (CLIENT-18): model it as `bool? OpenClose`, where
      an omitted or `false` member of the object form means no `didOpen` and `didClose`, as the specification
      says; `didChange` follows `change` alone, as vscode-languageclient does. The save path marks the connection
      unavailable on `IOException` and `ObjectDisposedException` as the open and change paths do. Done when
      converter, sender and provider tests show each form, and CLIENT-18 keeps `willSave` and
      `willSaveWaitUntil` only.
- [x] **7B.5 Path comparison and authority (CLIENT-14, D15).** Add an init-only `PathComparison` to
      `LanguageServerClientOptions`, used by `WorkspaceRoots` and `DiagnosticsDocumentKey`, and have the provider
      pass its own. Make `LocalOnly` the default of `FileUriAuthority`. Done when a test keeps two case-different
      paths apart under `CaseSensitive`, a test shows a remote authority refused by default, and CLIENT-14 is
      deleted.
- [x] **7B.6 Names and widths (D14, D16).** Rename the limits to `Max{Quantity}{Unit}`, add the CONVENTIONS rule,
      make `CompletionItem.RequestDocumentVersion` and `WithRequestContext` take `long` with remarks that they are
      a host-owned carrier the library never stamps, and set the D16 default. Done when no public limit keeps the
      other forms, and `renames.tsv` and `behavior.md` carry each change for tomb-gate4.
- [x] **7B.7 One dispatcher (CORE-28).** Move the public `UiDispatcher` out of the editor bindings as CORE-28
      describes, delete the binding copies, and update the guides, samples and tests. Done as the entry says, and
      the entry is deleted.
- [x] **7B.8 Small defects.** Cut the server text that `MarkdownHyperlinkActivator` and `CodeActionController` log
      at a fixed internal length (CLIENT-45), remove the quadratic rescan of `SnippetExpander` (INTEL-1), let a
      deferred close follow every move (PROVIDER-5), and give the Avalonia Markdown link an automation peer
      (EDITOR-83). Done when each has a test that fails before its fix, and the four entries are deleted.
- [x] **7B.9 Docs and contracts.** Add the growth route for the Markdown node and plan types (a new node type is
      additive and a host switch keeps a default branch), with that branch in the MarkdownGuide sample; the D18
      and D19 rows; reword the "already completed" remarks of WS-4 to "may complete synchronously"; state the
      save-as failure precedence (WS-8) with tests for the combined cases; say in the guide that a save-as raises
      no `Saved`; fix the UNC typo in ConsumerIntegration, the grammar of `DocumentReplacementChanges` and the
      counts in ClientGuide and ReleaseGuide; give the view queries and `GetSnapshots` a consumer in the sample;
      read the configuration of the packed-dependency guard from the assembly; rewrite CORE-1, WS-30, ABS-5,
      AGENT-7, AGENT-12, EDITOR-28 and EDITOR-64 as the settlement review says. Done when each holds and the
      backlog header is true.
- [x] **7B.10 Close the phase.** A fresh Sonnet xhigh reviewer reads the phase 7B diff for behavior and for what
      1.0 freezes. Fix every finding of Medium or above, then run the gate with `-NoIncremental`. Done when no such
      finding is open and the gate shows 0 build errors and 0 failed tests.

### Phase 7C - Internal cleanups before the first release

The owner asked on 2026-11-04 for a first release as clean as possible, so the backlog entries that change no
public surface and need no measurement, trigger or other machine land here. Tests come first, so the refactors
rest on them, and docs come last, so they describe the refactored code. Each item deletes the entries it lands;
an entry that turns out to need a public change, a measurement or a live check stays, rewritten to say what it
waits on, and the report says so. Left for after the release: the perf entries gated on a measurement, a watch
or a trigger (CORE-5 and KEYS-24 build their harness), PROVIDER-15, PROVIDER-48, EDITOR-72, EDITOR-68, INTEL-41,
REPO-10 and REPO-17 (they wait for the format pass), REPO-1, WS-60, REPO-11, REPO-14, CLIENT-28 and CLIENT-36.

- [x] **7C.1 Repository guards and test layout.** REPO-32, REPO-33 and REPO-24. Done as the entries say.
- [x] **7C.2 Provider test suites.** PROVIDER-43, PROVIDER-52 and PROVIDER-57. Done as the entries say.
- [x] **7C.3 Remaining test debt.** EDITOR-114, EDITOR-30, EDITOR-35, EDITOR-41, EDITOR-81, WS-5, LUA-16 and
      CLIENT-15. Done as the entries say.
- [x] **7C.4 Client and provider internals.** CLIENT-46, PROVIDER-56, PROVIDER-55, PROVIDER-9, PROVIDER-50 and
      PROVIDER-51. Done as the entries say.
- [x] **7C.5 Stop sequence and names.** REPO-36, REPO-31 and REPO-23. Done as the entries say.
- [x] **7C.6 Document store internals.** WS-63, WS-47 and WS-64. Done as the entries say.
- [x] **7C.7 Quick pick internals.** CORE-27 and WS-55. Done as the entries say.
- [x] **7C.8 Editor binding internals.** EDITOR-138, EDITOR-142, EDITOR-48 and EDITOR-89, and the WPF code-block
      height defect EDITOR-146 that item 7C.3 found, because the owner wants no known bug at the release. Done as
      the entries say.
- [x] **7C.9 Language feature internals.** INTEL-13, INTEL-36 and KEYS-48. Done as the entries say.
- [x] **7C.10 Algorithmic perf.** EDITOR-77, EDITOR-103, KEYS-36, CLIENT-38 and KEYS-35, each with a test that
      pins the behavior it keeps. Done as the entries say.
- [x] **7C.11 Sample host.** EDITOR-143 and AGENT-5. Done as the entries say.
- [x] **7C.12 Docs.** REPO-28, REPO-35, REPO-26, PROVIDER-54 and REPO-9. Done as the entries say.
- [x] **7C.14 Record equality.** Item 7C.2 found that `LanguageServerFeatureProviderCapabilities`, a public
      record whose equality a test pins, compares its trigger-character lists by reference, so two snapshots with
      the same characters are unequal, and a later fix would change what a host observes. Settle it before the
      release: state in CONVENTIONS how a public record that holds a collection compares it, give the
      capabilities record value equality over its lists, and apply the rule to every other public record whose
      equality is used or tested. Done when the rule is stated, each such record follows it with a test, and the
      others are listed in the report. It runs after 7C.3.
- [x] **7C.15 Internal perf with a stated fix.** PROVIDER-29, PROVIDER-35, WS-36 and WS-8, whose entries name
      the change and need no measurement or public member. It runs after 7C.11. Done as the entries say.
- [x] **7C.16 Client tests through a scripted transport.** CLIENT-15 as item 7C.3 rewrote it, and the fixed
      absence windows that item 7C.2 left in `Nickelony.Lsp.Provider.Tests`, each replaced by a signal where the
      code under test raises one. It runs after 7C.15. Done when CLIENT-15 holds and every window left has a reason.
- [x] **7C.17 Completion slice and snippet walk.** PROVIDER-48, whose move of the completion resolve flow to a
      collaborator needs no trigger and changes no public member, with the priority ranking moved to its own type;
      and the grammar walk that `SnippetExpander.AppendUnclosable` repeats beside the cache of
      `SnippetConstructScanner`, which item 7C.9 found, removed only if the differential corpus of items 7B.8 and
      7C.9 expands byte-identically. It runs after 7C.16. Done when PROVIDER-48 holds and the walk is gone or the
      report says why it stays.
- [x] **7C.18 Snippet stall.** INTEL-42, which item 7C.17 found: a snippet that repeats a choice-like open and
      ends in a close brace expands in quadratic time, so a faulty or hostile server can stall the thread that
      expands it. The owner wants no known bug at the release. It runs after 7C.17. Done as the entry says, with
      the differential corpus expanding byte-identically.
- 7C.12 also gives the perf entries whose text waits for a measurement or a host report (EDITOR-1, CORE-2,
  EDITOR-29, EDITOR-34, EDITOR-39, EDITOR-44, EDITOR-47, KEYS-13, KEYS-17, KEYS-18, WS-26) the label that says
  so, as the other gated entries carry, removes the three stray `<summary>` lines before `ChangedLines` in
  `shared/Samples/Editing/SampleLineStatus.cs`, and runs after 7C.18.
- [x] **7C.13 Close the phase.** A fresh Sonnet xhigh reviewer reads the phase 7C diff for behavior changes a
      refactor should not have made, and for docs it left wrong. Fix every finding of Medium or above, check the
      backlog header still holds, then run the gate with `-NoIncremental`. Done when no such finding is open and
      the gate shows 0 build errors and 0 failed tests.

### Phase 7D - Completing LocalPaths and FuzzyMatching

The owner wants LocalPaths and FuzzyMatching whole at the release. Each item is additive, but its public shape is frozen at 1.0,
so it follows CONVENTIONS as a new member and lands with its tests. NG_Scripter.NET and Tomb Editor are read-only:
their switch to the packages waits for the adopter work after the release.

- [x] **7D.1 On-disk casing (PATH-1).** Port `PathResolver` and `PathUtilities.ChooseEntry` from
      `NG_Scripter.NET/TRNGScriptCompiler/Kernel/Infrastructure` into `Nickelony.Toolkit.LocalPaths`, with the
      tests of `PathResolverTests.cs` and the `ChooseEntry` cases of `PathUtilitiesTests.cs`. `ResolveScriptPath`,
      `HaveSameFileName` and `EnumerateFilesInsensitive` stay behind. The listing count stays a test seam, not public
      surface. `FileListTracker.ToSpellingOnDisk` resolves through it. Done as the entry says, with the package
      README showing the call.
- [x] **7D.2 Typo-tolerant match (FUZZY-1).** Port Tomb Editor's `Levenshtein.DistanceSubstring`
      (`TombLib/TombLib/Utils/Levenshtein.cs`) into `Nickelony.Toolkit.FuzzyMatching` with its costs unchanged.
      Its `out` value is the end offset of the best occurrence, while the callers name it `startIndex`, so the
      port returns the distance with the matched `MatchRange`, its start found by a traceback. Case handling is an
      explicit choice of the caller, because every Tomb Editor caller lowercases both strings first. It runs after
      7D.1. Done as the entry says, with a test that pins the range, and the README and `docs/FuzzyMatchingGuide.md`
      showing the call.
- [x] **7D.3 Close the phase.** A fresh Sonnet xhigh reviewer reads the phase 7D diff for the public shape against
      CONVENTIONS, the ported behavior against the source, and the docs. Fix every finding of Medium or above,
      then run the gate with `-NoIncremental`. Done when no such finding is open and the gate shows 0 build errors
      and 0 failed tests.
- [x] **7D.4 Atomic writes in Toolkit (WS-61).** The workspace state of item 7D.5 publishes its files whole, as the
      document store and the bookmark sidecar do with copies of their own. Move `AtomicFileWriter` out of
      `Nickelony.CodeKit.Documents` into a `Nickelony.Toolkit.*` leaf, with a result type free of `FileStamp`, and
      let the document store and `SidecarLineFile` write through it. The package name and home follow
      `docs/ArchitectureGuide.md`. It runs after 7D.3. Done as the entry says.
- [x] **7D.5 Workspace state and its bookmark store.** A sidecar file per document clutters the user's folders and
      version control, wakes the file watchers and the language servers' workspace scans, stays behind when its
      document is renamed, and fails in a read-only folder. IDEs keep this state per workspace instead: Visual
      Studio in `.vs/`, JetBrains IDEs in `.idea/workspace.xml`, and VS Code in a per-user database keyed by the
      workspace. The owner calls the sidecar default a design mistake to fix before 1.0, and wants the place
      reusable for the host's own state, such as its open tabs. The decisions:
      - **A workspace state package in `Toolkit`**, because an application with a project folder and no code
        editor needs the same place. It answers where a workspace's state lives, maps a document path to a key
        and back, and reads and writes named state files whole through the writer of item 7D.4. It knows no
        schema: what a file holds is its owner's, so the host stores its tabs or layout there in a form of its
        choosing, with an overload that takes a `JsonTypeInfo<T>` so that a typed entry needs no reflection.
      - **The host chooses the location** from what the package offers: a hidden folder in the workspace, as
        Visual Studio does, or the user's application data keyed by a stable hash of the normalized root, as VS
        Code does. The package computes that hash, so hosts agree on it. It offers no default location.
      - **Keys are workspace-relative paths** with `/` separators, compared under a `LocalPathComparisonPolicy` the
        host passes, so a copied or moved workspace keeps its state. A document outside the root is keyed by its
        normalized full path, so it is stored and not refused.
      - **A corrupt or unreadable file is a failed read**, reported and left untouched, so a later write does not
        destroy what a newer version of the host wrote.
      - **A save keeps the other entries.** A file is shared by every document and by every process that opens
        the workspace, so a save of one entry reads the file, changes that entry and publishes the result whole. A
        write by another process between that read and the publish is the residual race; the docs state it, and
        CORE-16 is rewritten to cover it.
      - **The bookmark store sits on it**, as an `IBookmarkStore` in `Nickelony.CodeKit.Editor` that keeps every
        document's bookmarks in one state file. `BookmarkSidecarStore` stays for a host with no workspace, and the
        docs say which to take.
      - **A rename moves the bookmarks.** `IBookmarkStore` gains a member that moves the stored numbers from one
        document id to another, because an interface member cannot be added after 1.0 without breaking every
        implementer. The sidecar store moves its file, the workspace store moves its key, and the test support
        `RecordingBookmarkStore` follows. Nothing in tomb-gate4 implements the interface.
      - **The sample is the second consumer.** It keeps its state in a hidden folder of its workspace that its
        explorer, its file list and its file watching leave out, stores its bookmarks there, calls the move on a
        rename and a save-as, and restores its open tabs from a state file of its own.
      It runs after 7D.4. Done when the package, the bookmark store, the interface member and the sample change land
      with tests (a rename, a document outside the root, a save that keeps an entry another instance wrote, a corrupt
      file reported and left untouched, the hash stable across casing and a trailing separator where the policy
      ignores case), a guide owns the workspace state and `docs/EditorGuide.md` and the binding READMEs show the
      bookmark choice, and tomb-gate4's `.bkmrk` sidecars are recorded in `temp/overhaul/behavior.md` with the
      one-time import the adopter needs (load from the sidecar store on a miss, save into the workspace store,
      delete the sidecar).
- [x] **7D.6 Close the state.** A fresh Sonnet xhigh reviewer reads the diff of items 7D.4 and 7D.5 for the public
      shape against CONVENTIONS and the architecture rules, the interface member that freezes at 1.0, the save
      race and the docs. Fix every finding of Medium or above, then run the gate with `-NoIncremental`. Done when
      no such finding is open and the gate shows 0 build errors and 0 failed tests.

### Phase 7E - Generic utilities into Toolkit

A survey (`temp/followup5/reviews/toolkit-candidates.md`) found public types in `CodeKit` and `Lsp` packages whose job
is generic. Moving a public type to another package after 1.0 breaks every caller, so the owner wants them in their
`Toolkit` home now, with the internal helpers that the same homes serve. Each move deletes the old type outright, with no
forwarding, records its rows in `temp/overhaul/tool/gen-renames.sh` and a line in `temp/overhaul/behavior.md`, and names
the tomb-gate4 files it breaks. The items run in order, because the gate builds the whole solution.

- [x] **7E.1 File URIs (survey item 1).** Move `DocumentUriConversion` and `FileUriAuthorityPolicy` from
      `Nickelony.Lsp.Client` into `Nickelony.Toolkit.LocalPaths`, named under CONVENTIONS, so an application that takes a
      dropped `file://` URI or an agent's resource URI converts it with the same guards. The provider option
      `FileUriAuthority` keeps its meaning. Done when every caller uses the Toolkit type and its tests moved with it.
- [x] **7E.7 Path below a folder (survey item 6).** Four places derive the part of a path below a folder, or move a
      path from one folder to another, by hand: `DocumentPath` in `Nickelony.CodeKit.Documents`,
      `WorkspaceKeyConversion` in `Nickelony.Toolkit.WorkspaceState`, and `Path.GetRelativePath` with a separator
      replace in `FileWalker`, `FileListTracker` and the sample. `Path.GetRelativePath` compares ordinally on a
      Unix-like system whatever the host's policy, which `DocumentPath` documents as the reason it exists. Add the
      members to `LocalPath` (the remainder below a folder under a `LocalPathComparisonPolicy`, its `/`-separated form,
      and a rebase from one folder to another) and let the four places use them. It runs after 7E.1, which edits the same
      package. Done when no hand-written copy is left and the tests of each caller pass unchanged.
- [x] **7E.2 Callbacks (survey items 4 and 7).** Move `ActionSubscription` from `Nickelony.CodeKit.Editor` into
      `Nickelony.Toolkit.AsyncCoordination` and delete the copy in `shared/QuickPick`. Publish beside it one helper that
      observes a task nobody awaits and reports its fault to a delegate, and let the client's `BackgroundTaskObserver`,
      `ProviderContext.ObserveBackgroundTask` and the sample's FileWatching hook use it, which settles PROVIDER-15.
      Done when no copy of either is left and PROVIDER-15 is deleted or rewritten.
- [x] **7E.3 Dispatcher (survey item 8).** Publish the internal `QuickPickDispatcher` as an `IUiDispatcher` over a
      `SynchronizationContext` in `Nickelony.Toolkit.AsyncCoordination`, so a host with no WPF or Avalonia adapter, and
      a test, has one. QuickPick and the test fakes it replaces use it. Done when the README of the package names it and
      the fakes it replaces are deleted.
      Status: no fake was replaced, because each needs priorities, inline runs, a virtual clock or scripted failures that
      the published type does not give; CORE-24 stays open.
- [x] **7E.4 Child-process lifetime (survey item 2).** Move `IChildProcessLifetimeGuard` and the Windows job object
      behind it from `Nickelony.Lsp.Client` into `Nickelony.Toolkit.Subprocess`, which stays free of a logging
      dependency, so the guard reports through its result or an event. Fold in PROC-1 and give CLIENT-28 and CLIENT-36
      their home. Update the architecture guide and the project-reference guard for the new reference of the client.
      Done when the client binds its server process through the Toolkit guard and the entries are deleted or rewritten.
- [x] **7E.5 Text-file codec (survey item 3).** Move the encoding half of the codec (`TextEncoding`, the strict
      BOM-aware decode with its ordered fallback to an ANSI code page, and the round-trip encode) from
      `Nickelony.CodeKit.Documents` into a new `Nickelony.Toolkit.*` leaf. The line-terminator types stay in
      `Nickelony.CodeKit.Text`, which keeps referencing nothing, and the document store keeps a format type that adds
      the line-ending style. tomb-gate4 uses `TextEncoding` and `TextFileFormat` in about 15 files, so the rows and the
      behavior line carry what its update needs. Done when an application with no code editor reads and writes an
      ANSI code-page file through the leaf, and the document store's round-trip tests pass unchanged.
- [x] **7E.6 Close the phase.** A fresh Opus reviewer reads the phase 7E diff for each moved type's new public shape
      against CONVENTIONS and the architecture rules, behavior a move should not change, and the docs. Fix every finding
      of Medium or above, then run the gate with `-NoIncremental`. Done when no such finding is open and the gate shows
      0 build errors and 0 failed tests.

### Phase 7F - The last cleanups before the release

Phase 7C left out the refactors and hygiene that need a public member, because each is additive after 1.0, and the
completion entries that change a visible default, which nothing published yet protects. The owner wants the first release
as clean as possible and no known bug in it, so they land now. Each entry is done as BACKLOG.md says and deleted when
it lands; nothing is filed in its place. The items run in order after the follow-up review of 8.1 and before 8.3, so the
adopter packs the settled API, and each leaves its changes unstaged and uncommitted for the owner's review.

- [x] **7F.1 Hover and signature help (INTEL-41).** The typed-character decision moves into
      `SignatureHelpController`, the hover hooks get a public copy method, and a host gets a factory for the common
      `HoverDecision`. Done as the entry says.
- [x] **7F.2 One stop sequence (REPO-36).** `StopGate` holds the stop sequence that `StoreTeardown` and
      `CoordinatorTeardown` each write. Done as the entry says.
- [x] **7F.3 One derived-typeface cache (EDITOR-48).** The TextMate and the semantic-token colorizers share one cache
      in the home the architecture guide allows. Done as the entry says.
- [x] **7F.4 Snippet placeholders planned once (INTEL-36).** Done as the entry says.
- [x] **7F.5 One palette for the sample visuals (EDITOR-64).** Done as the entry says.
- [x] **7F.6 One merge of workspace symbols (INTEL-34).** The asking, the merge, the duplicate rule and the
      containment of a failing provider move out of the quick pick into an engine-free type in
      `Nickelony.CodeKit.LanguageFeatures`, which the quick pick calls. Done as the entry says.
- [x] **7F.7 Release stale bookmark anchors (EDITOR-8).** A tracker whose document is swapped releases the anchors it
      holds on the old document, so the old document is not kept alive until the next bookmark change. The owner wants no
      known bug at the release. Done when a test shows the old document collectable after a swap with no bookmark change.
- [x] **7F.8 Completion sizing by measurement (EDITOR-72).** Nothing is published, so the measured sizing replaces the
      constant-based one instead of sitting beside it as an opt-in: the window sizes from its real item containers, and
      the constants of `CompletionWindowOptions` that the measurement makes dead are deleted. Done when the sizing is
      measured in each binding, the tests pin it, and the report lists what to check by hand in the sample at more than
      one DPI and font size.
- [x] **7F.9 Non-activating completion popup in WPF (EDITOR-68).** Nothing is published, so a `Popup`-hosted list
      replaces AvalonEdit's `CompletionWindow` in the WPF binding instead of sitting beside it. The completion logic
      stays; the shell is rebuilt: placement under the caret with the flip near the screen edge, the keys the editor
      forwards to the list, the closing rules, a tooltip the binding owns, and a reposition or close when the owner
      window moves. `CompletionWindowInterop`, the non-focusable item style and the reflected read of the private
      `toolTip` field in `CompletionTooltipResolver` are deleted, and `ConfigureWindow` hands the host what replaces the
      window. It runs after 7F.8. Done when the WPF sample completes, filters, commits and dismisses as before without
      the window taking focus, no reflection is left in the completion code, and the report lists what to check by hand.
- [ ] **7F.10 Documentation runs (REPO-9).** Work the runs that `DocumentationReportTests` reports past the aims down,
      outside the plan files, without cutting a fact or a qualifier. Done when the report lists only runs that hold one
      fact with its qualifiers, each named in the report.
      Status: partly done in `67a75510`. Paragraphs 44 to 0, list items 171 to 15, sentences 157 to 1 and `//` runs 6 to 1,
      each one left named; `///` blocks 1,106 to 939, of which about 765 were not yet worked. REPO-9 is deleted from
      BACKLOG.md.
- [x] **7F.11 Close the phase.** A fresh Sonnet xhigh reviewer reads the phase 7F diff for the new public shapes against
      CONVENTIONS, behavior a refactor should not change, and the docs. Fix every finding, then run the gate with
      `-Stanza -NoIncremental`. Done when no finding is open and the gate shows 0 build errors, 0 warnings and 0 failed
      tests.

### Phase 7G - Features the release should not lack

A ranking of the backlog (`temp/followup5/reviews/backlog-ranking.md`) put these at the top. Each is additive, but the
owner wants them in 1.0: folding is a basic editor feature no binding has, the adopter works around the snippet
indentation by hand and loses its tabstops, and agents failed on the bridge's answers. They run after phase 7F and before
8.3, each entry is deleted from BACKLOG.md when it lands, and each leaves its changes unstaged for the owner's review.

- [x] **7G.1 Folding (INTEL-46).** A contract in `Nickelony.CodeKit.LanguageFeatures` that `textDocument/foldingRange`
      serves and a host can serve from its own parser, a controller that keeps the folds stable across edits until the
      next answer, and the folding margin of each binding over the engine's folding support. Done as the entry says,
      with the sample folding a Lua document from LuaLS and a document from a host-side provider.
- [x] **7G.2 Multi-line snippet indentation (INTEL-28).** The client indents the continuation lines of a multi-line
      insertion to the current line, as LSP's `insertTextMode` asks (`adjustIndentation` is the client default, and
      `asIs` keeps the text), with the snippet's tabstops remapped, so a host needs no `AdjustInsertion` hook for it.
      The entry's remapped placeholders on `CompletionInsertion` land too, for a host that rewrites a snippet otherwise.
      Done when a LuaLS `function ... end` snippet commits indented with working tabstops in each binding, and the
      entry's test passes.
- [x] **7G.3 Unknown command arguments (AGENT-15).** Done as the entry says.
- [x] **7G.4 Failures that tell the caller what to do (AGENT-9).** Done as the entry says.
- [x] **7G.5 Close the phase.** A fresh Sonnet xhigh reviewer reads the phase 7G diff for the new public shapes against
      CONVENTIONS, behavior, and the docs. Fix every finding, then run the gate with `-Stanza -NoIncremental`. Done when no
      finding is open and the gate shows 0 build errors, 0 warnings and 0 failed tests.

### Phase 8 - Closing the release

This phase starts only after item 13.6 of the overhaul passes and phases 7A to 7G are done.

- [x] **8.1 Follow-up review.** Two Sonnet xhigh reviewers read only the diff of this plan (from the commit
      recorded in `temp/followup5/baseline.md` to `HEAD`), one for behavior and one for structure and docs,
      under REVIEWING's "Closing a release". Done when no finding of Medium or above is open.
- [x] **8.2 [owner] Format pass** over the tree, which holds the overhaul's diff and this plan's, then the
      gate once more with `-Stanza`. Done when the Stanza-on build reports no ZA warning other than ZA0301 and
      ZA0302, which item 5.2 settles, and the limit reports ZA1002 to ZA1006, which no format pass clears: each
      needs a refactor by hand, or the owner turns the rule off. It waits for Stanza, so it may come long after phase 7A. Items 8.1 and 8.3
      do not wait for it, while items 5.2 and 8.4 to 8.7 do, because a package must hold the formatted source.
- [x] **8.3 Adopter.** Pack the settled tree into `artifacts/packages`, the feed that the adopter's
      `NuGet.config` reads (delete the old `.nupkg` and `.snupkg` files there first), then update tomb-gate4
      to the settled API on its local branch, build it and run its tests, from the tables of the overhaul and
      the rows this plan added. The packs carry the default suffix, so its version properties follow them, and
      item 8.5 points them at 1.0.0 after the repack. Done when it builds with 0 errors, its tests pass, and
      `temp/overhaul/tool/adopter-check.cs` (it reads the Debug build of `src`) reports no uncovered name.
- [ ] **8.4 Version (D12).** Drop the default `VersionSuffix` and compose `Version` from the prefix alone when
      there is no suffix, and drop `--prerelease` from every `dotnet add package Nickelony.*` line of the Markdown files; the two
      `roslyn-language-server --prerelease` lines install a third-party tool and stay. Done when `dotnet pack`
      produces `1.0.0` packages whose in-repo dependencies are the exact range `[1.0.0]`, and a restore shows
      no NU1901 to NU1904 finding.
- [ ] **8.5 [owner] REPO-14 and the push.** The spot-check includes the default colors of the margins and of the
      diagnostics, which EDITOR-64 calls sample brushes and which 1.0 freezes. Repack the feed from the settled
      tree after the old packages are
      deleted, spot-check it, build the adopter against the 1.0.0 packages, push once item 14.1 of the
      overhaul (the repository rename and the icons) is done, and confirm the Windows and Linux jobs
      pass (REPO-1).
- [ ] **8.6 [owner] Publish**, then REPO-11's badge check, and delete this file.
- [ ] **8.7 Baselines at the release (D12).** Move the entries of each `PublicAPI.Unshipped.txt` into its
      `PublicAPI.Shipped.txt`, leave the unshipped file with its `#nullable enable` header, and report that
      `AGENTS.md` (the baseline sections) needs the owner's edit. Runs after 8.4 and before the repack of 8.5.
      Done when the build reports no RS0016 or RS0017 and every shipped file holds its entries.

## 7. Open questions for the owner

- `AGENTS.md` does not say that the build needs the .NET 10 SDK (review S9-note-1). The file is the owner's.
- Since item 7B.7, `AGENTS.md` is wrong in two places: the Layout section's group folders lack
  `AsyncCoordination/`, and the Editor bindings section's defines lack `AVALONIAASYNCCOORDINATION`, which selects
  the namespace of `shared/AsyncCoordination` as `AVALONIAKEYBINDINGS` does for `shared/KeyBindings`.
- Since item 7C.5, the sentence of the Editor bindings section that says the key-binding and quick-pick adapters
  define their symbols is wrong too: a toolkit adapter and its test project state `<AdapterEngine>Wpf</AdapterEngine>`
  or `<AdapterEngine>Avalonia</AdapterEngine>`, and `Directory.Build.targets` defines `AVALONIA` plus the
  capitalized name of the group folder, so no adapter project defines its symbol by hand.
- D14 to D19 were taken for the owner during phase 7B and are already in the code; overturning one means a
  change before the release, not a skipped step.
- The structure review of item 12.4 of the overhaul left one Medium finding, S-1, as the owner's
  rename (`temp/overhaul/progress.md`). Its text is not in the tree, so nothing here carries it.
- `OVERHAUL_PLAN.md` names `FOLLOWUP_PLAN_4.md` in its sections 2, 3, 5, 7 and 8. Read each as this file: the
  item numbers it cites (8.3, 8.5 and phase 8) are unchanged, and its D10 and item 2.7 are absent here.
- D1 to D13, without D10, stand unless the owner overturns one before its phase starts.
- **Reorder the backlog after the release work.** `temp/followup5/reviews/backlog-ranking.md` ranks every open entry
  by value with a per-section order, proposes label changes, and lists entries to merge or delete (duplicates, entries
  with no consumer or trigger, and stale claims such as SHELL-1's). Once phases 7F and 7G land, apply the order within
  each section and the changes the owner approves. INTEL-40 stays in the backlog for after 1.0: a host preference, not
  common completion behavior, and additive.
- **Product families, before 1.0.** A package id and a namespace freeze at publication, so this is decided before
  phase 8 or not at all; where the source lives can change later. The proposal on the table, not yet taken: a
  `CommandKit` family with no bare root package (`Nickelony.CommandKit.Commands`, `.KeyBindings` with its adapters,
  `.Mcp`, and `.Palette` for today's `QuickPick.Commands`; `Arpeggio` is the branded alternative to `CommandKit`, with
  the same descriptive leaves), `QuickPick` as a family of its own
  (`Nickelony.QuickPick` with `.Files` and its adapters), and the rest staying in `Toolkit`. KeyBindings
  references nothing and binds to command ids as strings, so the family's README says it needs no other package. A
  split into several repositories waits until after 1.0, because publishing in dependency order (Toolkit, then
  CommandKit and QuickPick, then CodeKit, whose controllers use QuickPick, then Lsp) turns each cross-family change
  into several releases. The repository name planned as `Nickelony/Toolkit` reads oddly once those families leave
  Toolkit.
