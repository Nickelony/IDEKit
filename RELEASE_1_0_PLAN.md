# The 1.0 plan

Temporary plan at the repository root, written on the owner's request on 2026-11-10. It replaces
`FOLLOWUP_PLAN_4.md`, which cut the other way (breaking changes only, no features). Nothing in it leaks into
code, comments, guides, READMEs or `BACKLOG.md`: no phase number, no item number, no decision id, no "plan"
wording. The owner deletes it when every box is ticked.

## 1. Goal and cut rule

1.0 ships as the complete toolkit for building a code editor or an IDE in .NET: every LSP feature a host
expects, the editing comforts of a modern editor, the IDE surfaces around the editor, and an agent bridge with
consent. Every backlog entry is pulled forward unless it is low-value, blocked upstream, or a package split
that waits for 2.0 under the owner's rule of 2026-11-08. Breaking changes are allowed until the release phase;
after it, a breaking change costs a major version.

Each item names its backlog entry, and that entry is the specification: read it before starting, and delete it
in the commit that finishes the item. An item marked **new** has no entry; its line here is the specification,
and the executor writes the design into the guide that owns the topic.

## 2. Rules for the executor

- `AGENTS.md`, `CONVENTIONS.md` and `REVIEWING.md` are binding, and so are the owner's standing rules:
  - never run `format.ps1`; reformat one touched file at a time as `AGENTS.md` allows, or run
    `stanza-format --since <ref>` only when the owner asks;
  - commit per checkbox, tick it in this file, and never push;
  - update `PublicAPI.Unshipped.txt`, the guides and the readmes in the same commit as the change;
  - grep the adopter `tomb-gate4` before deleting or renaming a public member, and list the break for its
    migration, but never let adopter cost stop a rename.
- Implementers are Sonnet agents at high effort (xhigh for concurrency and correctness items). Each phase ends
  with a read-only Opus review of the phase's commit range; the coordinator verifies each finding, a Sonnet
  agent fixes them, and an Opus follow-up reads the fix diffs.
- One agent builds a tree at a time. To run two lanes at once, give each lane its own git worktree and merge
  at the phase gate; the Lsp lane and the CodeKit and Toolkit lane rarely touch the same files, but both touch
  `BACKLOG.md`, so a lane edits only its own sections. A worktree below the repository does not find the
  Stanza checkout by its relative path, so its builds skip the ZA rules; set `StanzaRepoRoot` to the
  checkout's absolute path in that lane, or build the merged result in the main tree before the gate.
- A phase gate is a full `dotnet build .\Nickelony.slnx --no-incremental` with 0 warnings and a full
  `dotnet test .\Nickelony.slnx` with 0 failures, run with absolute paths.
- A feature lands in both editor bindings through the shared source the editor sharing guide describes, with a
  sample that shows it and a binding test in each engine.

## 3. Decisions

| Id | Decision | Reason |
| --- | --- | --- |
| D1 | Pull every entry forward except the list in section 5. | The owner asked for a complete 1.0. |
| D2 | Breaking changes land in phase 1 where possible, and are allowed in any phase before phase 10. | A breaking change after 1.0 costs a major version; doing the shape first spares later phases a rework. |
| D3 | A debug adapter (DAP) family is out of 1.0 and is the headline of 1.1. | It is a new family with its own views (breakpoints, call stack, variables); it is additive, so it breaks nothing by waiting, and it would double the scope. |
| D4 | Package splits and moves (V2-1, V2-2, V2-4; D21 takes V2-3 and V2-7) are ranked by the sweep of 9.4; the owner picks which land before 1.0, and the rest stay for 2.0. | The owner's guidance of 2026-11-08 (no split for tidiness alone) is a guideline, as the owner said on 2026-11-13: a split that is good hygiene costs least before 1.0 freezes the shape. |
| D5 | Every measurement-gated, watch and perf entry is measured in phase 8 with the harness from phase 0, fixed when it misses its gate, and deleted with its numbers recorded in the guide when it does not. | A gate that is never measured never closes. |
| D6 | The editor staples the code lacks (breadcrumbs, sticky scroll, bracket pairs, indent guides, rename preview) join phase 4 as new items. | A modern editor has them; a grep of `src`, `shared` and `BACKLOG.md` finds none. |
| D7 | INTEL-52 is split: document colors, linked editing and inline values come forward; monikers and notebook sync stay. | The first set changes what a person sees in the editor; the second has no host or server that asks. |
| D8 | The diff and merge package (V2-6) comes forward into phase 5. | It is a new feature, not a split, and a diff view is an IDE staple; `LineDiffer` and a word diff are its base. |
| D9 | REPO-10 (the 120-column documentation width) runs in phase 10 with the documentation pass. | The owner earmarked it for the cleanup pass. |
| D10 | `DocumentUri` and `DocumentIdentityPolicy` live in `Nickelony.Toolkit.LocalPaths` (interim; owner may revisit). | The leaf owns `FileUriConversion` and every consumer references it; a leaf cannot reference another leaf. |
| D11 | Virtual and remote document content is held by the host and synchronized straight to the provider; the store gets no per-scheme file system (interim). | Smaller, and a per-scheme file system stays additive. |
| D12 | No case-sensitivity probe per volume; hosts declare volumes on `DocumentIdentityPolicy` (interim). | A probe is a file-system side effect that races. |
| D13 | The Lua and Roslyn profiles keep `DocumentSchemes` at `file` until a real-server check passes (interim). | A server that mishandles `untitled:` stays safe until verified. |
| D14 | The Passenger comparison of 2026-11-12 comes forward under D1: items 3.20 to 3.25, 4.19 to 4.28, 5.12 to 5.19, 6.22 to 6.27 and 7.8, and 6.28 (updates through Velopack) by the owner's decision; UTF-32 files, Roslyn project contexts and a local history stay (section 5). | The plan pulls every entry forward unless it is low-value; each of these is something a modern editor or IDE has. |
| D15 | Docking, Git and a terminal are new families after 1.0, and multiple carets wait for an engine that has them. | Each is a new family as large as DAP (D3) and additive; a host docks our panels in AvalonDock (WPF) or Dock (Avalonia) today; multiple carets need an engine of our own (the 2.0 study). |
| D16 | Plugins come after 1.0; 1.0 only makes them additive (6.29). | The registry study found one change that breaks later, the untyped catalog event; every other registry is sealed or has a sibling-interface seam. Key bindings keep context tokens, availability and the dispatcher chain instead of `when` expressions, because a plugin registers code and needs no condition written as data. |
| D17 | The scout's API-shaping rows land before 1.0 (3.26, 3.27, the popup names of 6.17 and the design of 6.30), and four rows for the hosts too (4.29, 4.30, 5.20, 6.31); the rest waits in the backlog. | A change to `Diagnostic` and to the edit model breaks hosts after 1.0, the popups and generators are rewritten now, and the four host rows serve script editors with no server and compilers whose output is the only diagnostics. |
| D18 | Adapters over AvalonDock and Dock land in 1.0 (6.32, 6.33); a docking family of our own stays after 1.0 (D15). | TombIDE adopts AvalonDock with floating windows, so a host needs them, and a floating group added to the editor layout after 1.0 would change what a host walking the layout sees. |
| D19 | The modern editor look of the samples becomes a library feature where it suits the library (6.35); an own text engine is not needed for it. | The owner judged the prototype a significant improvement, and the look study reproduced every difference from Visual Studio Code with properties, margins, a text-view layer and theme keys in every engine. |
| D20 | The additive features leave 1.0 for the backlog: 2.12, 2.13, the open half of 2.7, 4.23, 4.26 to 4.28, 5.15, 6.31 and the measurements of phase 8; 4.24 and the caret and wheel of 6.35 become ideas; 6.22, 6.25 and 6.26 are ticked with their macOS and X11 runs in REPO-43. 4.29 and 4.30 stay. | Each moved item adds public surface in an additive form or fixes behavior without a break, so a minor release carries it; 1.0 keeps the breaking changes, the lookless work, the editing and language comforts a host meets every day, and the release work (owner decision of 2026-11-14). |
| D21 | THEMING-4, THEMING-7, V2-3, V2-7 and the whole of UNDO-1 land at the start of phase 9, before its review (owner decision of 2026-11-14). | Each changes a published member, so after 1.0 it waits for a major version: the key renames break host themes, COLOR-1 needs the neutral color type, and the undo history replaces two public undo models (the tree list's `UndoHistory` and `WorkspaceEditHistory`) and renames the command runner's `UndoScopeFactory` to `UndoGroupFactory`, which stays as the seam. |
| D22 | EDITOR-110, KEYS-37, EDITOR-206, WS-68, EDITOR-233, THEMING-8, EDITOR-214, THEMING-6, INTEL-53, WINDOW-1, WS-67, MSGBOX-3, COLOR-1, DOCKING-1, TREELIST-14, TREELIST-15, V2-12 and V2-13 land in phase 9 before its review; CONTROLS-3 leaves the plan; AvalonDock 5.0.2 is allowed now, before it is two weeks old (owner decisions of 2026-11-15). | EDITOR-110 replaces a published hook typed to the completion window of AvaloniaEdit, KEYS-37 changes what a key stroke is, and TREELIST-14 proves that the solution view of TREELIST-13 can come later without a break. The others are what a host meets first: Tomb Editor waits on WS-68, WINDOW-1, MSGBOX-3, COLOR-1 and DOCKING-1, and a user of a modern editor expects the jump history, the transforms, the character marks and imported themes. TombIDE hides entries that the globs of the file tree cannot express (TREELIST-15), and the drag and drop and color packages take names that hide no engine type (V2-12, V2-13). `Nickelony.Toolkit.SpacedPanels.Wpf` keeps a name that says what it holds, and the input controls of CONTROLS-1 ship later as packages named for what a reader looks for. |
| D23 | The regional reviewers of 9.1 also compare each area with the products and libraries that lead it, and 9.4 reads the public surface with a reviewer per family and a cross-cutting one; both act on High and Medium findings, on a Low only when it is cheap hygiene, and on a rename or move only when the gain is objective (owner decision of 2026-11-15). | The owner wants best-in-class implementations and a library set that a newcomer navigates at a glance. A comparison names where an area falls short of the documented behavior of the products that lead it, which is a finding, and where it does better, which the package readme can say. One reviewer cannot read the whole public surface closely, and consistency across the families needs a reader of its own. A finding that rests on taste, which another reviewer could reverse, is rejected with its reason; churn is accepted when the improvement is clear and objective, such as a name that misleads, one concept with two words, or a type in a namespace that does not hold its kind. |
| D24 | The documentation guidelines of the proposal of 2026-11-15 are adopted: a summary on every public and protected member that states what its name does not, with `CS1591` enforced once phase 10 has written them; length aims in words per element instead of lines; the banned-phrase table as decided; typed lists and no inline emphasis in `///`; the serial comma; one summary opening per member kind; guides split by task. Haiku reworks the docs unless Sonnet objectively wins a blind pilot that Opus grades (owner decisions of 2026-11-15). | A NuGet reader sees only the signature, so each public member needs the fact the signature does not carry; an aim in lines changes its meaning when the width moves to 120 columns; several bans caught honest uses; DocFX drops the items of an untyped list; and the docs are many, so the cheaper model takes the pass unless the pilot shows it loses readability or facts. |
| D25 | Fable runs the bug-hunting regional reviews of 9.1 for the Lsp client and provider, Documents (the document store, the view coordinator and the docking synchronizer) and file watching with its supervision, and the follow-up review of the undo fixes; Opus runs the other reviews (owner decision of 2026-11-15). | The Fable review of the undo package found and reproduced three High and five Medium defects in state, ordering and cancellation, at about 3 percent of the weekly Fable allowance; those regions hide bugs of the same kind, while names, structure, the public surface, docs and the market comparison are breadth reads that Opus serves. |
| D26 | The gaps that the lanes and drives of 2026-11-15 found in published controls and the samples land in phase 9 before its review: TREELIST-16, TREELIST-17, TREELIST-18, KEYS-49, COLOR-4, INTEL-57, REPO-45, REPO-47 and UNDO-11, with EDITOR-235, which the owner added the same day; REPO-46 stays in 1.3 (owner decision of 2026-11-15). | A keyboard trap and an unnamed channel are accessibility failures of controls about to be published; a thread promise that no code keeps and a duplicate diagnostics shape are contracts that cost a break after publication; a hang of a UI Automation search can hang a screen reader; and the samples and the gate run many times in phases 9 and 10, so a stale layout message, an undo that ignores focus and a flaky budget test cost more than their fixes. REPO-46 is the theme of AvalonDock in a sample, which the docking guide documents. |
| D27 | The review of 9.1 and 9.4 runs in two rounds: the cross-cutting structure and names reviewers and the public surface reviewer of each family first, and the regional reviewers of 9.1, the bug hunts of D25 among them, after the renames and moves of the first round land (owner decision of 2026-11-15). | A rename or a move touches many files, so a regional finding written before it cites names and lines that it changes, and its fix lane collides with the rename lane. Settling the vocabulary and the placement first lets the regional reviewers read the names that ship, enforce the updated vocabulary guard and `CONVENTIONS.md`, and leave the names to the first round. |
| D28 | The extractions that review round 1 put to the owner land in phase 9 before round 2: `Nickelony.Toolkit.FileOperations` from TreeList.Files, a neutral `Nickelony.Toolkit.ColorPicker`, a `Nickelony.Toolkit.TextSearch` leaf for the find-pattern rule, the will-save contract in `CodeKit.LanguageFeatures.Synchronization`, and V2-2, the line terminators and `TextFileFormat` in `Toolkit.TextFiles` (owner decision of 2026-11-16). | Each one gives a concept one home or lets a host take a feature without a package it does not need, and each is breaking after publication, so it lands while nothing has shipped. |
| D29 | The comparison of every Toolkit and CodeKit package with the public .NET packages that do the same job (2026-11-29) adds 9.32 to 9.34 as new items, which land before 10.3. Its additive findings go to the backlog: PROC-10, DIFF-1, COLOR-5, EDITOR-296, DRAGDROP-2, ASYNC-1, LOC-3, and REPO-61 for after publication. The screen eyedropper is already COLOR-3. The features are adopted from the documented behavior of those packages, never from their code (owner decision of 2026-11-29). | A default or a behavior that 1.0 publishes costs a major version to change. Subprocess cancel kills where CliWrap stops gracefully first. The `.editorconfig` reader has never been run against the official test cases. The plural format must leave room for ordinals and select. Everything else adds public surface without a break, so a minor release carries it. The research reports are outside this repository, in `tomb-gate4-work\research`. |
| D30 | The owner's decisions of 2026-11-30: the `Imaging` group of EXTRACTIONS.md lands whole before 10.3 (9.35, 9.36) under the name `Nickelony.Toolkit.Imaging`, with the faster profile of the PNG writer (9.37); KEYS-39 (9.38) and LOC-1 (9.39) come forward from the backlog, and LOC-1 takes a plural-text value of `Nickelony.Toolkit.Localization`; the `NumericUpDown` package of CONTROLS-1 starts now (9.40) and ships in 1.0 only if its reviews pass before 10.3. | The move of `RasterImage` and `PngCodec` breaks a compiled host, so it costs least before 1.0 (D4), and landing the new formats with it lets each host migrate once; the others are additive and ready to build. |
| D31 | The owner's split decisions of 2026-11-30, from the package split research of that day: `Nickelony.Toolkit.FileOperations` gives its archive extraction and its recycle bin packages of their own (9.42), the editor layout model of `Nickelony.CodeKit.Documents.Views` becomes a package of its own, and the layout and the docking packages move to the `Toolkit` family as `Nickelony.Toolkit.EditorGroups`, `Nickelony.Toolkit.Docking`, `Nickelony.Toolkit.Docking.AvalonDock.Wpf` and `Nickelony.Toolkit.Docking.Dock.Avalonia` (9.43), the operating-system lookup of `Nickelony.Toolkit.NativeIcons` was to become `Nickelony.Toolkit.NativeIcons.Host` (9.44, dropped the same day), and the chat transcript leaves `Nickelony.CodeKit.Markdown` (9.45). | Each moves public types and breaks a compiled host, so it lands before 1.0 or waits for 2.0 (D4); each lets a host take one part without the dependencies of the other. The rename of 9.43 follows from the split: after it the layout and the three docking packages reference no `CodeKit` package, and a host that docks the panes of an application with no code editor, such as a 3D map editor, takes them, so the family test of the architecture guide places them in `Toolkit`, where the family guard keeps them clean. |

## 4. Phases

### Phase 0 - Ground and tooling

- [x] **0.1** Delete `FOLLOWUP_PLAN_4.md` (owner's file; ask before deleting). Status: deleted; git history
  keeps it, so no question was needed.
- [x] **0.2 (REPO-42)** Pin the workflow actions by hash, add `global.json`, add a repository `nuget.config`.
  Status: the actions are pinned, `global.json` names SDK 10.0.100 with `rollForward: latestFeature`, and a
  full restore into an empty package folder works with `nuget.config` (`<clear/>`, nuget.org, `*` mapped to
  it). The validation mode is `require` with the three nuget.org repository certificate fingerprints as a
  trusted signer: a restore into an empty package folder takes every package with no warning, and a changed
  fingerprint fails it with NU3034. The pins and the `global-json-file` setup take effect on the owner's next
  push, and the first run must show `setup-dotnet` installing from `global.json`, the 8.x runtime beside it,
  and a Linux restore without NU3034 or NU3028.
- [ ] **0.3 (REPO-1)** Confirm the Linux leg and widen it. Status: the `linux` job now also builds and runs
  the suites of Text, Editor, LanguageFeatures, LanguageFeatures.Controllers, Markdown, TextMate,
  Documents.Views, AsyncCoordination, FuzzyMatching, KeyBindings, QuickPick, QuickPick.Files and
  QuickPick.Commands; their tests were read for Windows assumptions and the drive-letter ones already carry
  `OSCondition` or take the path policy as a parameter. Unticked until a push shows the first run: every Linux
  step green or a failure that names a Windows assumption (suspects are the drive-letter string cases of
  `FileQuickPickProviderTests`, the file-system tests of `SidecarLineFileTests` and
  `BookmarkWorkspaceStoreTests`, and the pipe tests of Commands), plus what a ninth relay does on a Unix
  socket for `docs/CommandsGuide.md`. The Avalonia suites (headless Skia), `Nickelony.Repository.Tests` and a
  macOS leg were left out and stay in the entry. TREELIST-7 (the file explorer on Linux and macOS) joins this
  item: its first CI run confirms it.
- [x] **0.4 (REPO-41)** Remove the two races from the WPF test host. Status: neither crash reproduced in 200
  stress runs of the WPF and Avalonia suites before the change, so the fixes rest on reading the code: the
  helper's window procedure now comes off when WPF disposes the window's source, keeps its table entry until
  the window is destroyed, and falls back to the default procedure for a message it has no entry for. The
  backspace test does not read the ambient keyboard modifiers, and the thousand-rows test waits for the rows
  and the first layout pass. 204 stress runs after the change were green. The 20 parallel solution runs stay
  with the owner; `BACKLOG.md` REPO-41 keeps that check.
- [x] **0.5 (REPO-44)** Replace the fixed delays of the explorer scroll test. Status: the test waits with
  `SampleTestHost.WaitUntilAsync`, which resumes on the UI thread, and a dispatcher barrier where it asserts
  that nothing moved; `TestPolling` resumes off the UI thread and is not linked into that project. The file
  passed 20 runs in a row.
- [x] **0.6 (REPO-38, REPO-39)** Derive the engine package lists from the project names; hoist the repeated
  library properties. Status: `dotnet pack` of the solution before and after gave the same 84 files, and each
  nuspec and each package's file list matched exactly (the repository commit in the nuspec masked). A
  temporary public type still failed with RS0016, and a temporary `-windows` target and a temporary Avalonia
  package or project reference in a neutral library each failed the build.
- [x] **0.7 (CORE-5, KEYS-24)** The benchmark harness for the Text, Editor and KeyBindings hot paths, which
  phase 8 uses.
- [x] **0.8 (REPO-43)** The two agent rules in `AGENTS.md`.
- [x] **0.9** Phase gate and Opus review. Status: review fixes applied; gate at `7221f151`: 0 warnings, 15,436
  passed, 0 failed, 57 skipped.

### Phase 1 - The 1.0 shape: every breaking change

Lsp:

- [x] **1.1 (PROVIDER-18)** Document identity beyond the local path: untitled, virtual and remote documents,
  and a case policy per volume. The largest item of the plan; design it in `docs/ProviderInternals.md` first.
  Status: C0 (`f76f3b61`, the design in `docs/ProviderInternals.md`) and C1 (`feee7a6c`, `DocumentUri`,
  `DocumentIdentityPolicy` and `DocumentUriComparer` in `Nickelony.Toolkit.LocalPaths`, additive) and C2a
  (`6b36a60d`, the snapshot loses its identifier; `b08d7f0d`, the contracts of `CodeKit.LanguageFeatures`, the
  controllers, the bindings and the provider boundary take a `DocumentUri`, and the provider ignores a
  document that is no file) landed. C2b (`726a25a3`: the document store, its views, the bookmark stores and
  the open tabs of the quick pick take a `DocumentUri`, the store compares documents by the
  `DocumentIdentityPolicy` of its options, and `StoreDocumentUri` is gone) and C3 (`a07c9ec5`: the client takes
  a `DocumentIdentity` option, keys its diagnostics by `DocumentUri` and rejects duplicate roots per volume)
  landed too, and so did C4 (`e1927471`: the provider keys its collections and its scheduler by `DocumentUri`
  under the new `DocumentIdentity` option, which replaces `PathComparison`), and C5 (`0176604c`: a profile lists
  the URI schemes it serves in `DocumentSchemes`, so a document that is no file reaches the server, a rename
  across schemes is a close and an open, and the Lua and Roslyn profiles stay at `file`), and C6 (`0b781c33`:
  the comparer answers which paths lie under a directory, so a case-only rename, the directory operations of
  the store and the case-only move of the file system follow the volume that holds each path, and the open
  editors and workspace symbol modes take the `DocumentIdentity` of the host; the watchers keep `FileDefault`,
  see PROVIDER-64), and C7 (`071d9f72`: the store creates an untitled document with `CreateUntitled`, a save-as
  gives it a file and keeps its key, the operations that need a file report `NotOnDisk`, and the view coordinator
  creates one with a view through `CreateUntitledWithViewAsync`), and C8 (`08c17309`: `AttachViewAsync` attaches a view to a
  tracked document by its `DocumentUri`, so a split view and a preview join an untitled document; `30fe075a`: the samples get
  New file, Save as and the question on closing an unsaved untitled tab, and PROVIDER-18 is closed). The live drive of both sample
  heads ran through the window and its keys; the agent bridge was not driven, because its approval question needs a person.
- [x] **1.2 (CLIENT-27)** The typed per-feature request facade. Status: `4ea9d37e4` (the typed methods) and
  `7e91f7c61` (the provider sends through them).
- [x] **1.3 (CLIENT-4, CLIENT-8)** Model the optional protocol members and the initialize payload extension
  seam. Status: `d87f6714a` (CLIENT-4), `7324f2857` and `c6406b053` (CLIENT-8).
- [x] **1.4 (ABS-2, ABS-3, ABS-5)** Formatting options extension; rename validation with `prepareRename` and a
  rename preview (D6); capability flags for the features the snapshot lacks. Status: `6314b8a5` (ABS-2),
  `39c1944d` (ABS-5), `3421d9c3` (ABS-3; the preview is a model, no UI).
- [x] **1.5 (LUA-2)** Structured startup-failure data instead of library-authored copy. Status: `f88aba8d5`.

CodeKit:

- [x] **1.6 (EDITOR-19)** The token version on `ISemanticTokensSource` and its event args (the contract half;
  the carry lands in phase 4). Status: `dad48e068` (the carry is 4.1).
- [x] **1.7 (EDITOR-10)** The on-enter action model on `IIndentationPolicy` itself. Status: `90de9851`.
- [x] **1.8 (EDITOR-12)** The auto-closing strategy shape. Status: `6314b935`.
- [x] **1.9 (EDITOR-26)** A replaceable code-action menu. Status: `ef306f92`.
- [x] **1.10 (INTEL-3, INTEL-4, INTEL-5)** Snippet-expander pluggability; the outline builder factory; the
  unset state of `InsertText` and `FilterText`. Status: `4a0dfb9c` (INTEL-5), `95687b4b` (INTEL-4), `a94a519e`
  (INTEL-3).
- [x] **1.11 (WS-29, WS-23, WS-11, WS-17)** The async view contract as the contract, not a sibling; the
  view-issue reason; store-level document defaults; `IDocumentFileSystem.CreateDirectoryAsync`. Status:
  `4b84a260` (WS-23), `4343c306` (WS-11), `fcdcaa04` (WS-17), `813f2954` (WS-29).

Toolkit:

- [x] **1.12 (V2-5)** Asynchronous stores for key bindings and recent items.
- [x] **1.13 (V2-9)** Rename the public roles the vocabulary stretches. Status: `13c4621b4`
  (`FileWatchSupervisorRequest`), `9a7425fdc` (`StopGate` in `Nickelony.Toolkit.AsyncCoordination.Teardown`),
  `0a56c316f` (`PrimaryModifierProfile.Windows`, `Linux` and `MacOS` like the key display presets; `Default`
  removed); a scan of the public surface found no other stretched role.
- [x] **1.14 (KEYS-29)** A `when`-expression subset for bindings. Status: decided, not built: the existing
  answer (chain tiers gated by `CanRunCommand`) is documented and both rejected options are recorded in
  `docs/KeyBindingContextDesign.md`; the owner confirmed it on 2026-11-13 (D16), so no expression language is
  built.
- [x] **1.15 (AGENT-16)** The approval callback of the MCP bridge, with its refusal wording.
- [x] **1.16** Phase gate, Opus review, and the tomb-gate4 break list updated. Status: two Opus reviews of the
  phase, fixed by `4d6ff3fcd` to `b80a56bbb` (key bindings, the agent bridge decision, the enter action, the
  Lows), `71be211c6` to `99a4f06e7` with `da8f408cb` (the Lsp surface), and `6577d2e5b` to `4b10438fb` with
  `c4068a18a` (document identity: `DocumentUri` value equality, one identity policy, one semantic-token read,
  view cancellation); gate m46c green at `4b10438fb`; the tomb-gate4 break list is current.
- [x] **1.17 (CLIENT-53)** One event for every server refresh request (triage of 2026-11-13):
  `SemanticTokensRefreshRequested` and `DiagnosticRefreshRequested` fold into `ServerRefreshRequested` as two
  more `ServerRefreshKind` members and are deleted, as the entry says. It deletes public events, so it lands
  before 1.0. Status: `88b05dd86`; the dispatcher delivers pending refreshes in `ServerRefreshKind` order.
- [x] **1.18 new** Open enum sets (Opus enum review of 2026-11-13): `DocumentSymbolKind` becomes a sealed
  class in the shape of `CompletionItemKind` (an identifier, the well-known kinds as static members, `Generic`
  and `Section`, `CreateCustom` and `FromIdentifier` keeping an unknown identifier as custom, and a JSON
  converter that writes the identifier, which `CompletionItemKind` and `FoldingRangeKind` gain too), so an
  unknown protocol kind reads as `Generic` instead of `File` and a hierarchy item with one is kept; the enums
  whose set grows outside our control (`ServerRefreshKind`, `FeatureRefreshKinds`, `KeyCode`,
  `NativeWindowKind`, `StringLiteralStyles`, `CommandMcpShellKind`, `IconTargetKind`,
  `LocalizationProblemKind`, `FileNameStyle`) say in their remarks that they can grow, so a later member is
  additive; `MessageType.Debug` and `WindowMessageKind.Debug` from LSP 3.18; and an enum pin test in each
  package that has public enums and none. Done when a document symbol, a workspace symbol and a hierarchy item
  with an unknown kind show as `Generic` in tests, a host's custom kind round-trips through the agent-bridge
  JSON, and tomb-gate4's symbol providers compile unchanged. Status: `d6dc030d6`, `835b4357d`, `df58c9ebe`,
  `71f218d9e`.

### Phase 2 - Robustness and defects

- [x] **2.1 (CLIENT-51)** Kill a hung server without the shutdown wait; the optional probe hook. Status:
  `8987c6deb` and `ec2bb126a` (the profile hook).
- [x] **2.2 (PROVIDER-63)** Cap the restarts of a server that keeps dying. Status: `efebd5f48` (3 restarts in
  5 minutes by default).
- [x] **2.3 (PROVIDER-13)** The generation fence of the watch supervisor's captures (a lost delta and a bulk
  `Created` dispatch are defects today). Status: `fef7d42f`.
- [x] **2.4 (PROVIDER-62)** Retry a request under its document's URI after a rename. Status: `cac65bf84`.
- [ ] **2.5 (PROVIDER-59, PROVIDER-60)** Report and retry a missing watch root; default watcher factories.
  Status: `e6525ab3` (the supervisor reports and retries a missing root) and `9627c6bfb` (the provider wires
  it: `MissingRootRetryInterval`, `FileWatchRootUnavailable`, `FileWatchReconciliationFailed`); PROVIDER-60 is
  done, and PROVIDER-59 stays open only for what a deleted root raises on Linux and macOS, which an
  `Integration` run there settles. PROVIDER-64 (a watcher that reads the case rule of each volume) joins this
  item.
- [x] **2.6 (PROC-1, PROC-6, PROC-7)** Descendant lifetime binding; split `WindowsJobObject`; the non-Windows
  child-process lifetime guard. Status: `e0df641c` (the `Nickelony.Toolkit.Subprocess.Windows` package),
  `95dc9a77` (the descendants end with the run), `a5aa9b91` (the POSIX watchdog guard; its tests need a Linux or
  macOS run).
- [ ] **2.7 (ATOMIC-1)** The staged file takes the destination's mode. Status: ATOMIC-1 is done (`f7d516ca`;
  its Unix tests need a Linux or macOS run); WS-2 and WS-67 moved to the backlog (D20).
- [ ] **2.8 (WS-60)** Run the file-link tests of the store and the atomic writer. Status: waits for a run that
  may create links; this machine refuses one without administrator rights, so the first CI run decides it, as
  for 0.3.
- [x] **2.9 (CLIENT-37, CLIENT-48, CLIENT-52)** `TimeProvider` for the request timeout; the server's own
  trace; the recent wire traffic for a hang report. Status: `f2146d6fb` (CLIENT-37), `6e2f29f55` and
  `95991b6dd` (CLIENT-48; no real server sent a trace in a headless run), `6f4bf1cd5` (CLIENT-52).
- [x] **2.10 (ROSLYN-2)** Check the line breaks Roslyn counts. Status: confirmed against a real Roslyn server
  (`d62ca4de5`); the fix runs in the Lsp lane. `757d1b244` (a profile names the line breaks its server counts;
  the real-server test passes).
- [x] **2.11 (EDITOR-28, KEYS-34)** Wide rendered Markdown content; forget the consumed press when focus
  moves. Status: `0a34b3d2` (opt-in horizontal scroll) and `088da53c`.
- [ ] **2.14 (ATOMIC-2, PROC-9)** Stage under the destination's access control on Windows; confirm the child
  guard on Linux and macOS (triage of 2026-11-13). The Linux and macOS half needs a CI run after the owner's
  push, recorded in a `Status:` line as in 2.5.
  Status: the Windows half is done (ATOMIC-2: the staged file is created with the access control list of the
  destination, and a Windows test reads it before the publish). PROC-9 stays open in `BACKLOG.md`: the Linux and
  macOS legs of a CI run after the push must pass the `PosixChildProcessGuardTests`, and a drive on each system
  must show what the entry lists.
- [x] **2.12** Phase gate and Opus review. Status: two Opus reviews at `7c6100698` (the language-server
  lifecycle: a retried recovery dispatch that overwrote a newer reconciliation; processes, files and the
  store: a staged file and a Windows backup file left beside a destination under contention, the cause of the
  concurrent-save flake), every finding fixed, filed or disproved: `31d44f61f..543f05a7c` (the recovery, every
  server result converted under a Unicode line-terminator profile, the restart limit, the missing-root retry
  wired in the provider, the client's clock) and `6aa0af2c3..6bba06097` (no staged or backup file left in
  10,000 contended rounds, the Markdown width, the POSIX watchdog's start time and signals, the job handle);
  filed CLIENT-54, ATOMIC-2 and PROC-9; gate m38 green (22,162 passed).

### Phase 3 - Every LSP feature a host expects

Each feature runs from Protocol through Client, Provider, Provider.Abstractions and a controller, with a
binding surface and a sample.

- [x] **3.1 (CLIENT-1)** Show document, telemetry and dynamic registration, with server-registered file
  watchers and per-source pull diagnostics. Status: show document and telemetry landed (`b8fba104d`); dynamic
  registration and server-registered watchers are open. Completed by `a37c4bd94` (dynamic registration,
  registered watchers, pull sources) and `324098517` (watching beyond the profile).
- [x] **3.2 (CLIENT-2, CLIENT-3)** Workspace folder mutation; per-resource configuration. Status: CLIENT-3
  landed (`18515b4ad`); CLIENT-2 is open. CLIENT-2 landed (`e44501007`).
- [x] **3.3 (CLIENT-47, CLIENT-18)** File operations; `willSave` and `willSaveWaitUntil`. Status: `495ca01d6`
  (CLIENT-18) and `a90b06c47` (CLIENT-47).
- [x] **3.4 (CLIENT-25)** Semantic-token deltas and ranges, with the visible range first. Status: `6d4629061`
  (the colorizer carry is 4.1).
- [x] **3.5 (INTEL-43)** Go to type definition, declaration and implementation. Status: `c788322fe`.
- [x] **3.6 (INTEL-44)** Range and on-type formatting. Status: `76913ad00`.
- [x] **3.7 (INTEL-45)** Document highlights. Status: `b96bc6a0f`.
- [x] **3.8 (INTEL-47, INTEL-48)** Expand and shrink selection; document links. Status: `8fa05c7d4` (INTEL-47)
  and `158516601` (INTEL-48; LuaLS offers neither, so the sample has its own providers).
- [x] **3.9 (INTEL-49)** Inlay hints. Status: `9496b467f`.
- [x] **3.10 (INTEL-50)** Code lens. Status: `44692ca91`.
- [x] **3.11 (INTEL-51)** Call and type hierarchy. Status: `b0029010c` (the sample demonstrates call
  hierarchy; type hierarchy is covered by tests).
- [x] **3.12 (INTEL-52, D7)** Document colors, linked editing ranges and inline values. Status: `c87d2e04e`
  (document colors: swatches and color presentations), `41a9177ae` (linked editing ranges), `c03b25dcd`
  (inline values of a stopped debugger), merge fixes `d8bb8b7d0` and `3de568dce` (distinct log event ids).
- [x] **3.13 (INTEL-31)** Inline completions. Status: `948502130`.
- [x] **3.14 (PROVIDER-19, PROVIDER-38, PROVIDER-58)** Diagnostics for never-opened documents; a
  document-scoped custom-request route; the declarative configuration-file rule. Status: `874dc7211` (profile
  configuration file names), `334de7e56` (PROVIDER-58, a request only the server defines, about a document),
  `4d58fd024` (PROVIDER-19, published diagnostics of documents the host has not opened, and the sample
  problems tab), `48af3371f` (PROVIDER-38, workspace/diagnostic).
- [x] **3.15 (PROVIDER-37, ROSLYN-1, CORE-10)** One Roslyn provider for C# and Visual Basic; the client-side
  code-action commands; the LSP and Roslyn conversion helpers. Status: `6f42c9ad7` (PROVIDER-37, one Roslyn
  provider for C# and Visual Basic), `fb0799a8c` (ROSLYN-1, nested and fix-all code actions as submenus),
  `8e2fce0de` (CORE-10, the conversion helpers and the new package `Nickelony.CodeKit.Text.Roslyn`), merge
  fixes `db4cb0341`, `0b2d16663` and `71899ac76`.
- [x] **3.16 (LUA-1)** Workspace-edit resource operations. Status: `ad632ea3b` (opt-in
  `ApplyResourceOperations`; `WorkspaceEditApplier` runs create, rename and delete in order with the text
  edits, the store following renames), `2b34c43d8` and `0071dabd1` (the Lua profile names `.luarc.json` and
  `.luarc.jsonc` as configuration files), merge fix `2bbf0613b`, `RoslynGuide` follow-up `f5f10c586`.
- [x] **3.17 (CLIENT-12)** The host-flavored knobs as options. Status: `af9a0712b` (`FileWatcherOptions`,
  `WorkspaceFolderName`, `InitialDocumentVersion`).
- [x] **3.19** The provider half of the semantic-token carry of 4.1: stamp each semantic-token set with the
  host version of its text instead of the provider's own sequence, store a set that arrives after newer edits
  instead of refusing it, and pass the editor's change tracker for a language server source in both samples.
  Status: `3c2a5ab76` (each set states one more than the host version of its text; a set of an earlier
  numbered text is stored; `SemanticTokensControllerOptions.ChangesVersionOf` maps the host version to the
  change tracker; the version members widen to `long`) and `2171cd677` (both samples carry the sets of LuaLS
  and Roslyn; driven against LuaLS).
- [x] **3.18** Phase gate and Opus review. Status: three Opus reviews at `ade084648` (the Provider; the
  Client, Protocol, Roslyn, Lua and `Text.Roslyn`; the language-feature controllers and bindings: 2 High, 11
  Medium in all), every finding fixed, filed or disproved: `81c9db30b..8a12ca8d4` (the workspace
  diagnostics pull loop and result ids, a restarted server, file-operation notifications),
  `afcf6a762..fa8bf9df2` (the hang report, the JSON depth of deep answers, tolerant list readers, merged
  registrations, `RequestPrepareRenameAsync`) and `943850653..5f15f1942` (the range request once per text and
  scroll, requests kept through a redraw, the hooks as sealed classes with a guard, the inline completion past
  the caret); filed PROVIDER-71 to PROVIDER-73 and CLIENT-53; gate m27 green (21,529 passed).
- [x] **3.20 new** The command of a completion item (Passenger comparison of 2026-11-12). `CompletionItem` and
  the protocol payload carry the item's `command`, the controller runs it after the commit through the host's
  command path, and the Roslyn profile runs `roslyn.client.completionComplexEdit` (the edit and the caret it
  names), so an override's body or the `async` an `await` needs inserts in full. A real Roslyn server confirms
  the shape before the change, and the test replays its answer. Runs after the phase gate, so the 9.1 health
  check reviews it. Status: `c61055450` (confirmed against the Roslyn server of the C# extension 2.160.4: the
  resolved item carries `roslyn.client.completionComplexEdit`, the profile edit replaces the listed one, and a
  commit by Enter or Tab waits for the resolve).
- [x] **3.21 new** Messages outside the standard set, and a TCP transport (Passenger comparison of 2026-11-12,
  decision D14). `LanguageServerClientHooks` gains a handler for a server request or notification by method
  name, with the raw parameters and the host's answer, so a host can serve the extension messages of Razor,
  ESLint, TypeScript or Godot servers; an unhandled request gets method-not-found. A TCP transport beside
  stdio starts a server on a port or attaches to one that listens (Passenger
  `src/Passenger.Lsp/ServerStart.cs`). Done when a fake server's custom request reaches the hook and its
  answer reaches the server, and a TCP server passes the transport tests stdio passes. Status: `3e13053f2`.
- [x] **3.22 new** Restart a stopped server on request (Passenger comparison of 2026-11-12, decision D14): a
  provider member resets the restart budget of PROVIDER-63 and starts the server again after
  `RestartLimitReached`, so a host offers a restart without recreating the provider (Passenger
  `ServerRestarts.Forget`). Done when a test exhausts the budget, calls it, and the provider serves requests
  again. Status: `e3004d798`; its restart test waits for its own open through `WaitForBackgroundTasksAsync`
  (`5fe39d52a`), and an open caught behind a restart stays mirrored on the new session.
- [x] **3.23 new** Roslyn auto-insert and the extension recipe (Passenger comparison of 2026-11-12, decision
  D14). A typed `textDocument/_vs_onAutoInsert` runs after a typed character the server lists, so `///` above
  a member writes the documentation skeleton (Passenger `RoslynSession.AutoInsertAsync`); the Roslyn guide
  shows how a host loads a Roslyn extension assembly through `Launch.ServerArguments` and talks to it with
  `SendDocumentRequestAsync`. Done when typing `///` in the Roslyn sample writes the skeleton, confirmed
  against a real server. Status: `e424f5193` (confirmed against the Roslyn server of the C# extension 2.160.4;
  the skeleton is written without its tab stops, which ROSLYN-34 tracks).
- [x] **3.24 new** Several servers on one document (Passenger comparison of 2026-11-12, decision D14): a
  composite provider that routes each feature to the servers that offer it and merges the answers where the
  protocol allows (completion, diagnostics, code actions, symbols, hover), designed first in the provider
  guide, and settling before 1.0 whether the one-provider shape of the controllers holds (read Passenger
  `src/Passenger.Lsp/RazorHtml.cs` and `src/Passenger.App/Web/Eslint.cs`). Done when a document served by two
  fake servers shows both servers' diagnostics and completions, and a server that leaves a feature unanswered
  hides nothing of the other's. Status: `c34c3562d` (`CompositeLanguageServerFeatureProvider` over ordered
  members, with lists joined, first answers taken and resolve sent back to the offering member; the
  one-provider shape of the controllers holds, because the composite is the provider contract; the sibling
  feature contracts stay one member per controller; a later route by region is an added option, stated in the
  provider guide).
- [x] **3.25 new** Nested snippet placeholders and mirrors (Passenger comparison of 2026-11-12, decision D14):
  a snippet session of our own (anchored ranges, nested and touching tab stops, mirrors, multi-line defaults)
  replaces the plain-text fallback in each binding (Passenger `src/Passenger.Editor/Snippet.cs`,
  `CodeEditor.Snippets.cs`). Done when every case the editor language-features guide lists under "The commit
  is plain text when" expands with its tab stops. Runs after 6.21, because it edits the shared completion
  source. Status: `00d8348ec` and `9e7b909be` (an engine-free `SnippetSession` that keeps every stop on its
  text, and one shared session per binding over `CodeEditor`; both samples driven live with the nested `class`
  snippet; a choice placeholder inserts its first choice, and its list is EDITOR-207).
- [x] **3.26 new** Diagnostic detail (feature scout of 2026-11-13, decision D17): the CodeKit `Diagnostic`
  carries the tags (`Unnecessary`, `Deprecated`), the related information and the code-description link that
  `DiagnosticPayload` already parses; the client advertises `tagSupport`, `relatedInformation` and
  `codeDescriptionSupport`; the bindings fade an unnecessary range and strike a deprecated one through theme
  keys, the hover lists the related locations and links the code, and `ProblemEntry` carries both. It changes
  the public `Diagnostic` shape, so it lands before 1.0. Done when an unused `using` fades and an obsolete
  call is struck through in both samples, confirmed against a real Roslyn server, and a related location in
  the hover navigates. Status: `78784ea9d` and `9d7ff4e45`; the real-Roslyn test tags an unused using and an
  obsolete call and links the code.
- [x] **3.27 new** Change annotations (feature scout of 2026-11-13, decision D17): `WorkspaceEdit` of
  `Nickelony.CodeKit.LanguageFeatures` keeps the change annotations of an LSP edit (label, description,
  `needsConfirmation`) on each edit, and an edit that needs confirmation applies only after a hook of the
  applier in `Nickelony.CodeKit.Documents.Views` accepts it; the client advertises `changeAnnotationSupport`
  only when the host supplies that hook. The preview view is EDITOR-209 after 1.0. Done when a test refuses an
  annotated edit through the hook and nothing changes, an accepted one applies whole, and a host without the
  hook advertises no support. Status: `1ed6b9b94`; the provider cannot see the applier hook, so
  `LanguageServerFeatureProviderOptions.ConfirmAnnotatedEdits` advertises `changeAnnotationSupport`, and the
  guides tell the host to set it with the hook.

### Phase 4 - The editing experience

- [x] **4.1 (EDITOR-19)** Carry semantic tokens through edits and redraw only what changed (the carry half).
  Status: `ff96ac263` (the redraw, multi-line tokens and paint-time styles) and `5387d6a7c` (the carry and the
  range request). The carry runs when the host gives the controller the `ChangeTracker` of its text and states one
  more than its `Version` for each text. The provider half is 3.19.
- [x] **4.2 (EDITOR-147)** Keep the TextMate colors of an edited line until the new pass lands. Status: closed
  without a change, as the entry allows (`14ce88e65`): a probe in the paint path of the WPF sample saw
  no invalid line painted while typing, on Enter, or on opening a block comment, also under a heavy CPU load.
- [x] **4.3 new** Bracket-pair colors and the matching-bracket highlight. Status: `6b48de7e7`.
- [x] **4.4 new** Indent guides, with the active scope's guide marked. Status: `d2b55bdd9` (the renderer existed;
  this adds the active scope's guide).
- [x] **4.5 new** Breadcrumbs: the symbol path of the caret from the document symbols, with a pick per
  segment. Status: `9bd25143a` (the sample Markdown outline answers whole sections; the in-process Lua outline
  keeps declaration-line ranges, so its path shows only on the declaration line, while a Lua server answers whole
  symbols).
- [x] **4.6 new** Sticky scroll: the headers of the scopes the viewport is inside, from folding ranges or
  symbols. Status: `ad0839e3f` (from the document symbols, off until a host creates the controller, on in both
  samples; folding ranges are not a source).
- [x] **4.7 (CORE-33)** Carry a late edit through the typing since its request. Status: `223e39e15` (the tracker is named
  `ChangeTracker`, the opt-in is `FormattingService`; the code-action menu keeps its `Stale` outcome, because a mapped
  action can still be stale in meaning).
- [x] **4.8 (CORE-34)** Duplicate, move, join and delete lines. Status: `915f48d87`.
- [x] **4.9 (EDITOR-9, EDITOR-5)** The comment feature set; the language context for auto-closing. Status:
  `198a9d300` (EDITOR-9) and `fd7d02e57` (EDITOR-5; the `onEnterRules` half is the comment continuation of EDITOR-9).
- [x] **4.10 (INTEL-13, INTEL-21)** Snippet variables and transforms; fuzzy completion scoring. Status:
  `7a1255f2c` (one commit for both ids: the two share the guide section, the baseline and the vocabulary list).
- [x] **4.11 (INTEL-19, INTEL-20, INTEL-23, INTEL-29, INTEL-39, INTEL-40)** The completion refinements. Status:
  `c33334971` (one commit for the six ids: they share the guide section, the baselines and the guard lists; the
  snapshot request takes its context through an init-only property, because two overloads with optional parameters
  break the baseline rule RS0026).
- [x] **4.12 (INTEL-30, INTEL-32, INTEL-33, INTEL-35)** Project diagnostics completion; symbol modes; symbol
  tags; symbols while a server loads. Status: INTEL-30 landed as `d24ad7d14`; INTEL-32, INTEL-33 and INTEL-35
  are open (each spans the client, the provider, the quick pick and a live drive of each sample head).
  Completed by `054a515d5` (INTEL-33), `79a4fb069` (INTEL-35), `0768cd700` and `0f5e65ec8` (INTEL-32).
- [x] **4.13 (EDITOR-24, EDITOR-139)** The code-action menu refreshed in place; a hover popup the pointer can
  enter. Status: `76157356b` (EDITOR-24) and `a737cf2d5` (EDITOR-139; a drive of both sample heads showed the popup
  closing when the pointer left the hovered range, so the popup holds a short grace for a crossing pointer).
- [x] **4.14 (EDITOR-129, EDITOR-130)** The completion scope tracker; the semantic-tokens controller factory.
  Status: `402f71521` (EDITOR-129) and `c7cb9f940` (EDITOR-130; the sample drive showed the colored function
  names in each sample head).
- [x] **4.15 (EDITOR-131, EDITOR-132, CORE-12)** The column-preserving indentation caret; a chosen line
  terminator; `IdentifierSpanMode.Nearest`. Status: `ca9e6db9e` (EDITOR-131), `18b1ebabb` (EDITOR-132), `e7d286cb1`
  (CORE-12, as a `Nearest` member of the enum).
- [x] **4.16 (EDITOR-62, EDITOR-143, EDITOR-13)** Underline geometry options; the unsaved-changes tracker over
  a snapshot; asynchronous bookmark persistence. Status: `dc28e7502` (EDITOR-62), `c36395d2d` (EDITOR-143, as a
  follow of the saved text of a document view, which `DocumentTextViewBase` reports from its snapshots) and
  `a86c5802c` (EDITOR-13; the sample keeps its synchronous save, because a rename with a save in flight
  would store under the old name).
- [x] **4.17 (CORE-35, CORE-24)** The `.editorconfig` reader; a dedicated-thread dispatcher. Status: `792a84339` (CORE-35, in
  `Nickelony.Toolkit.TextFiles`, so an application with no editor takes it) and `bc4a3df05` (CORE-24).
- [x] **4.18** Phase gate and Opus review. Status: two Opus reviews at `7eae4c3bd` (the editing core: a
  process crash when the dedicated-thread dispatcher was disposed under an await, and a malformed
  `.editorconfig` glob that threw; completion and the editing features: a streamed answer that moved the
  active row of the quick pick), every finding fixed, filed or disproved: `6c518bf56..e73e7b6fc` (the
  dispatcher, the glob, paste under the chosen line terminator, the comment star, three per-keystroke
  full-document costs measured before and after) and `8debc4c9d..3f43f9395` (the quick pick row, snippet
  transforms, fuzzy ranking and selection, sticky scroll over the caret and after a zoom, stale breadcrumb
  picks); filed EDITOR-163 and INTEL-54; gate m31 green (21,980 passed).
- [x] **4.19 new** Indentation conversion that keeps literal lines (Passenger comparison of 2026-11-12):
  converting a file between tabs and spaces rewrites the leading whitespace inside a multi-line string, which
  changes its content. `IndentationPlanner` gains an overload that takes the lines to keep (an optional
  parameter would break callers), the language layer supplies the lines of multi-line strings and other
  literal blocks where it knows them, and a conversion that would touch a block whose meaning depends on its
  indentation is refused with a reason. Done when a conversion of a file with a multi-line string leaves the
  string unchanged in each binding. Status: `4c3f9ae5b` (the TextMate session names the lines inside strings
  once it has read the whole document; a host adds its own).
- [x] **4.20 new** `LineEditKind` states that its set can grow, so a line command added after 1.0 (start a new
  line above or below, sort) is additive under the growth routes of the architecture guide. Done when its
  remarks say so and a host `switch` example in the guide keeps a default branch. Status: `60ed31bca`.
- [x] **4.21 new** One save pass (Passenger comparison of 2026-11-12, decision D14): before a save, one
  planned edit applies `insert_final_newline`, trims trailing whitespace except on a line that holds a caret,
  and converts line endings, each from the `.editorconfig` settings or the host's options (Passenger
  `TextEditing.Saving`). Done when a save of a file with trailing spaces, no final newline and mixed endings
  gives the configured result and leaves the caret's line alone. Status: `154e496af` (`SavePassPlanner` in
  `Nickelony.CodeKit.Editor.Formatting`; the host maps `.editorconfig` values onto the options).
- [x] **4.22 new** Editing comforts (Passenger comparison of 2026-11-12, decision D14): paste re-indents a
  pasted block to the caret's indentation (Passenger `Indentation.Reindent`); toggle case, cut to line end,
  jump to the matching brace, and start a new line above or below the caret (members of `LineEditKind` after
  4.20); and Ctrl+Wheel zoom of the editor font with an accumulator for trackpad steps. Each is a command in
  the samples with a binding test in each engine. Status: `5e812ce8f`; the matching-bracket jump is an editor
  extension, because a plan with no edit cannot move the caret.
- [x] **4.25 new (CORE-36)** Find that never freezes the editor (Passenger comparison of 2026-11-12, decision
  D14): a regular expression that runs past a short budget continues off the UI thread under a cap, Replace
  All refuses a result past a size bound with a reason, and a CRLF line break matches as one unit (Passenger
  `src/Passenger.Text/TextSearch.cs`). Status: `83753e945` (`MatchBudget` 250 ms, `MatchTimeout` 5 s,
  `FindFailureKind.ResultTooLarge`).
- [x] **4.29 new** Language configuration (feature scout of 2026-11-13, decision D17): a reader of the
  `language-configuration.json` format of Visual Studio Code (comments, brackets, auto-closing and surrounding
  pairs, folding markers, indentation and on-enter rules, word pattern) that feeds the comment syntax,
  auto-closing, indentation policy and folding the editor has, and a language registry that maps file
  extensions and names to a grammar and a configuration, so a host adds a language without code. Done when the
  sample's Lua is served from a grammar and a configuration file alone in each sample head. Status:
  `6568eab82` (namespace `Nickelony.CodeKit.Editor.Languages`, `TextMateGrammarReader`; the sample serves Lua
  from a folder of files) and the layout `eaf1ac4ab`.
- [x] **4.30 new** Providers that need no server (feature scout of 2026-11-13, decision D17): word completion
  from the document and the open files, folding by indentation and by bracket pairs, an outline from host
  regular expressions, and occurrence highlighting of the word at the caret, over the existing provider
  interfaces; the sample's own in-process providers move onto them where they match. Done when a document with
  no server shows each of them in both samples. Status: `9296ceffe` (the providers live in
  `Nickelony.CodeKit.LanguageFeatures.Controllers`; the sample takes the server or these, never both).
- [x] **4.31 (EDITOR-213, INTEL-54)** Quick fixes in the diagnostic hover (owner decision of 2026-11-13): the
  hover of a diagnostic offers a "Quick Fix..." row that asks for the code actions of that diagnostic's range
  with the diagnostic in the request, not the caret's, and opens the code-action menu at the hover; the row
  comes through a hook of the hover presenter, because the host builds the popup content. Runs after 6.17 and
  3.26, which rewrite the hover. Done when hovering a fixable diagnostic away from the caret in both samples
  lists its fixes and applying one changes the text, and a diagnostic without fixes shows no row; the open
  code-action menu refreshes in place when its actions change (INTEL-54). Status: `062f3be30` (INTEL-54) and
  `385d6632a` (EDITOR-213), driven in each sample head with real Roslyn.

### Phase 5 - The IDE surfaces around the editor

- [x] **5.1 (EDITOR-135)** The find controller and the find bar. Status: `3389d58cd` (`FindController` in
  `Nickelony.CodeKit.Editor`; a `FindBar` and a `FindMatchRenderer` in each binding over one shared body; the
  samples show the bar in place of the find window, and a drive of each sample head showed the highlights, the
  counter, replace and the selection scope).
- [x] **5.2 (WS-50)** Find in files. Status: `04ed77a65` (`Nickelony.Toolkit.FileSearch`, a new leaf over
  `FileEnumeration` and `TextFiles`: `FileSearchOperations.SearchAsync` streams the matches with progress, a
  cap and cancellation, and `PlanReplacement` plans the edits; the samples list the matches grouped by file
  and replace through the document store, and a drive of each sample head showed the grouped list, a click
  opening the file at the match, and the confirmed replacement in two open tabs; the file no tab shows is
  covered by a test).
- [x] **5.3 (EDITOR-133, EDITOR-134)** The overview ruler and the minimap. Status: `e2b2c41e4`
  (`OverviewRuler` in each binding over one shared body, `OverviewRulerOperations` and `MinimapSurface` in
  `Nickelony.CodeKit.Editor`, and `TextMateHighlightingSession` as the color source of the minimap; the
  samples show both, and a drive of each sample head showed the marks by lane, the colored minimap, a click on
  the strip scrolling the editor and a drag on the minimap).
- [x] **5.4 (V2-6, D8)** The diff and merge package, with an intra-line word diff. Status:
  `24f305cfe..6a2839708` (the `Nickelony.Toolkit.TextDiff` leaf with a time-bounded line diff, word diff, hunk
  edits and a three-way merge; the diff and merge panels in each binding; compare and merge in the samples).
  The side editors of the merge view do not scroll together yet.
- [x] **5.5 (WS-56, WS-24)** An editor-backed document view in each binding; per-view dispatch affinity.
  Status: WS-56 is done in `203d13fe5` (`EditorDocumentView` in the new `Nickelony.CodeKit.Documents.Views.Wpf` and
  `.Avalonia` adapter packages, because an editor binding must not reference the document store; the samples use
  them). WS-24 is done in `3d3264caa` (a view that implements `IDocumentDispatcherView`, as `DocumentTextViewBase`
  does, gets each call and each read of its state as one action on its own dispatcher, awaited as a call that
  completes later, while the coordinator's state stays on its dispatcher; ten tests put two views on two
  dispatchers and race into each window, and nine fail without the routing).
- [x] **5.6 (WS-49, WS-66)** Commit the unattached documents an apply changed; connect a file-change batch to
  the reload coordinator. Status: `2094171da` (`WorkspaceEditApplierOptions.CommitsUnattachedDocuments` with
  `CommittedDocuments` and `FailedCommits` on the result; `FileReloadCoordinatorExtensions` in `Nickelony.CodeKit.Documents`,
  which now references `Toolkit.FileWatching`; the sample uses both).
- [x] **5.7 (WS-51, WS-52, WS-53, WS-54)** Quick open honors `.gitignore`, takes a host's editor history and a
  logger, and runs over `IDocumentFileSystem`. Status: `48656d5d9` (the `.gitignore` reader and the file seam
  live in `Toolkit.FileEnumeration`).
- [x] **5.8 (CORE-26, CORE-27, CORE-28, CORE-29, CORE-31)** Quick pick: open to the side, a host matcher, an
  order comparer, the text and runs of a row, a refresh from any thread. Status: `d5ebb7fe7`.
- [x] **5.9 (EDITOR-58, EDITOR-67, EDITOR-33, EDITOR-97, EDITOR-144)** The Markdown viewer's link affordances,
  theme geometry, keyboard access, tab order and image placeholder. Status: `8124b1841` (the options
  `UnderlineLinks`, `HandCursorOverLinks`, `FocusableLinks`, `CodeBlockFocus` for keyboard access and tab order, and
  `ImagePlaceholderText`; eight geometry members of the theme; the defaults keep today's rendering, so no sample
  window changes).
- [x] **5.10 (EDITOR-145)** Show what the libraries log in the sample. Status: `81d84edd8` (`SampleOutputLogger` wraps the
  logger of the workbench, so a warning or an error reaches the Output tab from any thread; a window test finds it
  there, and a rejected server request is simulated by a logged warning because no server fault was driven live).
- [x] **5.11** Phase gate and Opus review. Status: two Opus reviews at `129421934` (find, find in files, the
  ruler and the minimap, the diff and merge package: 3 High, the find bar `^` and `$`, `$` on a CRLF line in
  find in files, and stage or revert joining lines under a whitespace mode; document views, quick open, the
  quick pick and Markdown links: 1 High, a window whose thread ended broke its document and the stop), every
  finding fixed, filed or disproved: `b25f2d4c7..ffc5bc0f2` (one anchor rule for both regex builders, the
  comparison key keeps the line end, `FileSearchOperations.StartSearch` streams its files, the ruler caches
  its marks) and `44e38299b..59669c64b` (a dead view dispatcher fails that view only, a partial apply commits
  nothing, the fifteen Low findings); filed CORE-36; gate m33 green but for a concurrent-save test that passes
  alone, which the phase 2 review takes.
- [x] **5.12 new** Navigation history (owner decision of 2026-11-12: high priority, because tomb-gate4 needs
  it and its own version was lost in a refactor). An engine-free history in `Nickelony.CodeKit.Editor` keyed
  by `DocumentUri` under the identity policy: back and forward, a last-edit-location list, a bounded size,
  places anchored to the text so an edit above a place moves it, a merge rule by line distance so caret moves
  near the last place replace it, explicit recording of a jump (definition, references, a search result, a
  diagnostic) beside caret observation, untitled documents recorded, a rename or move retargeting its places
  and a deleted document dropping them without losing the rest of the stack, and an event that tells a command
  surface when back or forward becomes available. The design reads tomb-gate4's removed
  `EditorNavigationHistoryService` (`2385ab6c0`) for its traps and Passenger's `NavigationHistory.cs` for its
  anchor and merge rules, and the samples bind it to the back and forward commands and the mouse side buttons.
  Starts after the document identity fixes of 1.16 are merged. Status: `44e9f8a6b` to `3b6437755` (an
  engine-free `NavigationHistory` with `NavigationStep`, whose history changes only when a step completes;
  `NavigationHistoryObserver` in each binding; places follow the text, 50 per list, one place within 10 lines,
  rename and delete retarget or drop, untitled documents included; the samples bind Alt+Left, Alt+Right, the
  last edit location and the mouse side buttons, driven live in every engine; EDITOR-206 wires the navigation
  extensions once 6.21 lands).
- [x] **5.13 new** A tab and editor-group model (Passenger comparison of 2026-11-12, decision D14):
  engine-free, over the view coordinator: pinned tabs kept left and spared by close-others, a tab MRU, split
  right and down, one document in several groups, and the close rules; the samples move onto it (Passenger
  `src/Passenger.App/Editors/EditorGroup.cs`). Status: `cd215b55f`, `ed8fd0ebd` and `7835d1d2b`
  (`EditorLayout`, `EditorGroup`, `EditorSplit`, `EditorTab` and `EditorTabCloser` in
  `Nickelony.CodeKit.Documents.Views.Tabs`; preview tabs from an explorer click or a jump; both samples on the
  model and driven live; quick open opens permanent tabs, as Visual Studio Code does by default).
- [x] **5.14 new** Problems and output (Passenger comparison of 2026-11-12, decision D14): a problems model
  that groups by source, project and file with counts, keeps its rows on their text through edits and filters
  them (Passenger `ProblemsModel.cs`), and an output-link scanner that turns `file(line,col)`, stack frames,
  URLs and paths in output text into navigation targets (Passenger `ConsoleLinks.cs`). Status: `9e2959fb1`
  (`ProblemTracker` and `OutputLinkScanner` in `Nickelony.CodeKit.Editor`; the WPF sample driven live with
  real input, the Avalonia sample by headless pointer tests).
- [x] **5.16 new** Explorer filter and file nesting (Passenger comparison of 2026-11-12, decision D14): a
  filter that matches the whole folder from a file index, not only loaded rows, and file nesting by name rules
  (`Counter.razor` over `Counter.razor.cs`) whose dependents follow a rename (Passenger `ExplorerFilter.cs`,
  `FileNesting.cs`). Status: `78fc986e5` and `70652fbac` (`FileNestingPolicy` in the rule syntax of Visual
  Studio Code, a rename that carries the nested files with undo; `ITreeListFilterSource` over a file-name
  index built on the first search; both samples driven live; a move, copy or delete acts on the selected rows
  only).
- [x] **5.17 new** Cross-file undo (Passenger comparison of 2026-11-12, decision D14): one undo takes back a
  workspace edit across files, renames, moves and created files included, only while every file is as the edit
  left it, through `CommandRunnerOptions.UndoScopeFactory` (Passenger
  `src/Passenger.App/Editors/CommandHistory.cs`). Status: `1e5b49756`.
- [x] **5.18 new** Autosave and draft recovery (Passenger comparison of 2026-11-12, decision D14): an autosave
  policy (focus loss, idle, before close) and drafts of unsaved documents written so a crash loses no typing
  and the next start offers them back (Passenger `MainWindow.Autosave.cs`). Status: `3308e6d0c`.
- [x] **5.19 new** Binary files (Passenger comparison of 2026-11-12, decision D14): the document store opens a
  file whose first 8,000 bytes hold a NUL as read-only bytes or refuses it with a failure code a host shows,
  instead of decoding it as text (Passenger `src/Passenger.Text/FileText.cs`). Status: `2c8e4f387`.
- [x] **5.20 new** Problem matchers and tasks (feature scout of 2026-11-13, decision D17): a matcher that
  turns the output of a tool into problems (a pattern for severity, file, line, column, code and message,
  multi-line patterns, and the start and end markers of a background task), and task definitions with
  variables such as `${file}` and `${workspaceFolder}` run through `Subprocess`, with the problems reaching
  `ProblemTracker` through a bridge that keeps the Toolkit part free of CodeKit. Done when the sample runs a
  compiler-like tool whose output becomes grouped problems that navigate, and a background task's problems are
  replaced on each run. Status: `d97462621`, `8ce966a08`, `03c488b53` and `9e91997d3`; the live drive used UI
  Automation on its own sample window, not the agent bridge.

### Phase 6 - The application toolkit

- [x] **6.1 (SET-1)** The JSON settings store with a rejected-file rule. Status: `c914a5cd` (the `Settings`,
  `Settings.KeyBindings` and `Settings.QuickPick` packages).
- [x] **6.2 (MENU-1)** The command surface for menus and toolbars. Status: `bb5e53c39` (the `Commands.Surface`
  packages; the sample menus come from the catalog).
- [x] **6.3 (OPS-1, INST-1)** Progress of the operations a host runs; the single-instance guard. Status:
  `19ebe4de` (`Nickelony.Toolkit.Operations`), `c6016e2b` (`SingleInstance` over the `UserPipes` package).
- [x] **6.4 (MSGBOX-1)** Bring the message box libraries into Toolkit. Status: `f78aa3da0` (the `MessageBox`
  packages; the samples ask through `MessageBoxWindow`). The port dropped most of the customization; a parity
  pass (every setting of both originals in one options record with an app-wide default) runs, so the item is
  open again. Full port: `5235a2320` and its tests and docs (every setting of both originals, with a parity
  table), `2fde21f61` (a blocking WPF `Show`), `2b1a2cd55` (the sample manifest), `7e69247c7` (`OwnerHandle`).
- [x] **6.5 (SHELL-1, SHELL-2)** File association and executable icons, on every platform. Status: `2e1538384`
  (the `FileAssociation` and `ExecutableIcons` packages; deprecating the old NuGet packages is the owner's).
- [x] **6.6 (GLOB-1, LOC-1)** The shared glob filter and file walk; the localization package that reports its
  own defects. Status: `6c8659ea` (the `Nickelony.Toolkit.FileEnumeration` package), `8c2ec051` (the
  localization packages).
- [x] **6.7 (KEYS-3, KEYS-4, KEYS-5, KEYS-10, KEYS-12, KEYS-22, KEYS-25, KEYS-30, KEYS-31, KEYS-33)** The key
  binding comforts: reload, helpers, WPF capture, conflict data, aliases, localized text, pending context,
  no-op suppression, `TryCreate`, display-text parsing. Status: `3a8fc0aa` (KEYS-3, KEYS-4, KEYS-10, KEYS-25,
  KEYS-30, KEYS-31) and `2629d27f` (KEYS-5); `a2b30af0f` (KEYS-12, KEYS-33), `7fe575b55` (KEYS-22),
  `02435ead1` (the service members).
- [x] **6.8 (PROC-2, PROC-5, PROC-8)** Streamed output; per-run grace; standard input of a run. Status:
  `d5498e7a`; its stdin and streaming tests on Linux and macOS need a CI run.
- [x] **6.10 new (owner, 2026-11-12)** WPF spacing panels from Tomb Editor's DarkUI.WPF (`SpacedGrid`,
  `SpacedStack`) as a Toolkit package whose property names match Avalonia's native `RowSpacing`,
  `ColumnSpacing` and `Spacing`; no Avalonia package, since Avalonia spaces its grid and stack natively. An
  Opus review of the DarkUI.WPF implementation comes first. Status: `4177ec193`
  (`Nickelony.Toolkit.SpacedPanels.Wpf`, with Avalonia's string shorthand for the grid definitions).
- [x] **6.11 new (owner, 2026-11-12)** Icons on every platform, at parity with the owner's `IconUtilities`:
  the icon of any file (the shell's lookup on Windows with its four sizes, `NSWorkspace` on macOS, the MIME
  type and icon theme on Linux) as image bytes a host turns into `System.Drawing.Icon`, a WPF or an Avalonia
  image; one call that sets an application's icon the native way (the `.exe` icon group on Windows, an `.icns`
  in the bundle with `CFBundleIconFile` on macOS, one PNG per size in the `hicolor` theme and the `.desktop`
  `Icon=` on Linux); an `.icns` encoder and a PNG encoder beside the `.ico` codec. A parity table against
  `IconUtilities` is the acceptance check. Status: `e60be7b51..29cf66814` (the package is
  `Nickelony.Toolkit.Icons`; pixel parity with `IconUtilities`; every Opus review finding fixed; macOS and
  Linux paths wait for a CI run).
- [x] **6.12 new (owner, 2026-11-12)** The `TreeList` family: `Nickelony.Toolkit.TreeList` (a generic tree and
  list model for any items: expand state, selection, keyboard, inline edit, drag-and-drop plans across trees,
  windows and the OS, undo), `TreeList.Files` (the file source: JetBrains-style `a/b/c.txt` creation, name
  validation, watcher echo, compact folders, a file-system seam that a document store can implement) and
  `TreeList.Wpf` / `.Avalonia` (a virtualized row list, the inline rename box, the drag preview and drop
  indicator). An Opus study of gong-wpf-dragdrop and Avalonia's drag-and-drop comes first; the samples'
  explorer moves onto it, and moving nodes between trees (WadTool) is a tested case. Status:
  `810aef66d..bf5cac80f` (the `TreeList`, `TreeList.Files`, `TreeList.Wpf` and `.Avalonia` packages, the
  explorer and the asset bins on them, every Opus review finding fixed); TREELIST-1 to TREELIST-11 hold what
  is left.
- [x] **6.13 (TREELIST-1, TREELIST-2, TREELIST-3, TREELIST-4, TREELIST-5, TREELIST-9, TREELIST-10)** The tree
  list comforts: clipboard cut, copy and paste of files; type-to-filter; a trash seam for delete; the level of
  a drop below an expanded folder; the rename box kept out of an IME composition; a question before a drag
  moves files; the rows exposed to assistive technology. Status: `a2eaabebe` (TREELIST-3, a trash seam that
  undo restores from), `c017d12c6` (TREELIST-9, a question before a drag moves files), `7a06b1a4e`
  (TREELIST-1, cut, copy and paste over the system clipboard), `b3e1cb80f` (TREELIST-5, IME composition),
  `577d4ae06` (TREELIST-4, the level of a drop, and a policy answer that comes later), `fc909a1b2`
  (TREELIST-2, type-to-filter), `fef3485c7` (TREELIST-10, tree and tree-item automation peers; the nesting by
  level and the Avalonia focus moved to 6.14).
- [x] **6.14 (TREELIST-6, TREELIST-8)** A drag preview that follows the pointer on every system; the
  document-store participant in the home the architecture guide gives it. Status: `42123658d` (TREELIST-10,
  row peers nested by depth; the Avalonia focused-element half stays open because Avalonia 12.1.3 gives a peer
  no way to be the focused element), `d5e60e1dc` (TREELIST-6, the preview follows the pointer on Windows with
  a fix for a 150% monitor, and has macOS, X11 and native-Wayland paths that TREELIST-7 drives), `c5711c857`
  and `306435100` (TREELIST-8, the package `Nickelony.CodeKit.Documents.Views.TreeList`: a rename or move of
  an open file re-keys its document, and a delete of unsaved text is refused).
- [x] **6.15 new** Lookless controls, the design (owner decision of 2026-11-13: every control that composes a
  look is a lookless templated control with a default theme; a control that paints in a render pass takes its
  brushes and pens from theme resources; a layout panel stays as it is). A design note under `docs/` names the
  template parts, the visual states and pseudo-classes, the resource keys, where each engine's theme files
  live, how the shared source finds its parts, and how a test applies a template; an Opus review settles it
  before 6.16 to 6.19 start, and they run once the review-fix lanes of 4.18, 5.11 and 7.6 are merged. Status:
  `cc2a0ec26` (`docs/LooklessControlsDesign.md`, with WPF and Avalonia spikes behind every engine fact) and
  `aaf1c8dc8` (the Opus review applied: the editor as a hosted engine control, room for drag and drop, content
  that follows a variant switch, a HighContrast variant, `ThemeResourceSource` in the Toolkit leaf
  `Nickelony.Toolkit.Theming.Wpf` and `.Avalonia`, and the message box presentations).
- [x] **6.16 new** Lookless Toolkit controls, the first lookless lane, which starts once the review-fix lanes
  of 4.18, 5.11 and 7.6 are merged: the quick pick (`QuickPickBox`, a row model with one template for each
  kind of row, the opacities as keys), the tree list's row, rename, filter and frame looks
  (`TreeListRowElement` public with an internal constructor), and the message box (`MessageBoxContent`, plus
  `MessageBoxOverlay` and `MessageBoxPresentationMode`, whose members are Automatic, Window and Overlay). Each
  ships a default theme with Light, Dark and HighContrast variants per engine: WPF `Light.xaml`, `Dark.xaml`
  and `Classic.xaml` (every key from `SystemColors` through `x:Static`),
  `ThemeInfo(SourceAssembly, SourceAssembly)` and the empty `Aero2.NormalColor.xaml`, `Aero.NormalColor.xaml`
  and `AeroLite.NormalColor.xaml`; Avalonia a `HighContrast` entry beside `Light` and `Dark`. The overlay
  shows the same content in the owner window's overlay layer (the WPF adorner layer, the Avalonia
  `OverlayLayer`), dims the window behind it with `MessageBoxOverlayBackground`, keeps focus inside the box,
  closes on Escape, reports a dialog to automation and is shown with `ShowAsync` only; Automatic picks Window
  on WPF and on an Avalonia desktop lifetime and Overlay on a lifetime with no windows; the window and the
  overlay share one result path through the content. The lane adds `Nickelony.Toolkit.Theming.Avalonia` (one
  logged warning for each control type whose include is missing, and the `HighContrast` variant; the WPF half
  and `ThemeResourceSource` arrive in 6.17, because a public type ships with a consumer), the key holders, the
  test helpers, the parity guard with its allow-list of engine-only keys and parts, and the vocabulary and
  naming rows; each new project also gets its `ProjectReferenceGuardTests` row, readme catalog entry and
  architecture-guide bullet. The message box keeps its options record for content and behavior and keeps
  `WindowStyleOverrideKey`; its buttons take their style from a button-style key of `MessageBoxContent`, so a
  host styles the message box buttons apart from the rest of its buttons; and the table of the original
  libraries in the message box guide maps every original setting to a key, a property or `ConfigureContent` in
  the same change. The tree list's drop indicator, drag preview and the `TreeListTheme` members they read stay
  as they are until 6.20. Lane rule: no two lanes edit one package's theme files at the same time. Proven in
  the first commits of the lane: the WPF realize path on a session with no desktop, highlight runs in a data
  template, and the tree-list property churn, which stops the lane if a scroll frame grows past its
  `Performance` gate. Done when the lane gate holds: every control of the lane is lookless or reads keys as
  `docs/LooklessControlsDesign.md` says; each engine ships Light, Dark and HighContrast and the parity guard
  passes; the lane's records are deleted, the `PublicAPI.Unshipped.txt` baselines list the removals and
  additions, and no presenter assigns a brush, a pen or a look metric; the realize, default, override and
  template-count tests pass in each engine, a message box test runs in both presentations, and a headless
  single-view Avalonia test shows that Automatic gives the overlay; the `Performance` tests pass; the guides
  that name a deleted record are rewritten and each package readme has its theme section (the include beside
  the install line, the high-contrast rule); the samples show the lane in Light, Dark and HighContrast in each
  engine through the agent bridge, and a live WPF high-contrast switch is checked by hand. Status: every lane
  of the item is merged: `ca213e073`, `bce2940ce` and `2f68460c9` (the theming leaf, the key holders, the
  parity guard, the message box), `fef265e66` to `d015e49cb` and `3636dde14` (the quick pick, with one row
  template per kind in WPF), and `eb8318ba2`, `66f317295` and `61998e8f4` (the tree list); gate m45 green at
  `3636dde14`. Open: the owner's live WPF switch into a Windows high-contrast theme for the message box, the
  quick pick and the tree list. The owner
  switched Windows into Night Sky and back on 2026-11-14 while the samples ran: WPF follows both ways live;
  the fixes `07a28d69b` to `189706259` and `a93dfb461` close what the check
  found (an unfocused selected tree row with no fill, the editor selection, the rename box, the diff tints,
  the Avalonia message box buttons, and the Avalonia sample, which now follows the contrast live); TREELIST-12
  is closed, and THEMING-5 holds the selected editor text that the semantic colors or the Avalonia tint leave
  weak.
- [x] **6.21 new** One editor contract (owner decision of 2026-11-12, scoped to what it cleans up now, not to
  a future engine swap). A contract in `Nickelony.CodeKit.Editor` merges the editor seams that describe one
  editor (`ITextEditTarget`, `IEditorNavigationTarget`, `IEditorContextDocument`, `IChangeNotificationSource`,
  `ITextEditVersionSource`; a seam that also serves a target with no editor stays, and its doc says why), and
  each binding gets one adapter that wraps the engine editor, creates the edit target, snapshot and dispatcher
  adapters, and exposes the engine control. The contract can gain members after 1.0 without a break (an
  abstract class or default interface members, never an interface a host implements bare), so the conversions
  this item leaves can follow in a minor release as added overloads. The controller factories and extension
  methods whose bodies need only the contract take it and move into the engine-free packages, so they compile
  once; a neutral pointer or key event is added only where a converted controller reads one. Control
  constructors and the engine-shaped extension points (renderers, element generators, colorizers, margins,
  completion data, highlighting) stay engine-typed, and their docs say they are bound to the engine. Runs
  after 6.16 is merged and before 6.17 starts, because 6.17 to 6.19 rewrite many of the same types. Done when
  no converted entry point names an engine type, the merged seams and the converted members are in the
  baselines, the moved bodies are compiled once, the shared binding tests reach the converted members through
  the contract, the guides that show an engine-typed call of a converted member are rewritten, and the
  tomb-gate4 breaks are listed. Status: `654e7456f`, `ce5034a5d` and `239da2008` with `a06183b0a` (the
  abstract `CodeEditor` in `Nickelony.CodeKit.Editor`, `TextEditor.GetCodeEditor()` and its adapter per
  binding, `IEditorNavigationTarget` merged; engine-typed baseline lines 95 to 63 in the editor bindings and
  63 to 49 in the WPF language features; the pointer and typed-text factories wait for EDITOR-196); gate m52c
  green.
- [x] **6.17 new** Lookless editor surfaces, the second lane, which starts once 6.16 and 6.21 are merged:
  `FeaturePopupChrome` (the frame of hover and signature help), the completion popup frame and the completion
  styles, the completion tooltip, the code-action menu, the find bar, the breadcrumb bar and the sticky-scroll
  strip, and the text editor as a hosted engine control: the Editor package's keys for the background,
  foreground, selection, line numbers, current line, link text and folding placeholder, a keyed WPF style that
  every place creating an editor applies with `SetResourceReference(StyleProperty, key)`, and an Avalonia
  style class that the creating code adds. The lane adds `ThemeResourceSource` and the WPF half of the theming
  leaf (first consumers: the find bar and `FindMatchRenderer`), and the Markdown change: the colors of
  `MarkdownRenderTheme` become optional, the emitters write resource references, and the derived Markdown
  colors are keys, so hover and signature-help content follows a variant switch with no render.
  `FeaturePopupTheme`, `CompletionWindowTheme`, `CompletionTooltipTheme` and `CodeActionMenuTheme` are
  deleted. Done when the lane gate of 6.16 holds for these controls, a Dark switch in the sample restyles an
  open hover, its Markdown and the editor behind it with no render, and the Avalonia popups and the sticky
  strip get their template through `SetParent`. Status: `37439d643` to `ae1f346d9` (11 commits), merge fixes
  `38274dde6` and `beeb5705b`; `BreadcrumbBar.FileName` shows the file before the path, as VS Code
  does; the Windows high-contrast switch by hand stays the owner's check.
- [x] **6.18 new** Lookless panels, the third lane, which starts once 6.17 is merged: the diff, merge and
  change-review panels and the chat transcript view, together with every consumer of `DiffTheme`, so that the
  record dies in the one lane that converts them all: `DiffHighlightRenderer`, `MergeRegionRenderer`,
  `DiffHunkMargin`, `MergeConflictMargin`, `ReviewBlockGenerator`, and the highlights and action margins of
  `InlineReviewPresenter`. `DiffTheme`, `DiffPanel.DiffTheme`, `MergePanel.DiffTheme` and
  `InlineReviewPresenter.Theme` are deleted, and `ChatTranscriptView` passes unset Markdown colors instead of
  building a theme from its keys. The lane follows section 6 of `docs/InlineWidgetDesign.md`, so the review
  rows and the code lens stay movable onto the inline widget host after 1.0. Done when the lane gate of 6.16
  holds for these controls, no source file names `DiffTheme`, a variant switch restyles a closed chat block
  with no re-render, and the chat-stream `Performance` test passes. Status: `262820d11` to `e457b3d58`
  (`DocumentViewsResourceKeys` is new; WPF high contrast is the Classic dictionary); the Avalonia chat-stream
  cost was measured after the change only.
- [x] **6.19 new** The remaining drawn surfaces, the fourth lane, which starts once 6.18 is merged: the
  overview ruler and the minimap, squiggles, indent guides, the document-highlight renderer, the margins
  (bookmark, change marker, folding chevron, code action, and the line-status icon default), the bracket
  colors (the fixed keys `BracketPairColorizerDepth1Brush` to `Depth{N}Brush`, with N stated once on the
  colorizer and `PairBrushes` kept as the local override), and the look defaults of the inlay-hint,
  inline-value, inline-completion and code-lens generators, the color-swatch border and the link decoration,
  all read through `ThemeResourceSource`; semantic-token and TextMate styles stay host input.
  `EditorVisualPalette` and its `Apply` overloads are deleted, with the `...Palette` row of the vocabulary.
  The lane follows section 6 of `docs/InlineWidgetDesign.md`, so the review rows and the code lens stay
  movable onto the inline widget host after 1.0. Done when the lane gate of 6.16 holds for these surfaces, the
  parity guard compares each color fallback in code with its Light entry, and no drawn surface calls a
  resource lookup in a render, colorizer or generator call. Status: `f1aa292ed` to `548f2344d` (the drawn
  surfaces read keys through `ThemeResourceSource`; `EditorVisualPalette` deleted; guards compare each
  fallback with its Light entry and forbid a resource lookup in a drawn surface).
- [x] **6.20 new** Drag and drop for any control (owner decision of 2026-11-13; the first consumer is the
  reorderable trigger list of Tomb Editor). The engine-free core moves out of the tree list into
  `Nickelony.Toolkit.DragDrop`: a drag source and a drop target any element can be, a small typed drop request
  and decision, the drop policy with a later answer, the hub that moves items between controls, auto-scroll,
  copy and move by modifier, and payloads from other applications (files, text). `.Wpf` and `.Avalonia`
  packages attach it by an attached property, with a built-in handler for the standard items controls (reorder
  within, move or copy between, before, after and inside a tree node with auto-expand, multi-select, the
  insertion line and the drag preview). The insertion line and the drop highlight are a templated adorner and
  the drag preview is a lookless control with a content template; their keys belong to a public type of the
  drag-and-drop packages, the tree list moves onto the same keys and `TreeListTheme` is deleted here, and the
  preview reads each of its keys once on the source element at drag start. The order of the work is the last
  section of `docs/DragDropDesign.md`: its steps 1, 2, 4 and 5 may run beside 6.17 to 6.19, and step 3 (the
  look) runs between those lanes. The tree list keeps its own control and moves onto the same core and hub, so
  a drag between a tree list and a list box works. Design first: the design pass compares the feature list of
  gong-wpf-dragdrop with this one and checks what Avalonia offers today, and the samples gain a reorderable
  list. Runs after 6.15. Status: the design is `a865ab943` and `c812f9e1a` (an Opus review applied). Steps 1
  and 2 are `40639f4ba` to `88b6b3d17` (the core and the engine packages, the tree list on the core, the
  Avalonia drag loop measured on Windows). Step 3 is `cc2d81f36` and `8d81081ab` (the lookless `DropLine`,
  `DropHighlight`, `DropHint` and `DragPreview` with `DragDropResourceKeys` in Light, Dark and HighContrast;
  `TreeListTheme` and `ViewTheme` deleted). Steps 4 and 5 are `0228cc17b` to `6ec769169` (`DragDropBehavior`
  and the built-in handler for list boxes, list views and flat items controls, Alt+Up and Alt+Down through the
  policy, the reorderable sample lists, `docs/DragDropGuide.md`, the note rewritten as rationale), and
  `6fc80bd8e` and `205f3682a` add the standard `TreeView` (before, after and inside a node, hover expansion,
  no drop into its own subtree). Every step was driven live in every engine with real input; the Windows
  high-contrast check stays with the owner's check of 6.16.
- [x] **6.9** Phase gate and Opus review. The review reads every template part name, visual state and resource
  key of the lookless controls as frozen public API, since a rename after 1.0 breaks every host template.
  Status: two Opus reviews (`temp/release-1-0/review-p6-1.md`, the lookless surface as frozen API;
  `review-p6-2.md`, docking and the rest of phase 6), fixed in `aa7dea8d2` to `8b4d42e61` (part, state and key
  names, missing-part warnings) and the docking lane up to `643eff124`, checked by a Sonnet and an Opus
  follow-up, and their findings closed up to `7715d966c`; gate m72 green (25,544 passed). The Lows that wait
  are THEMING-2 to THEMING-4.
- [x] **6.22 new** Command registry details (Passenger comparison of 2026-11-12, decision D14): former ids
  that still resolve, so stored key binding overrides and recents follow a rename; search aliases; titles that
  depend on context; an opt-in single run per command; context menus built from commands with the menu key;
  and the macOS native menu in the Avalonia surface (Passenger `AppActions.cs`, `ActionWork.cs`,
  `MainMenu.cs`). Status: `7cde1cf2a` (the alias map lives on the descriptors, `CommandDescriptor.FormerIds`
  and `KeyBindingDescriptor.FormerCommandIds`, and each consumer resolves it where stored data is read: the
  catalog, the load of the overrides and the ranker of the palette; both samples driven live with real input,
  the menu key and a right click, the bookmark title and the alias in the palette). A macOS run of the
  Avalonia sample must show the platform menu bar and no in-window menu, with the menus File to Run, plain
  titles without access keys, a key gesture beside each single-stroke binding, a dimmed item with its reason
  as the tooltip for an unavailable command, and a bookmark item that reads Add or Remove for the caret line
  each time a menu opens. The macOS and X11 runs moved to REPO-43 (D20).
- [x] **6.23 new** Mouse and modifier gestures (Passenger comparison of 2026-11-12, decision D14): mouse
  buttons with modifiers (side, middle, double click) and double-tapped modifiers bind through the key binding
  service with its contexts and conflict rules (Passenger `src/Passenger.Editor/Keymap.cs`). Keymap presets
  stay host data, because command ids belong to the host. Status: `d58e6ec41` (gestures are `KeyCode` members
  bound through the service, contexts and conflict rules; `ModifierDoubleTapDetector`; driven live in both
  samples: a double Shift opens the palette, a middle click runs go to definition at the pointer).
- [x] **6.24 new** Settings that evolve (Passenger comparison of 2026-11-12, decision D14): upgrade steps per
  document version, per-property clamping on read, and a merge of set-valued lists written by two processes
  (Passenger `src/Passenger.App/State/StateDocument.cs`, `Settings/SettingsStore.cs`). Status: `2789d72bf`
  (`JsonDocumentStoreOptions.Upgrades`, `MismatchPolicy` and `ConflictPolicy.Merge` with `SetProperties`).
- [x] **6.25 new** The login-shell environment for `Subprocess` (Passenger comparison of 2026-11-12, decision
  D14): on macOS a host started from Finder reads the login shell's environment once, so a language server or
  tool on the terminal's `PATH` is found (Passenger `src/Passenger.Core/ShellEnvironment.cs`). Status:
  `3d7048aa8` (`LoginShellEnvironmentReader` in `Nickelony.Toolkit.Subprocess`; the Avalonia sample reads the
  login shell at start). A macOS run from the Finder must show `LoginShellEnvironmentReader.IsNeeded` true, a
  result of outcome `Read` whose `PATH` holds the folders of the terminal (`/opt/homebrew/bin`, `dotnet`), and
  a language server found by its bare name after `ApplyToCurrentProcess`; the same run from a terminal must
  show `NotNeeded`. Windows is covered by the no-op tests; the macOS and Linux run is the owner's. The macOS
  and X11 runs moved to REPO-43 (D20).
- [x] **6.26 new** Window and file helpers (Passenger comparison of 2026-11-12, decision D14): request the
  user's attention (Dock bounce, taskbar flash, X11 urgency), fit saved window bounds to the screens that
  exist now, and name the processes that hold a file when a move or delete is refused on Windows (Passenger
  `Attention.cs`, `WindowFit.cs`, `FileHolders.cs`). Status: `cefe9457a` (new packages
  `Nickelony.Toolkit.Windowing`, `.Wpf` and `.Avalonia`; `FileHolderLocator` in
  `Nickelony.Toolkit.AtomicFiles`). The fit rules and the native attention call need no UI framework and live
  in the core; the adapters exist because a toolkit alone reads the bounds of its window, lists its screens
  and gives the native handle. The holders are a file-operation answer, so they sit beside the atomic write
  and the folder swap and not in a window package. No sample shows the fit or the flash: neither is visible
  without a saved bounds file and a background task. The macOS and X11 runs moved to REPO-43 (D20).
- [x] **6.27 new** Shared work and an error list (Passenger comparison of 2026-11-12, decision D14): a keyed
  single-flight gate in `Nickelony.Toolkit.AsyncCoordination` whose concurrent callers share one result
  (Passenger `SharedWork.cs`), and an unhandled-error list that counts repeats as one entry (Passenger
  `IdeErrors.cs`). Status: `29e17a538` (`KeyedSingleFlightGate` and `ErrorTracker` in
  `Nickelony.Toolkit.AsyncCoordination`).
- [x] **6.28 new** Application updates with Velopack (owner decision of 2026-11-12: Tomb Editor adopts
  Velopack, and the library builds no updater of its own). Velopack replaces the whole `current` folder and
  kills the processes still running in it, so the library adds the two generic pieces it lacks: a close
  request through `Nickelony.Toolkit.SingleInstance` that asks every running executable of an install to save
  or ask its user and exit before the apply, reporting which ones refused; and a staged folder swap with
  rollback in `Nickelony.Toolkit.AtomicFiles` for a component folder, such as the engine files of a TombIDE
  project, whose update today deletes and extracts in place. A guide walks through Tomb Editor's case: its
  four executables in one package, user data moved out of the install folder, packing in CI, and the close
  request before `ApplyUpdatesAndRestart`. No package takes a Velopack reference. Done when a sample with two
  executables closes both through the request and refuses the apply while one keeps unsaved work, and a failed
  component swap leaves the old folder working. Status: `34ccb2edc` (`SingleInstanceCloser` and
  `handleCloseRequest` in `Nickelony.Toolkit.SingleInstance`, `AtomicFolderReplacer` in
  `Nickelony.Toolkit.AtomicFiles`, `docs/ApplicationUpdatesGuide.md`). The two executables of the done-when
  are two instances of one small fake executable under `tests/Toolkit`, started as processes by the tests, and
  not a sample, because the request has no UI to show and the samples stay UI hosts.
- [x] **6.29 new** Plugin readiness (owner decision of 2026-11-13, from the registry study): the change event
  of `INotifyingCommandCatalog` carries the ids that joined, left or were replaced and the contributor of the
  change, because typing it after 1.0 breaks every implementer; a `MutableCommandCatalog` whose `Register`
  returns a handle that removes its commands, keeps `Descriptors` a snapshot and raises the event after the
  new list is visible, so a host whose commands change at run time (scripts, plugins) writes no catalog of its
  own; and the id rules in the commands guide: a contributor prefixes its command ids with its own id, a
  localization file name is a contributor id without dots, and quick-pick prefixes and context tokens are
  global. A contributor tag on `CommandDescriptor`, tiers added to a `KeyBindingDispatcherChain` at run time
  and the plugin host stay additive for a 1.x (KEYS-35, V2-11). Done when a test reads the ids of the event in
  a surface rebuild, a registration and its disposal add and remove commands of a surface in a test, and the
  guide states the rules. Status: `ba8f9713b` and `b48d88a3e` (`INotifyingCommandCatalog.CommandsChanged` with
  `CommandsChangedEventArgs`; `MutableCommandCatalog.Register` returns a handle, and its validation is shared
  with `CommandCatalog`; the commands guide states the id rules; no sample builds commands at run time, so
  tests are its consumer).
- [x] **6.30 new** Inline widget host, design only (feature scout of 2026-11-13, decision D17): a design note
  for a host of any control between the lines of an editor (the view zones of Visual Studio Code), the seam
  that peek, inline chat and inline rename build on, written before 6.18 because the seam reshapes
  `ReviewBlockGenerator` and `CodeLensGenerator`; a spike per engine measures the height reservation and the
  scroll. The build is EDITOR-208 after 1.0. Done when the note is reviewed and the brief of 6.18 names the
  constraints it sets. Status: note `d262d90f2`, review fixes `d345859a4`, `CodeLensGenerator` internal with
  `CodeLensDisplayOptions` in `a37442f1d`; 6.18 and 6.19 cite section 6 (`303e16aa4`).
- [x] **6.32 new** Docking adapter design (owner decision of 2026-11-13, D18: TombIDE adopts AvalonDock with
  floating windows): a design note mapping the editor layout of 5.13 onto AvalonDock (WPF) and Dock
  (Avalonia): groups, splits and tabs to their document panes and documents, floating windows, tool windows
  for the host's panels, layout persistence beside the workspace state, which side owns the layout and how
  each library's own changes (a drag to a pane edge, a float, a close) reach the model, and the gaps of each
  library (pinned documents, Ctrl+Tab, preview tabs). It settles the change the model needs before 1.0, such
  as a floating group or a move of a whole group, so the adapters stay additive. Done when the note is
  reviewed by Opus and its model change is listed for 6.33. Status: `21a5992cf` and `17150a5e9`
  (`docs/DockingDesign.md`: the editor layout owns the editor area and each library is a view; an Opus review
  applied: splits of any number of parts, `Arrange`, the derive algorithm, the reconcile held during an
  AvalonDock drag, a tab panel that never reorders, an area close, every fact marked measured or read from
  source; packages `Nickelony.CodeKit.Documents.Views.Docking`, `.Docking.AvalonDock.Wpf` and
  `.Docking.Dock.Avalonia`, which 9.43 renamed to `Nickelony.Toolkit.Docking`, `.Docking.AvalonDock.Wpf` and
  `.Docking.Dock.Avalonia`; AvalonDock 5.0.2 as the floor). Section 4 lists the model change 6.33 makes first.
- [x] **6.33 new** Docking adapters (owner decision of 2026-11-13, D18: TombIDE adopts AvalonDock with
  floating windows): the model change of 6.32 in `Nickelony.CodeKit.Documents.Views`, and an adapter package
  per engine over AvalonDock and Dock that keeps the editor layout and the library's layout in step both ways,
  with floating windows. Done when both samples dock their editor groups and panels in the library of their
  engine, a document floated into its own window and docked back keeps its tab state, the close rules and the
  preview tab hold in a floating window, and a saved layout restores. Status: steps 1, 2 and 4 and the
  Avalonia half of step 5 of section 9 of `docs/DockingDesign.md` are merged: `7594ad1e8` (the model change:
  areas, splits of any number of parts, `Arrange`, whole-group moves, `Capture` and `Restore`, the close of a
  set), `c5108e2c0` (`Nickelony.CodeKit.Documents.Views.Docking` with headless replay tests) and `09e3a9c80`
  (`Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia` over Dock 12.1.0.13; the Avalonia sample docks
  its groups and panels and restores them, driven live with real input; 9.43 renamed both to `Nickelony.Toolkit.Docking`
  and `Nickelony.Toolkit.Docking.Dock.Avalonia`). Open: the AvalonDock adapter (step 3)
  and the WPF half of step 5, on AvalonDock 5.0.2, which D22 allows now. The AvalonDock adapter and the WPF
  half of step 5 landed as `fc3442528`, `1da9b125a`, `937c1696f`, `9b34d3c28`, `266ec1049`, `baf047548`,
  `d780ad787` (gate m80); AvalonDock keeps its generic light theme in a dark host.
- [x] **6.34 (MSGBOX-2, THEMING-1)** The Avalonia message box takes a `TopLevel?` owner, and a helper follows
  a change of the contrast preference (triage of 2026-11-13). The owner parameter changes type, so it lands
  before 1.0. Status: `e6187d4ff` (`TopLevel?` owner through a `MessageBoxOwner` alias;
  `ThemeVariantResolver.Follow`).
- [x] **6.35 new** Modern editor look in the library (owner decision of 2026-11-14, D19): the pieces that
  section 9 of the look study (`temp/release-1-0/study-look.md`) assigns to the library, over the merged
  `EditorResourceKeys` and `EditorSurface`. First, on the merged build, the WPF text-area style that sets only
  `SelectionBrush` and so may leave white selected text on the Light selection (the study's first piece). Code
  only, beside 6.18: a line height ratio that follows the host's `FontFamily`, a gutter call that survives
  `ShowLineNumbers` toggles and keeps margin indexes, with the caret-line number margin, and a reduced-motion
  source. With the 6.19 lane, which edits the same theme files: the selection radius and current-line border
  keys, the caret-line number key, thin overlay scroll bars, and the fade of the fold chevrons over the whole
  gutter inside `FoldingChevronMargin`. The gliding caret and the eased wheel are ideas (D20). The occurrence
  highlight, the apply-and-revert machinery of the sample, host options such as `HighlightCurrentLine`, and a
  popup shadow stay out. Done when both samples get the look through the library calls, with only the caret
  and the wheel left in `shared/Samples/Look`, the theme keys hold parity in every variant, the ThemingGuide
  key tables list the new keys, and tomb-gate4 needs no source change. Status: the code-only pieces are
  merged: `2bb459b1d` (`MotionPreference`), `30bc0ebda` (`EditorSurface.LineHeightRatio`), `fe8a06ef7`
  (`EditorGutter.Apply`); the study's first piece is confirmed on WPF (white selected text and a 1 px border
  on the Light selection). The theme pieces run with 6.19. Then the theme pieces with 6.19: the selection,
  current-line, caret-line number and scroll bar keys, the 1.35 line height setter and the chevron fade in
  `FoldingChevronMargin` (`FoldingChevronMode`), and the sample on the library `058e2316d`; the caret glide,
  the eased wheel and the occurrence marks stay sample code.

### Phase 7 - Agent support

- [x] **7.1 (AGENT-12, AGENT-14, AGENT-15)** The read-only query tool; progress with the approval wait; the
  shutdown grace. Status: `62f89de1b` (AGENT-12), `2e06449bb` (AGENT-14), `06b9ecc9d` (AGENT-15).
- [x] **7.2 (AGENT-1, AGENT-3)** The editor context snapshot; code editor commands for the bridge. Status:
  `9e5de2a83` (`EditorContextService` and the snapshot records in `Nickelony.CodeKit.Editor`,
  `TextEditorContextDocument` per binding, `DiagnosticsContextSource` in the controllers package, and the new
  package `Nickelony.CodeKit.Editor.Commands` with `editor.getContext`, `editor.openDocument`, `editor.goTo`,
  `editor.select`, `editor.revealLine` and `editor.runCommand`; AGENT-3 keeps the diagnostics of files that
  are not open, the symbols, the proposed change and the MCP client test).
- [x] **7.3 (AGENT-2)** Review a proposed or external change (over the diff package of 5.4). Status: `6793cb1a3`
  (`ChangeReviewSession` and `ChangeReviewPanel`, `edit.proposeChange`, both samples driven live; the external
  write to a saved document and the inline presenter stay in AGENT-2).
- [x] **7.4 (AGENT-4)** The streaming chat transcript. Status: `ff9c23357` (`ChatTranscript`,
  `StreamedMarkdown` and the labels and hooks in `Nickelony.CodeKit.Markdown.Transcripts`,
  `ChatTranscriptView` in both Markdown bindings from one shared source, and a Chat tab in both samples with a
  scripted stream; both samples driven live).
- [x] **7.5 (AGENT-7, AGENT-8, AGENT-10, AGENT-11)** Lua over the catalog; answers and multi-command
  descriptions; bridge events; `JsonTypeInfo` overloads. Status: `65083bd79` (AGENT-8, AGENT-10, AGENT-11),
  `b091f4c91` (AGENT-7, the `Commands.Mcp.Lua` package).
- [x] **7.7 (AGENT-2, AGENT-3)** The rest of the review and the editor commands: review an outside write to an
  open saved document, an inline review presenter in the editor, and the remaining commands of AGENT-3.
  Status: `2788db942` (an outside write to an open saved document reviewed against the text before,
  `ChangeReviewSession.StartAppliedAsync`), `e08ec2c94` (`InlineReviewPresenter` in each binding),
  `81f2ed36e` (`editor.getDiagnostics`, `editor.getWorkspaceDiagnostics`, `editor.getDocumentSymbols`,
  `editor.searchWorkspaceSymbols`, `editor.proposeChange`, and an MCP client test over the real bridge pipe),
  `06f0d7475` (both samples serve them).
- [x] **7.6** Phase gate and Opus review. Status: two Opus reviews at `6504f3e97` (the agent bridge: 3 High
  security defects, a drive-relative path read as a URI, one approval of `editor.runCommand` running every
  action, and Lua limits that held inside no library call; change review and the transcript: 2 High), every
  finding fixed, filed or disproved: `edd11a69b..148a772bd` (listed document schemes, a fixed
  list of editing commands, bounded Lua memory, JSON and patterns, the approval callback on the handler thread
  with a refusal cooldown), `b21a6b5a8..b2f6f9d38` (typing carried under a review, renamed and closed
  documents, linear streamed Markdown) and the ten commits after `7eae4c3bd` that end at `129421934` (the rest
  of change review and the transcript); filed INTEL-53 and EDITOR-162; gate m30 green but for a WPF test-host
  crash that passes alone.
- [x] **7.8 new** Agent setup snippets (Passenger comparison of 2026-11-12, decision D14): the commands guide
  and a helper give the client configuration of the agent bridge for each common agent from the running bridge
  (Passenger `src/Passenger.App/Mcp/AgentSetup.cs`). Status: `c38961ae4`
  (`CommandMcpAgentSnippetFactory.Create` writes a command line or a configuration entry per agent from the
  running `CommandMcpServer`, with the executable, the relay arguments and the shell as options; both samples
  gain Run > Show the agent setup and were driven live with real input: the bridge started with the window,
  the command was run from the palette, and the Output tab showed the quoted executable path and the pipe name
  of the bridge). `4e3ee487c` checked each format against the agent's documentation and fixed the Cursor and
  OpenCode entries.

### Phase 8 - Measure everything that waits on a measurement (D5)

Moved after 1.0 by D20: each measurement entry names an additive fix, so it stays in the backlog with its
gate.

### Phase 9 - The whole-codebase review

Items 9.5 to 9.31 land first (D21, D22, D26), so the review of 9.1 and the sweep of 9.4 read their result. Each
renamed or moved public member joins the break list of 10.4.

- [x] **9.5 (THEMING-4, THEMING-7)** One word per concept and the state last in every resource key, with the
  guard that rejects the old forms, and the WPF-only selection keys out of the Avalonia holders. Status:
  `f481e4c63`, `ea519b316` (gate m79).
- [x] **9.6 (V2-3)** `ArgbColor` moves to a new `Nickelony.Toolkit.Colors`, and `TextMate` and `Markdown` drop
  their reference to `Editor`. Status: `2f97e4b51` (gate m79).
- [x] **9.7 (V2-7)** `ThemeCatalog<T>` and `ThemeCatalogHooks` move to an engine-neutral
  `Nickelony.Toolkit.Theming` in the folder of its `.Wpf` and `.Avalonia` halves. Status: `4411a8fe7` (gate
  m79).
- [x] **9.9 (UNDO-1)** The undo and redo history as a complete package. The design note comes first, and the
  owner reads it before any code; then `Nickelony.Toolkit.Undo`, the editor adapters and the `.Commands`
  bridge, in that order, with the tree list and the workspace edit history moved onto it. The largest item of
  the phase: a lane of its own, split into commits by the note. Status: the note `80219af7b` was reviewed and
  approved by the owner on 2026-11-15 with its open questions decided; the code runs as a prototype the owner
  may adjust before 1.0. The code `d8ee01c52`, `feb711135`, `c30a38eac`, `08068dea1`, `b7619ce75` (gate m83);
  a Fable review (temp/release-1-0/review-undo-fable.md) rated it 7/10, not ready, with three High and five
  Medium findings in the editor recorder and workspace edits, which a fix lane settles before the item is
  ticked. Status: design note 80219af7b; steps d8ee01c52, feb711135 to b7619ce75; Fable review fixes 13acf79dc
  to 5af071e95 (gate m84); follow-up fixes 8c810e00f to c191ab9b5 (gate m85); Opus re-check READY 9/10
  (temp/release-1-0/review-undo-followup.md); its Lows run in lane JJ.
- [x] **9.10 (EDITOR-110)** The Avalonia binding shows completion in a popup it owns, ported from the WPF
  binding with its Markdown tooltip, and the hooks typed to AvaloniaEdit's completion window go. Status:
  `2b64aa59e` (gate m80).
- [x] **9.11 (KEYS-37)** A stroke binds to a key position or to a key character. The design note comes first
  and an Opus review reads it before code. Status: the note `ee6e384bc`, revised `bec93b1d0` after an Opus
  review; the code `4050a029d`, `ca97bf1ca`, `c0d3df2e0` (gate m81).
- [x] **9.12 (EDITOR-206)** Every go-to path records its jump in a navigation history that the host attaches
  once. Status: `dc5445bbe` (gate m79).
- [x] **9.13 (WS-68)** The watcher holds a change back until the changed file opens for reading, and reports a
  file that stays locked. Status: `263c47a6d` (gate m79).
- [x] **9.14 (EDITOR-233)** Invisible and bidirectional control characters are marked, each kind behind its
  own option. Status: `d8b54a04a` (gate m80).
- [x] **9.15 (THEMING-8)** A Visual Studio Code theme imports into the editor and token colors, after 9.5 and
  9.7. Status: `b156f6aa7` (gate m82).
- [x] **9.16 (EDITOR-214)** The line and case transforms of the selected text; the hump movement is
  EDITOR-232. Status: `f384a56b9`, `f0adba307` (gate m79).
- [ ] **9.17 (THEMING-6)** The high-contrast loose ends of the message box buttons and the selection test,
  with 9.5; the owner checks the buttons live. Status: `03df20ae4` (gate m79); waits for the owner live check
  under Windows high contrast of the Avalonia message box buttons and the WPF selected text.
- [x] **9.18 (INTEL-53)** A diagnostics set names the document version it was computed for. Status:
  `27d058f04` (gate m79).
- [x] **9.19 (WINDOW-1)** Taskbar progress on Windows; macOS and Linux are WINDOW-2. Status: `f2f445ffb` (gate
  m79).
- [x] **9.20 (WS-67)** The walkers skip an entry with a link target instead of every reparse point, so a
  synced folder lists in every process. Status: `13a1df017` (gate m79); the synced-folder tests passed against
  the owner OneDrive test folder.
- [x] **9.21 (MSGBOX-3)** A text prompt and a host content slot in the message box, on every engine. Status:
  `6960bb3d7`, `f5ab1f957`, `cfb34af86` (gate m80); the WPF high-contrast look waits for the owner check of
  9.17.
- [x] **9.22 (COLOR-1)** The lookless color picker: the model, the parts and the compact popup, after 9.6; the
  hue ring, the eyedropper and the dialog are COLOR-3. Status: `0d498e1e9`, `257a9b3b9`, `723be63c9`,
  `9d28f96d0`, `d9118a7f7` (gate m82); the checkerboard behind translucent colors and the UI Automation peers
  of the square and the slider landed as `b64581951` and `4ba88a8b2`.
- [x] **9.23 (DOCKING-1)** The robust restore and the named layouts, with the AvalonDock half of 6.33. Status:
  `af853facb` (gate m80).
- [x] **9.24 (TREELIST-14)** The spike that proves the solution view of TREELIST-13 can come later without a
  break. Status: `061916e5a` (gate m79).
- [x] **9.25 (TREELIST-15)** What a file tree shows, a filter change while it is open, a fuzzy filter on type,
  and one filter for the tree and the quick pick's file list. The design note comes first. Status: `e224664a3`
  to `3b85d402c` (gate m80).
- [x] **9.26 (V2-12, V2-13)** `Nickelony.Toolkit.DragDrop` becomes `Nickelony.Toolkit.DragAndDrop` and
  `Nickelony.Toolkit.Colors` becomes `Nickelony.Toolkit.ColorSpaces`, after the lanes of 9.10, 9.14, 9.21 and
  9.23 merge and before 9.15 and 9.22 start. Status: `a1ab96558`, `0c5588fe5` (gate m81).
- [x] **9.27 (TREELIST-16, TREELIST-17, TREELIST-18)** The tree list: a UI Automation search of the Avalonia
  explorer returns while the filter shows rows (a time-boxed investigation first), the filter box covers no
  row, and the controller keeps the thread promise of its docs or the docs say what it does. Status:
  9ab971c46, 6ae05ff80, d962ea0ac (gate m86); the Avalonia hang was our peer parents.
- [x] **9.28 (KEYS-49, COLOR-4)** Keyboard focus leaves a key capture box on Tab, and a screen reader names
  each channel of the color picker. Status: 7e277f810, 8de16409c (gate m86).
- [x] **9.29 (REPO-45, REPO-47, UNDO-11)** The samples start with the default layout when the remembered one
  cannot be read, Edit > Undo follows the focus into the explorer, and the scroll budget test judges against
  its own baseline. Status: 50610932d, 3215917c3, 1e606baa1, c10597247 (gate m87; its one failure was a
  QuickPick budget flake, a lead for 9.1).
- [x] **9.30 (INTEL-57)** One shape of a diagnostics set. Status: 28cddef8e, 713ee3af1 (gate m86).
- [x] **9.31 (EDITOR-235)** A code lens draws at a scale of the editor font, 0.9 by default, and sits centered
  in its row in every binding. Status: c07e7fcb0 (gate m86).
- [x] **9.32 new (D29)** A canceled `Subprocess` run stops the process gracefully before it kills it. The
  graceful stop is Ctrl+C on Windows (a console control event for a console child, `WM_CLOSE` for a windowed
  one) and SIGTERM on Linux and macOS. The kill follows after a grace period that the request sets, with a
  short default. A zero grace period keeps today's immediate kill. The job-object and watchdog guards still end
  the tree when the host dies. Done when:
  - the default is chosen and documented in the Subprocess guide;
  - the result tells a graceful exit from a kill;
  - tests cover a child that exits on the signal, one that ignores it, and a zero grace period;
  - `PublicAPI.Unshipped.txt` lists the new members.

  Streaming output and piping are additive and wait in PROC-10.
  Status: `IProcessHandle.TryRequestStop`, `StopGracePeriod` on the options (two seconds) and the request, and
  `ProcessRunResult.StoppedGracefully`. By the owner's decision of 2026-11-30 a timeout stops gracefully too, and after the
  stop the run still ends the descendants (the process API on Windows, a snapshot taken before SIGTERM on Linux and
  macOS). `TerminationGracePeriod` became `TerminationConfirmationGracePeriod`. A fake child and a console-less fake host
  run the cases on real processes. A console host cannot send Ctrl+C safely, so its runs terminate at once (see the
  Subprocess guide). The Linux and macOS path was written and not run, because the machine has neither. The fixes
  of its reviews and three follow-ups (to `327868132`): a host with no console stays attached through a quiet
  period, a stop under a debugger sends nothing, a child with a visible console window is not sent Ctrl+C, and the
  Linux and macOS end kills every process it stopped; the owner kept the stop in the process for 1.0 on
  2026-11-30, its residual risk is stated in the guide, and PROC-11 sends it from a helper process in 1.1.
- [x] **9.33 new (D29)** Run the official editorconfig-core test cases against the `.editorconfig` reader of
  `Nickelony.Toolkit.TextFiles` (now `Nickelony.Toolkit.EditorConfig`, see 9.41), and fix every difference. Check
  the license of the test suite first. Vendor its cases as test data with their notice, or write equivalent cases
  from its documented behavior. Done when:
  - every case passes, or is listed in the guide as a deliberate difference with its reason;
  - the reader still depends on no file-system abstraction.
  Status: the license is BSD-2-Clause, so the cases are written from the documented behavior and none is vendored. 166
  cases, in `EditorConfigGlobConformanceTests` and `EditorConfigReaderConformanceTests`, found five differences that
  are fixed: `d/**/z.c` did not match `d/z.c`, `{3..120}` accepted `060`, `{3..1}` was a range, a `:` separated a key,
  and an `unset` indent size still defaulted from tabs. A leading `**/`, a backslash in a name on Linux and macOS, and a
  backtracking glob are fixed too. The `EditorConfigGuide` lists the deliberate differences.
- [x] **9.34 new (D29)** Design the JSON shape that ordinal plurals and a select form (gender or another
  variant) will take in the language files of `Nickelony.Toolkit.Localization`. Today a plural is an object
  keyed by the CLDR cardinal forms. The design must let the reader tell a plural object from an ordinal one
  and from a select one without breaking a file written for 1.0. Done when the localization guide states the
  shape, and the reader rejects or ignores the reserved markers today in the way the design says. Building the
  forms waits in LOC-3, and the design also settles the record question of LOC-1. Status: the shape is a marker
  member that starts with `$` beside the forms (`$plural` with `cardinal` or `ordinal`, and `$select` with the
  name of the argument), stated in the localization guide; the reader skips an ordinal or select object whole,
  ignores `$comment` and the root `$schema`, ignores and reports any other marker, and reports each skipped
  object as `UnsupportedMarker`. The record question: a record text that holds a count takes cardinal forms only,
  so LOC-1 added the cardinal `PluralText` (the count is `{0}`, its language and `Other` are required, and `Localizer.GetPluralText`
  builds one from a language file), and an ordinal or select text of a record would be a value type of its own,
  additive later.
- [x] **9.35 new (D30)** The core of the `Imaging` group, with `.Png` and `.Bmp`, as the entry "Image file formats
  as a group of packages around RasterImage" of EXTRACTIONS.md describes it: `RasterImage` and `PngCodec` move out
  of NativeIcons, NativeIcons references the new packages, and the size bound is settled. The entry is the
  specification, and moves to the guide that owns the group in the commit that finishes 9.36. Status: the core,
  `.Png` and `.Bmp` landed under `src/Toolkit/Imaging/` with `docs/ImagingGuide.md`. `RasterImage.MaxSize` is 16384
  per side and `ImageDecodeOptions.MaxPixels` defaults to a square of 4096, so the pixel bound of each call limits. A codec is a
  sealed class with static members and an `Instance` that is an `IImageCodec`. The ICO bitmap rules (the doubled
  height, the AND mask, the always-32-bit writer) stay in NativeIcons, which reads the color rows through
  `BmpCodec.DecodeDib`. Every format has truncated, malformed and other-encoder tests; the consumers are
  NativeIcons and one scenario row for `ImageDecoderOperations`.
- [x] **9.36 new (D30)** `.Tga`, `.Pcx` and `.Psd` of the `Imaging` group, after 9.35, with the malformed-input
  tests of every decoder. Status: landed under `src/Toolkit/Imaging/`, and the entry "Image file formats as a group of
  packages around RasterImage" left EXTRACTIONS.md for `docs/ImagingGuide.md`. PSD is the decoder `PsdDecoder`, which
  ends as `NoFlattenedImage` for a file with no real flattened copy. `TgaCodec.CanDecode` checks the version 2 footer
  only when it sees the whole file. Every format has truncated, malformed and hostile-sweep tests and a scenario row.
  The TGA tests run a corpus that the tests generate (types 1, 2, 3, 9, 10 and 11, every origin, with and without the
  footer). Parity with Pfim on the real texture files of the games is unverified, because only the owner has them.
- [x] **9.37 new (D30)** The faster profile of the PNG writer, after 9.35, as the entry "A faster profile for the
  PNG writer" of EXTRACTIONS.md describes it. Status: `PngEncodeOptions` with `PngEncodeMode.Optimal` and `Fast`,
  `PngCodec.Encode(image, options)` and the BGRA entry `PngCodec.EncodeBgra`, with Sub, Up, Average and the cost on
  `Vector128` and a vectorized `PixelOperations.SwapRedBlue`. The entry left EXTRACTIONS.md for
  `docs/ImagingGuide.md`. On one development machine `Fast` took about 85 ms against 430 to 580 ms for `Optimal` on a
  2048 by 2048 image, and wrote a file 25 percent larger.
  The fixes of the reviews of 9.35 to 9.37 and their follow-ups (`b26084fe5`..`5266e36d0`): the decoders answer an
  `ImageDecodeResult` with an outcome and take `ImageDecodeOptions`; a PCX header can no longer make the decoder
  allocate before its data is checked; the first extra channel of a PSD file is its transparency only when the
  layer count is negative, and the white matte is undone; a TGA file with the footer of the second version follows
  its attributes type, and one without it has its fourth byte read as alpha unless every fourth byte is zero (owner
  decision of 2026-11-30); and `PngEncodeMode.Smallest` became `Optimal`. The PSD and TGA alpha rules are not
  verified against files from the real tools.
- [x] **9.38 (KEYS-39)** Render and read the key names of the culture. Status: `09a9d064f`..`1535c14d8`, with the
  fixes of its two reviews and their follow-up; the language enters through `KeyDisplayProfile.Names`, no ambient
  culture selects words, and the 1.1 step of the layout names is KEYS-50.
- [x] **9.39 (LOC-1)** Word the count of an item in the plural forms of a language, after 9.34, through a
  plural-text value of `Nickelony.Toolkit.Localization`. Status: `c3514e225`, with the fixes of its two reviews and
  their follow-up (`3fd7d8185`..`768105dad`); the text carries the language of its forms, and the renames are
  `UnsavedOthersFormat` and `PendingSummaryFormat`.
- [x] **9.40 (CONTROLS-1, first package)** `Nickelony.Toolkit.NumericUpDown.Wpf` with drag to scrub. It ships in
  1.0 only if its reviews pass before 10.3; otherwise it waits for 1.1, and the rest of CONTROLS-1 stays in the
  backlog. Status: `a53505b0f`..`0e364fafb`, with the fixes of its two reviews and their follow-up, which cleared it
  for 1.0; lookless with the default operating-system looks only, and the rest of its review suggestions is CONTROLS-4.
- [x] **9.41 new (owner, 2026-11-30)** Split the `.editorconfig` reader out of `Nickelony.Toolkit.TextFiles` into
  `Nickelony.Toolkit.EditorConfig`, before 1.0. The owner decided to keep our own reader instead of taking the official
  core, for zero dependencies and typed settings. The package has its own flat namespace, references `TextFiles` for
  `LineTerminatorStyle`, and `TextFiles` does not reference it back. Done when:
  - the reader, its settings, its glob and `IndentStyle` live in the new package with their tests and their guide;
  - every consumer, the solution, the CI lists, the import map, the catalog and the repository guards name the new
    package, and both `PublicAPI.Unshipped.txt` files agree.

  Status: moved with `FolderCaseProbe` and `CharsetKind`, which only the reader uses; `docs/EditorConfigGuide.md` owns
  the reader, `docs/TextFilesGuide.md` the encoding and line terminators; the samples reference the new package for their
  save pass. tomb-gate4 needs the package reference and the namespace in `TombIDE.ScriptingStudio/Editing/SavePassService.cs`
  and `TombLib.Scripting.Wpf/Editing/ScriptIndentation.cs`, and the package reference in their two projects.
- [x] **9.42 new (D31)** `Nickelony.Toolkit.ArchiveExtraction` (the archive extractor, `ConfinedPath` and the
  extraction options and results) and `Nickelony.Toolkit.RecycleBin` (`ShellRecycleBin`) leave
  `Nickelony.Toolkit.FileOperations`, which keeps the plan, run and undo service. Status: `d770ae89e` and
  `dc544312b`; ArchiveExtraction references `AtomicFiles` and `LocalPaths`, RecycleBin references nothing, and
  `FileNamePolicy` stays in FileOperations, whose planner and service are its only consumers in the library; FILES-4
  files the tar formats. The fixes of its two reviews and their follow-up (`654da1afd`..`a1a7cd331`): `Recycle`
  returns the place of the item in the bin, the token that `IFileTrash` needs; the platform attribute sits on the
  recycle calls with `CanRecycle` as the guard; the zip-only contract is worded for this version; and a colon in an
  entry name is refused on Windows only (owner decision of 2026-11-30).
- [x] **9.43 new (D31)** The editor layout model (the namespace `Nickelony.CodeKit.Documents.Views.Layout`) becomes
  a package of its own, with its types unchanged, and the docking adapters reference it alone. The owner then
  moved the layout and the docking stack to the `Toolkit` family: the package is `Nickelony.Toolkit.EditorGroups`
  and the docking packages are `Nickelony.Toolkit.Docking`, `Nickelony.Toolkit.Docking.AvalonDock.Wpf` and
  `Nickelony.Toolkit.Docking.Dock.Avalonia`, each with one flat namespace equal to its id. After the split they
  reference no `CodeKit` package, and a host that docks the panes of an application with no code editor uses them.
  Status: `1a62f9514` (the package under the id `Nickelony.CodeKit.Documents.Views.Layout`, its baseline and tests,
  and the docking adapters and their tests on the new reference), `6dc201ed4` (readmes, guides, the import map, the
  catalog and diagram, and the build workflow), and `1f78f2651` (the rename: the packages and their test
  projects, the folders `src/Toolkit/Nickelony.Toolkit.EditorGroups` and `src/Toolkit/Docking`, the namespaces, the
  PublicAPI baselines by their prefix, the pack URIs of the AvalonDock adapter, the guards, the catalog, the diagram,
  the guides, and `EditorGroupsGuide.md` in the place of `DocumentViewsTabsGuide.md`). The package references
  `LocalPaths`, `Windowing` and `AsyncCoordination` only. The one tie to the document stack, `EditorTabCloser` asking the coordinator whether a document is unsaved, became an
  `isDirty` hook (`Func<DocumentUri, bool>`) in the place of the coordinator parameter, as the
  `confirmCloseAsync` hook is, so the layout names no store and `Documents.Views` does not reference the layout;
  `DocumentViewCoordinatorExtensions.IsDocumentDirty` answers the hook for a coordinator. `Documents.Views`
  dropped its `Windowing` reference. The adapter test projects no longer build a store. The fixes of its two
  reviews and their follow-up are in `6220b4ce0` and the merge: the guides name the right references, the adapter
  readmes and the docking guide show a host that docks panes and keeps no documents, and 9.46 chose the word for
  "unsaved changes".
- [x] **9.44 new (D31)** The `Host` half of `Nickelony.Toolkit.NativeIcons` becomes
  `Nickelony.Toolkit.NativeIcons.Host`, with the namespace unchanged, after 9.36. Status: dropped by the owner on
  2026-11-30 before it started, and set aside in EXTRACTIONS.md: the host half needs the icon decoding of the
  main package, so no host takes it alone, and a host that only writes icons saves only Subprocess.
- [x] **9.45 new (D31)** The chat transcript of `Nickelony.CodeKit.Markdown` becomes a package of its own, with
  its WPF and Avalonia views. Status: `fce273051`; `Nickelony.CodeKit.Chat` holds the model and references no package,
  `Nickelony.CodeKit.Chat.Wpf` and `Nickelony.CodeKit.Chat.Avalonia` hold the views and the chat keys
  (`ChatResourceKeys`), and the Markdown packages reference none of them. `MarkdownThemeResources` and
  `MarkdownColorKind` became public for the views. The fixes of its two reviews and their follow-up
  (`a85fbab43`..`b1c96073e`): the mutators of `StreamedMarkdown` are internal, the enums that the agent features
  grow say they can grow, the chat theme includes the Markdown theme so a host adds one theme, and the public
  contract of `MarkdownThemeResources` is documented.
- [x] **9.46 new (D23)** One word for "has unsaved changes" across the public surface, chosen by the owner and
  applied in one lane before 10.3: today `IsDirty` (eight types), `IsModifiedOf` (the docking presenter hooks),
  `IsUnsaved` (`OpenTabDescriptor`), `HasUnsavedWork` (`WindowCloseGateOptions`) and `HasUnsavedChanges` (the
  document view coordinator extension of 9.43) name one concept, which D23 counts as an objective rename, and
  the parameter and member names freeze at 1.0 because named arguments bind to them (owner decision of
  2026-11-30, from the API review of 9.43).
  The owner chose `IsDirty` on 2026-11-30: the word that eight types already use and that code-editor APIs use;
  the summaries say "unsaved changes" in plain words, and user-visible text keeps "unsaved".
  Status: `2623c7175` and the fix round after it. `IsModifiedOf` became `IsDirtyOf` (the AvalonDock and Dock presenter
  hooks), `OpenTabDescriptor.IsUnsaved` and its `isUnsaved` parameter became `IsDirty` and `isDirty`,
  `WindowCloseGateOptions.HasUnsavedWork` and the `hasUnsavedWork` parameter of both `AttachCloseGate` extensions became
  `IsDirty` and `isDirty`, `DocumentViewCoordinatorExtensions.HasUnsavedChanges` became `IsDocumentDirty` (the
  extension names its object, as `IsViewAttached` does), the `hasUnsavedChanges` parameter of `EditorTabCloser` became
  `isDirty`, and `DocumentDraftRestoreOutcome.DocumentHasChanges` became `UnsavedChanges`, the word of the release and
  reload outcomes. `IsDirty` of the other types is unchanged, and each summary says "unsaved changes". Kept as
  different concepts, which W18 of CONVENTIONS.md lists: `HasPendingEdits` (edits a view has not published to the
  store), `UnsavedChangesTracker`, `UnsavedText`, `FromUnsavedText`, `UnsavedIconKey`, `MarkSaved` with `MarkUnsaved`,
  the diff side `Modified` and `HasChanges`, `TakeDirtyRows` (pixel rows to repaint) and the
  `UnsavedChanges` outcome members of release, reload and draft restore.
- [x] **9.47 new (SETTINGS-3, owner decision of 2026-11-30)** An update of a stored document under the gate of
  `JsonDocumentStore<T>`: `Update` and `UpdateAsync` run a function on a copy of the current document and save the
  result, so a read-modify-write does not lose a change that another caller of the store saved meanwhile, and the first
  snippet of `docs/SettingsGuide.md` uses it. Status: the guarantee covers one store instance and the guide says so,
  because nothing locks the file against another process; under `Merge` a change built from a stale document still wins
  property by property. An update that throws writes nothing, and a token canceled before the write is published writes
  nothing. The key-binding override store and the quick-pick recent store take a finished snapshot from their caller, so
  neither read-modify-writes and neither changed. tomb-gate4 moves `JsonSettingsStore.SetValuesAsync` of
  `TombLib.Workbench` onto `UpdateAsync`. Decisions:
  - the function runs once, and a `Conflict` returns instead of retrying inside the gate: under `Refuse` a conflict is
    the user's hand edit, which the host may surface, and a retry would need a bound and a reported state (C33); adding
    a retry later is a breaking behavior change;
  - an update that ends as `Saved` raises no `Changed`, as `Save` does not;
  - the return type stays the non-generic `JsonDocumentSaveResult`, as `Save` has it, and `Current` serves the
    committed document;
  - no async-function or `Action<T>` overload for 1.0: both can be added later without ambiguity, and C11 wants a
    consumer first.
- [x] **9.48 new (PATH-3, owner decision of 2026-11-30)** The final path of a path in `Nickelony.Toolkit.LocalPaths`,
  and the folder check of the agent tools through links. The owner chose that `EditorCommandOptions.WorkspaceRoots`
  resolves links by default, so the guide never states "follows no link": the check compares the final path of the
  path with the final path of each folder, and a path whose final path cannot be read counts as outside. 1.0 has no
  opt-out; one can be added later as an option without breaking a caller.
  Status: `788a725de` and `4801921e4`, and the fixes of the two Opus reviews below. The public surface is
  `LocalPath.TryGetFinalPath` and `LocalPath.IsFolderOrDescendantThroughLinks` with a policy and with a
  `DocumentUriComparer`, so all disk I/O stays on `LocalPath` and `DocumentUriComparer` stays an in-memory comparer
  (the precedent is `LocalPath.DescribeFolder`). Windows opens the nearest existing part with no access and reads the
  final path of the handle, so a symbolic link, a junction, a mount point and a junction with unreadable reparse data
  are followed. Linux and macOS walk the segments of the raw path and read each link with the framework, with a limit
  of 40 links, and a `..` after a link leaves the place the link leads to, as `realpath` does. A part that does not exist
  yet is appended, but only when its folder can be searched and shown not to hold it; a dangling link, a loop and a part
  the process may not examine have no final path. `SymbolicLinkResolver` is unchanged and says so.
  Review fixes, decisions: a path on a volume that the folder does not name is never opened (the folder is resolved
  first, and the path is opened only on the drive, or the server and share, that the folder is written on or leads to),
  because opening a UNC path makes Windows authenticate to that server; a pipe, the `IPC$` share and a WebDAV host are
  always refused. The rule fails closed, so a path on another drive that reaches the folder through a junction counts as
  outside, and a host that wants such a link lists its target as another root. A raw `..` after a link is read by the
  walk on Linux and macOS and collapsed as text on Windows, as each system opens the path. The check of
  `EditorPathResolver` asks the disk once for each document of a command. FILES-2 uses the confinement member for the
  extraction target (BACKLOG).
  Follow-up review of 2026-11-30: no spelling got past the gate (a probe matrix and canary pipes were clean). Its
  fixes: the docs say to open the final path, because on Linux and macOS the normalized path was never checked when a
  `..` follows a link; the claims are narrowed to a path spelled on another volume, because a symbolic link on the
  folder's own volume that points to a share is followed by the open, and Linux and macOS have one root, so macOS
  `/net/<host>` and a Linux autofs mount are not refused; an empty server or share (`\\\srv\share`) is refused without
  an open; `IsAbsent` treats a name that matches an entry by case or Unicode form C as present. The hardening of the
  open is not done: it is the backlog entry PATH-4.
  Tests: the Windows cases ran (junctions, chains, a broken junction, a path over 260 characters, an extended-length
  path, an administrative share, a missing drive, a pipe that receives no connection and a foreign server that is not
  contacted). The tests that need a symbolic link are inconclusive in a session that may not create one, and the walk of
  Linux and macOS is tested over a table of links that needs no privilege, so it was not run on Linux or macOS itself.
  TombIDE's `LinkGuard` can be replaced by `LocalPath.IsFolderOrDescendantThroughLinks`.
- [x] **9.49 new** A link that this process may not read counts as a link. `FileSystemLinkProbe` decided by
  `FileSystemInfo.LinkTarget` and relied on it to throw for reparse data that cannot be read, but .NET 8 answers `null`
  for a denied read, so a junction with a deny entry on it was reported as no link: a write through it landed outside
  the folder and a host's "inside without links" check accepted it. Status: source is the TombIDE rewire review of
  2026-11-30. On Windows the probe now reads the reparse tag from the directory listing of the entry
  (`FindFirstFileExW`, no handle to the entry, so no right on it and no download of a placeholder), and a name-surrogate
  tag (bit `0x20000000`: junction `0xA0000003`, symbolic link `0xA000000C`) makes a link, while any other tag, such as a
  cloud-sync placeholder (`0x9000xxxx`) or a deduplicated file, does not, as WS-67 decided. A tag that cannot be read
  counts as a link. Other platforms keep the link target, and an entry with the attribute and no readable target counts
  as a link there too, because the framework answers `null` for every error. The state folder, state file and recovery
  file checks of `Nickelony.Toolkit.WorkspaceState` went through `LinkTarget` too, and now use the probe. The tests
  deny the current user access to a junction with `icacls` and are inconclusive where that fails; a placeholder tag
  cannot be created, so the classification is tested over a table of tags.
  Review fix round: the first version normalized the path with `Path.GetFullPath`, which drops the trailing dots and
  spaces of the last segment, so a junction named `x.` or `s ` was looked up under another name and a recursive walk
  entered it. The lookup now keeps the last segment as spelled (the extended-length form reads it literally), compares
  the name that the listing answers with the name asked for, counts a device path and a name with a wildcard as a link,
  and counts a name that the listing cannot find as a link in both forms, because the caller found the entry a moment
  ago and Win32 reads `J.` as `J`; a root and a dot segment count as a link, and the path form trusts its spelling. The
  probe is one moment: real confinement against a concurrent change needs a handle, as `LocalPath.TryGetFinalPath`
  uses.
- [x] **9.1** A health check per family (CodeKit, Lsp, Toolkit) in the shape of the Lsp health check: regional
  Opus reviewers and a cross-cutting one, a plan of the fixes, Sonnet fix agents, an Opus follow-up. Each
  regional reviewer also compares its area with the products and libraries that lead it, such as Visual Studio
  Code, Rider and Visual Studio for the editor and the language features, and the established library of each
  Toolkit area, from their documented behavior and source, and marks each area below standard, standard or
  better (D23). A "below" is a finding; a "better" is recorded for the readme of its package. The fixes follow
  the severity rule of D23. Each category and each region gets a score out of 10 beside its verdict, as
  REVIEWING.md says, and two cross-cutting reviewers serve 9.1 and 9.4: one for the structure across the
  families (layering, references, placement between projects and folders, namespaces, directories that mix
  concerns) and one for the names. D25 names the regions that a Fable reviewer hunts bugs in. Status: the
  review wave of 2026-11-16 (round 1: structure, names and public surface; round 2: Fable bug hunts and Opus
  regions), every finding fixed with a regression test, rejected with a reason or open for the owner in
  OPEN_FINDINGS.md (gate m134).
- [x] **9.2** Drive every sample by hand through the samples connection and file what feels wrong. Status: the
  drive findings of every sample are fixed in lanes d92a to d92c (gate m134).
- [x] **9.3** Phase gate. Status: gate m134 at `43e61f8ae`: build 0 warnings, 102 assemblies, 28,383 passed,
  110 skipped.
- [x] **9.4 new** A public API skeleton sweep (owner decisions of 2026-11-13 and D23). An Opus reviewer per
  family (CodeKit, Lsp, Toolkit) reads the public surface of its family as a newcomer would: every package,
  namespace and public type. It checks that each file sits in the project and namespace whose name says what
  it holds, that a namespace holds what its name promises and nothing else, that a type's name says what the
  type is, and that logic in an existing class that serves another concern would read better extracted, or
  moved to the package that owns that concern. It proposes a move, a rename or an extraction only where the
  gain in clarity or separation of concerns is real and lasting, and states for each the cost in churn (files,
  baselines, docs, tomb-gate4 breaks) against the gain, so no finding is churn with little benefit. It also
  ranks the candidates for extraction into a package of their own, the entries of D4 included, by the gain in
  separation of concerns against the churn, and the owner picks which land before 1.0. It runs beside the
  reviewers of 9.1, once phases 3 to 7 are merged, and its accepted findings join the fix plan of 9.1, before
  the documentation pass of phase 10. Done when each finding is accepted, rejected with a reason, or answered
  by the owner, and the accepted ones are merged with their baselines and docs. The names reviewer of the
  cross-cutting pair of 9.1 checks the consistency across the families: one word per concept in the names of
  projects, namespaces, types and members, one pattern for the engine halves, and the vocabulary guard and
  CONVENTIONS against the names in use. Findings follow the severity rule of D23. Status: the Opus skeleton
  reviewers ran with round 1; the accepted moves and renames landed in lanes r1a to r1i and the owner picks of
  D28 landed (gate m134).

### Phase 10 - Documentation and release

- [x] **10.1 (REPO-37, REPO-10)** The documentation pass under D24. The 120-column width and an owner format
  pass come first, so each block wraps once. Then a blind pilot: a Haiku agent and a Sonnet agent each rework
  one region, and an Opus reviewer grades both on readability and on the facts kept; the winner reworks every
  XML doc, inline comment and page by region from the report worklists, one package or page per commit,
  splitting the large guides by task and giving every public and protected member its summary. A fact leaves a
  member only for the guide that states it, wording and layout never share a commit, and `CS1591` is enforced
  when the pass ends. Status: the blind pilot showed no clear difference, so Haiku lanes reworked every region
  from `19417bf19`; 23 guides split into 48 pages and 17 lanes reworked them; `CS1591` fails the build from
  `dba8bbd0f` (gate m134).
- [x] **10.2** Every doc that 10.1 changed is checked against the code by a Sonnet or Opus reviewer per
  family, then one reader per region samples the pages and comments for awkward text, and every guide and
  readme is read against the code once more. Status: the rework lanes read each split page against the code;
  four blind Opus reviewers then read two random tenths of the changed blocks (958, fingerprinted in
  temp/release-1-0/docpass/reviewed), graded 7.0 to 8.0, and every verified finding is fixed, with a guard for
  remarks outside an element (`c1d447c6e`, gate m134).
- [ ] **10.8 new (owner decision of 2026-11-30)** The last naming pass before the freeze, over Toolkit, CodeKit
  and Lsp together, over everything that is named: package ids, namespaces, types, members, parameters, enum
  members and the folders and files that hold them, plus where each file sits and whether the namespaces are
  organized so that a newcomer finds a type where they would look for it (owner's word of 2026-11-30). It asks
  for one word per concept across the families, names that match industry standards and the libraries that lead
  each area, and names that read more intuitively at the call site. It runs before 10.9,
  so that the API pass reads settled names and the two passes never edit the same member at once, and both run
  before 10.3, 10.5 and 10.6, because a rename is free only while every `PublicAPI.Shipped.txt` is empty. It
  waits for two adopters, because a host that uses the surface finds what a cold read misses (9.46 and the
  `Merged` doc bug of 9.47 came from adopters):
  - the TombIDE rewire onto the pre-1.0 batch, with its real-exe smoke test;
  - a Tomb Editor spike on `KeyBindings` and `Commands` (the executor picks the window, by the owner's word): one
    real window wired end to end, not the whole
    migration (R20 of the extraction scan), which continues on 1.0 as additive work.

  The bar (owner's word of 2026-11-30): every proposal is weighed, and a rename lands only when it is
  objectively better, brings a name to a modern industry standard, or makes the call site more intuitive, and the
  reviewer names the standard, the precedent or the reading that it rests on. Consistency of naming across the
  families counts as an objective gain. A rename that rests on taste, which another reviewer could reverse, is
  rejected with its reason as D23 says; churn is accepted when it is truly justified. The merger grades each
  proposal on that bar and lists the rejected ones with their reasons, so the owner sees both.

  Before the scanners start:
  - A surface map is generated in one file per family from the DocFX metadata (`docfx metadata docs/docfx.json`,
    which Roslyn produces) and the `PublicAPI` files: package, then namespace, then each public type with its
    summary and its members with one-line summaries, and each package's dependencies. Every scanner reads it
    once for the layout of the whole surface; it is also raw material for the 10.10 catalog.
  - The Codebase Memory graph is indexed at the starting commit (a worktree, never the main checkout) and for the
    host evidence: `tomb-gate4-ide` and the Tomb Editor spike branch. The older `Tomb-Editor` index is not used,
    because it predates the TombIDE work. Scanners use the graph to find callers and similar types; the judges
    confirm by reading the code.
  - Scanners may read anywhere for evidence, but report only on their own slice; a type that seems to belong
    elsewhere is a candidate with a "possible better home" field (the package, the reason, who uses it, what it
    depends on, and any family rule that forbids the move), which the organization judge decides.
  - Before 10.9, the map is generated again and the graph is indexed again, so 10.9 reads the settled names.

  Shape (about 22,300 lines of public surface over 118 packages at preview.81.6), a funnel (owner's word of
  2026-11-30):
  - Sonnet scanners, about one per 500 to 1,000 lines of public API, make a narrow, exhaustive pass over their
    slice and list candidates with evidence, not verdicts: the name, the rule or concept it touches, a conflicting
    name elsewhere, real call sites, and a precedent if known. They are told to be greedy (when in doubt, list it),
    because the judges filter. Every scanner starts from the same reference: the W rows of CONVENTIONS, the
    vocabulary table and a short glossary of concepts across the families;
  - Opus judges: 2 cross-cutting reviewers (naming consistency across the families, and namespace and file
    organization), who read the surface itself as well as the scanners' lists; a second, blind reviewer on the four
    areas hosts use most (Editor, Documents, KeyBindings, Commands); a recall check, in which a judge reviews one or
    two slices blind and compares with their scanner, and a slice that missed real findings is scanned again or
    made smaller; a verify step that weighs each candidate against the bar, the real call sites and the precedent
    it cites, and lists the call sites it would break in TombIDE and Tomb Editor; and one merger, which dedupes and
    drafts the owner's decisions;
  - one fresh Opus agent, which never saw the judges' reasoning, reads the merged list against the bar and argues
    against churn before the owner sees it. It looks for a gain too small for what it breaks, two accepted
    proposals that pull against each other, a cluster of renames that is one reviewer's taste, and a rename in
    one family whose twin in another was left alone. It spot-checks the code only where an item looks doubtful;
  - Sonnet lanes apply what the owner accepts, each with the usual reviews.

  Effort (owner's word of 2026-11-30): Sonnet scanners and lanes at medium; the Opus regional judges and the
  verify step at high; the Opus cross-cutting reviewers, the recall check, the merger and the anti-churn check at
  xhigh. Neither pass uses max.

  Docs never drift (owner's word of 2026-11-30): a lane that renames, moves or reshapes anything updates, in the
  same commit, every XML doc, code comment, guide, README, sample and CONVENTIONS row that names or describes it,
  and its reviews check that before anything else.

  Rules for applying the changes (owner's word of 2026-11-30):
  - Breaking changes are welcome: nothing has shipped, so this is the one free chance. No compatibility shims,
    no `[Obsolete]` aliases, no forwarding members; TombIDE and Tomb Editor adapt to the new names and shape, and
    compatibility with them is no reason to keep a name.
  - A name that is stored or matched by its text does not fail the build when it is missed: a JSON property of a
    settings or state file, a command id, an MCP tool name, a localization or resource key, or a member that a
    host reads by reflection (TombIDE's `ControlStrings` fills Toolkit text records by property name). Scanners
    mark such a candidate as a stored name, and its lane updates the data files, keys and string lookups with the
    code. Protocol names of LSP stay as the specification spells them.
  - The merger writes the decisions the owner accepts into one machine-readable file (old name, new name, kind,
    package, stored name or not); lanes take their work from it, and audit step 1 checks against it.
  - Before the owner sees the list, the merger groups it: consistency renames with little risk, which the owner can
    accept as a group, and the items that need a decision each (a move, a change of shape, a stored name, or a
    change that breaks many call sites), each with a call site before and after.
  - A file moves with `git mv` in a commit of its own, apart from its content edits, so history and blame follow it.
  - No other lane merges into the library while a pass applies its changes, so the sweep does not chase new code
    under old names.
  - Test class and method names count as docs: a test named after an old concept is renamed with it.

  A closing audit runs after the last lane of each pass, before the owner is told the pass is done:
  1. A script compares the approved decisions, as an exact old-to-new map, with the change to every `PublicAPI`
     file: each approved change is there, and nothing that was not approved.
  2. A script searches the whole repository for every old name: code, XML `cref`, `nameof` and string literals in
     tests, XAML and AXAML, resource keys, guides, READMEs, samples and CONVENTIONS. Historical plan text is the
     only exception.
  3. A full build, every test, the Repository guards, and a DocFX build with warnings on, which reports a broken
     `cref` or doc link.
  4. The surface map is generated again and compared with the expected one, so every move landed where it was
     meant to.
  5. The TombIDE rewrite and the Tomb Editor spike move to the new pack, build and pass, and the break list is
     checked against what actually broke.
  6. One Opus reviewer reads the whole diff for meaning: that summaries, remarks, comments and guide prose still
     describe the code correctly, and that a moved type reads right in its new namespace. One Sonnet sweep looks
     for what no script sees: an old concept still described in prose, a parameter or local named after the old
     term, a guide example that still compiles but no longer shows the intended use.

  Every candidate that a stage drops is kept, not lost (owner's word of 2026-11-30): the stage records which stage
  dropped it (judge, verify step, merger or anti-churn check), the reason against the bar, and the evidence or
  precedent it weighed. Each pass ends with two lists for the owner, the proposals and the rejected candidates,
  grouped by package, so the owner can review the reasoning of either and bring back any rejected one.

  Real use is evidence: the sample, TombIDE, TombLib.Workbench and the Tomb Editor spike. A name that reads well
  at real call sites stays, and a wrapper or boilerplate that a host wrote around the API is evidence of a shape
  problem. A member that no host uses is weighed by its general usefulness to other hosts, because the library
  serves more than this repository. Every rename joins the 10.4 break list.
- [ ] **10.9 new (owner decision of 2026-11-30)** The last public API pass before the freeze, after 10.8: the shape
  of the surface rather than its words, such as what is public that need not be, overloads, parameter order and
  defaults, result and error types, async and cancellation, the members that can grow, and what the adopters of
  10.8 found hard to use. Visibility changes in either direction need full justification (owner's word of
  2026-11-30): a public member becomes internal or private only when keeping it public is clearly wrong, and an
  internal one becomes public only when hosts in general would benefit; not being used by TombIDE is no reason by
  itself. The owner expects few changes, since the surface was kept clean throughout; the pass
  checks that rather than looking for work. It runs the full funnel of 10.8 at full size, with the same effort
  levels: the scanners, the judges, the blind second reviewer, the recall check, the verify step, the merger, the
  anti-churn check and the lanes. The owner values the shape of the API at least as much as its names (owner's
  word of 2026-11-30). It uses the same bar. Every break joins the 10.4 break list.
  Amended 2026-12-03 with the lessons of 10.8 (agreed 2026-12-02): the irreversibility filter comes first (a finding
  whose fix would break adopters after 1.0, such as a removal, a changed type, default or shape, goes first, and one
  that a later additive release could make waits), then visibility, then the checks against CONVENTIONS.md;
  usability probes use real consumer code; every finding meets a concrete bar with the call site before and after;
  the delegation rule is agreed before the run (agreed 2026-12-04: Haiku and the Sonnet scanners only report, Sonnet
  lanes only apply locked items, Opus judges, verifies and an Opus arbiter rules contested items; the owner decides
  every visibility change and every finding the arbiter marks as a real API trade-off; the lead locks the rest);
  each stage has a stop rule but the accepted candidates have no cap; and tooling comes before judging. Names are
  frozen after 10.8 except for members that 10.9 creates or reshapes, and for a public name that misleads a reader
  or is too vague to guess right or to tell apart from its siblings (owner's word of 2026-12-04: a name is part of
  the API's shape, and 10.9 is the last cheap moment to fix it). Such a rename needs all three of: a reader who
  misreads it (a cold-read guess that is wrong about what it does, returns, changes or costs, or that cannot tell it
  from a sibling; or one of the naming notes that 10.8 deferred, `temp\release-1-0\naming\final\DEFERRED-10.9.md`);
  a scanner that confirms the misread from the code, with the call site before and after; and an Opus judge who finds
  the new name removes the misread and is no synonym. It goes through the same funnel and the anti-churn check. A 10.8
  reject is reopened only with such new evidence; any other rename-only finding is recorded for 2.0.
  A newcomer cold read runs before the scanners: Haiku readers get
  one package's public surface each (signatures and XML summaries, no bodies), once blind and once with
  CONVENTIONS.md, plus one read of the guides and samples, and write what they expect each member to do, what they
  would guess wrong and which names they cannot tell apart. The scanners do their own pass first and then check the
  cold-read list for their slice as a second step; only what they confirm enters the funnel. A Haiku shape sweep
  takes the mechanical checks (for example the cancellation token last and defaulted, `Async` on exactly the
  methods that return a task, nullable annotations that match the docs, overload chains that end in the full form,
  no public mutable collections, the event handler shape) and sends its evidence-backed items straight to the Opus
  funnel, so the Sonnet scanners keep their count but drop those checks and spend their time on judgment. Which
  checks move is measured first: a pilot runs Haiku and Sonnet with the full checklist on three or four slices of
  different kinds, and a check moves to Haiku when Haiku finds about 80% or more of what Sonnet found there and the
  funnel confirmed. Haiku runs literal sweeps, Sonnet scanners judge the shape and Opus reviews. The pass keeps its
  full size; the weekly usage is no constraint (owner's word of 2026-12-03), and the fixes may land on a later day
  than the finds.
- [ ] **10.10 new (owner decision of 2026-11-30)** A catalog of the packages, for people and agents, after 10.9 so
  that it reads settled names. One page per repository, grouped by domain (files and paths, commands and keys,
  controls, state and settings, processes, imaging and so on), with a row per package: what it is, use it when,
  do not use it when and what to use instead (the BCL, another package or a mainstream library), the engine
  (neutral, WPF or Avalonia), what it depends on, and its guide. One source per package (purpose, use when, avoid
  when, alternatives) generates the catalog page, an `llms.txt` at the root for agents, a short "When not to use
  it" section in each README, and the NuGet description and tags. A guard checks that every packable project has
  an entry, that every link resolves and that no entry names a missing package. Sonnet workers draft the entries
  per package group from the README and the guide; an Opus reviewer checks every "avoid when" claim against the
  code. It lands with the planned split of the repository (Toolkit alone; CodeKit and Lsp together), which moves
  every repository link anyway: each repository gets its own catalog and one link to the other.
- [ ] **10.3** The owner's format pass over the whole tree.
- [ ] **10.4** The tomb-gate4 migration from the break list. Status: tomb-gate4 builds against
  preview.51, and its changes wait uncommitted for the owner (TombLib.Tests 937 and TombEditor.Tests 368
  pass); a re-check follows the repack after 10.3.
- [ ] **10.5 (REPO-14)** Repack the local feed and spot-check. Status: repacked at preview.51 (`19417bf19`: 98
  nupkg and 98 snupkg, nuspecs spot-checked); the documentation pass and 10.3 change the packages, so it
  repacks at the next suffix after 10.3.
- [ ] **10.6** Move each `PublicAPI.Unshipped.txt` into `PublicAPI.Shipped.txt`, publish, and delete this
  plan.
- [ ] **10.7 (REPO-11)** After publication: check the nuget.org links.

## 5. What stays in the backlog after 1.0

| Entry | Reason |
| --- | --- |
| V2-1, V2-2, V2-4 | The package splits and moves that the sweep of 9.4 ranks and the owner leaves for later (D4). |
| CORE-16, PATH-1 | Cross-process bookmarks and a Unix file-name edge; low value. |
| EDITOR-207 | Snippet choices: the first choice is inserted and the stop works; a list is a comfort after the completion popup's restyle. |
| KEYS-35, V2-11 | Plugin support: additive after 1.0 once 6.29 has typed the catalog event (D16). |
| EDITOR-208 | The inline widget host is designed in 6.30 and built after 1.0 (D17); it adds to the editor without a break. |
| EDITOR-209 | The preview of a workspace edit reads the change annotations that 3.27 gives the edit model; the view is a new control and breaks nothing (D17). |
| EDITOR-218, EDITOR-232 | An output channel model and the hump movement, each a model or a caret handler that breaks nothing; the scripting studio of Tomb Editor builds its log pane by hand (feature scout of 2026-11-13). |
| EDITOR-220 | A grouped-locations control on the tree list; additive, and the search results of the scripting studio of Tomb Editor are a hand-written tree. |
| STATUS-1 | A new Toolkit leaf of its own; the scripting studio of Tomb Editor builds its status strip by hand. |
| PROVIDER-71 to PROVIDER-74, CLIENT-54, WS-2 | Small provider, client and file-system fixes, each additive (D20). |
| EDITOR-225 to EDITOR-229, KEYS-36 | Folding, overview, Markdown, merge and snippet comforts and the key binding editor control; each adds to the editor or the toolkit without a break (D20). |
| The measurement entries of phase 8 | Each names an additive fix and keeps its gate in its entry (D5, D20). |
| REPO-43 | The macOS and X11 runs of the menus, the login shell and the window helpers, which wait for a Mac (D20). |
| D15 | Docking, Git, a terminal and multiple carets. |
| D3 | The DAP family, as the headline of 1.1. |
| V2-8, V2-10, PROVIDER-15 | Internal refactors that change nothing a host sees; any release can carry them. |
| EDITOR-162 | Waits for a host whose review rows outgrow the viewport; the inline widget host of 6.30 and EDITOR-208 is its natural fix. |
| PROC-10, DIFF-1, COLOR-5, EDITOR-296, DRAGDROP-2, ASYNC-1, LOC-3, REPO-61 | The additive findings of the comparison with public packages (D29). |
| IDEAS.md | The far-future possibilities. `BACKLOG.md` holds only work that is planned, of high value, or that a current host benefits from (owner rule of 2026-11-13); every other worthwhile entry is an idea there. |

## 6. Execution estimate

The plan holds about 115 checkboxes over 11 phases. Phases 1, 3 and 4 carry most of the work; PROVIDER-18, the
LSP feature runs of phase 3 and the diff package are the largest items. Two worktree lanes roughly halve the
wall time of phases 2 to 8.
