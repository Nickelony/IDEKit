# Review findings

The review findings of the changes made for TombIDE, and what became of each: fixed in a commit, or not
changed, with the reason. A section covers one review, named by its date and the range of commits it read.

## 2026-11-22: da20a7865..aca498c88

- **F1**, blocker. The format check of the find bar, change review, file operation and document file operation
  texts formatted every text with the largest argument count of its record, so a translation that named `{1}`
  for a text with one argument was accepted and threw a `FormatException` where the text is shown. Fixed in
  `951187943`: `CompositeFormatValidation.Require` checks each text against the argument count of its own
  call, and the tests refuse a wrong index at assignment and show that a correct translation reaches
  `FileNamePolicy.Validate`.
- **F2**, should-fix. The restore button of `ChangeReviewPanel` kept its English caption when `Labels` changed
  before the panel showed a review, because the template sets the caption when it attaches the parts. Fixed in
  `e5feac510`: every change of the labels words the button again, and a templated test pins it in each engine.
- **F3**, should-fix. Four copies of the same format check. Fixed in `951187943`: one home in
  `Nickelony.Toolkit.Localization`, which each of those packages references.
- **F4**, should-fix. User-visible English stayed in code: the key names and the join of the find bar
  tooltips, the `?` and `+` of its counter, and the outcome name that the document file system put into a
  failure without a reason. Fixed in `951187943`: `TooltipWithKeyFormat`, the `...KeyText` members,
  `UnknownPosition` and `MoreMatchesSuffix` of `FindBarLabels`, and `NoReason` of
  `DocumentFileOperationMessages`, each with its English default.
- **F5**, should-fix. A failed hide left a state folder that held the ignore file, so the writer could not
  remove it and no later write marked it. Fixed in `155a01b52`: the applier hides first, deletes an ignore
  file that it half wrote, and a test fails the hide through a seam and shows that the next write marks the
  folder.
- **F6**, should-fix. `Arrange` was documented as closing no tab, but a tab that merges into a group that
  shows its document already closes, by the rule of `Move`. Fixed in `5dc72e47d`: the summaries and both
  guides say so, and tests pin the closed tab. The behavior stays, because the merge rule is the design of
  `Arrange`.
- **F7**, should-fix. The remarks of `FileOperationMessages` told the host to assign the record before it
  plans, but the service takes it at construction. Fixed in `951187943`: the remarks and the guides say that a
  language change creates a new service, and that the document file system needs a translated inner file
  system.
- **F8**, should-fix. A superseded project analysis kept reading every document when the read hook ignored its
  token. Fixed in `802ea2f50`: the loop checks the token before each read, and a test shows that the read
  count stops.
- **F9**, nit. The thread and the one-call-at-a-time guarantee of `ReadTextAsync` were missing from its
  parameter documentation. Fixed in `802ea2f50`.
- **F10**, should-fix. The focus test named "had no focus" could not fail for that behavior. Fixed in
  `b9e95011e`: a test focuses a text box of the host window outside the editor area, closes the inactive
  floating window, and fails when the focus moves.
- **F11**, nit. `wasActive` is never reset after a canceled close. Not changed: the library cancels the first
  close of a window and closes it again once the tabs agreed, when the window may be inactive already, so
  resetting on a later close or on deactivation drops the focus return of the ordinary close. Two existing
  tests failed with that change. The edge that remains is filed as DOCKING-21 in `BACKLOG.md` in `d245b7096`.
- **F12**, nit. Test gaps. Fixed in `802ea2f50` (a read hook that returns no task, a cancellation that nothing
  requested, a superseded run during reads), `5dc72e47d` (the closed tab, a saved group id that a group with
  tabs holds, two preview tabs in one group), `e5feac510` (a templated panel) and `b9e95011e` (the library
  model of the floating windows, and the `InteractiveWindow` category on the AvalonDock classes). Not added: a
  close that the host keeps at the unsaved prompt, because the test host opens no document with unsaved text.
- **F13**, nit. Stale comments and pages. Fixed in `05a4bfeae`: the comment of `AvalonDockEditorTarget`, the
  single home of the WinForms keyboard fact (the docking guide, with links from the readme and the hook
  documentation), the column width of the quick-pick symbols guide, and the version in `HANDOFF.md`. The other
  items are fixed with their subjects: the container rule of the workspace state guide in `155a01b52`, the
  diagnostics source in `802ea2f50`, and the preview state of `Arrange` in `5dc72e47d`.
- **F14**, nit. The Labels and Messages records had no row in the vocabulary table, and their defaults used
  another wording than the options members. Fixed in `53fcb7d9e` (one row for both words: Labels for a
  control, Messages for a service) and `951187943` ("; defaults to" in the four records and in
  `QuickPickControllerOptions`).
- **F15**, nit. Plural forms of counts cannot be expressed. Not changed: one design must settle the shape for
  seven texts of four records, and a function beside each format would double their members. Filed as LOC-1 in
  `BACKLOG.md` in `f0f3c904e`, and completed with the item count of the drag options in `d245b7096`.
- **F16**, churn. Three version bumps in one range. Not changed: a version bump is history, and TombIDE used
  the intermediate versions.
- **F17**, nit. `ProjectDiagnosticsSourceHooks` gained a positional parameter, which changes its constructor
  for a compiled caller. Not changed: nothing has shipped, `PublicAPI.Shipped.txt` is empty, and the
  repository keeps no changelog, so the baseline in `PublicAPI.Unshipped.txt` is the record.
- **F18**, nit. Two `Format` helpers duplicated each other. Fixed in `951187943`: the private helper of the
  document file system is gone, and `FileOperationMessages.Format` is the one helper of its package. The
  shared validation does not cover this one, because it checks formats and formats nothing.
- **F19**, nit. `QuickPickRowModel` guards a non-nullable parameter. Not changed: rule C1 of `CONVENTIONS.md`
  requires the guard in a public member of this repository, and `PublicArgumentGuardTests` checks it.
- **F20**, nit. The find bar key hints cannot be localized. Fixed with F4 in `951187943`.

Two checks outside the numbered findings:

- **Dock.Avalonia focus after a floating window closes.** Not changed. The WPF failure comes from the keyboard
  focus that WPF keeps for the whole thread and loses with the closed source. The Dock presenter sets only the
  focus of the Dock model, and the headless tests cannot show the keyboard focus, so no run here shows that
  Avalonia loses it too. Whether it does stays to be confirmed in the Avalonia sample, and the hook would then
  need an Avalonia twin of `FocusTargetOf`. Filed as DOCKING-22 in `BACKLOG.md` in `d245b7096`.
- **Flaky tests.** Two tests failed once in a full solution run and passed in a loop, so the race of neither is
  found; a rerun of the class of the code-action menu tests failed once in three. The refreshed code-action menu tests
  are filed as TEST-1 in `BACKLOG.md` in `f0f3c904e`, with the suspected cause, and the restart test of a canceled
  request in `Nickelony.Lsp.Provider.Tests` as TEST-2.

## 2026-11-22 (second review): aca498c88..93b9b0dfb

- **1**, info. `CompositeFormatValidation.Require` passes the right argument count for each of the 59 formats. No
  action.
- **2**, should-fix. The regression test of the superseded project analysis raced the reads of the next run, which
  the pump queued before it returned, so it failed under load with the fix in place. Fixed in `b8bd4e0a0`: the test
  holds the next analysis and releases it after the assertion. A loop of 1200 runs under CPU load passes, and the test
  fails on the first run once the token check is removed in a scratch copy.
- **3**, nit. Two edges that the first round left unfiled. Fixed in `d245b7096`: DOCKING-21 (the remembered
  activation after a canceled close) and DOCKING-22 (the focus return of Dock.Avalonia) in `BACKLOG.md`.
- **4**, nit. The default of `NoReason` lost the outcome name of a failure without a reason. Fixed in `cb5607f7f`:
  `NoReasonFormat` takes the English outcome name as its one argument, and a translation may leave it out.
- **5**, nit. The remarks of `MatchPositionFormat` repeated the old `?` and `+` literals. Fixed in `ec36aa24b`: they
  refer to `UnknownPosition` and `MoreMatchesSuffix`.
- **6**, nit. The exception documentation of the 59 formats and the remarks of the four records understated the
  refusal. Fixed in `ec36aa24b`: one wording names the malformed text and the argument past the ones the call
  supplies.
- **7**, nit. Slips of the guides and the find bar documentation. Fixed in `668a77518` (the localization guide shows
  a record that calls `Require`) and `ec36aa24b` (the list of the import map, the width of a line of the file
  operations guide, the blank line before `TooltipWithKeyFormat`, and the ten key text summaries, whose second
  sentence moved to the remarks of the format).
- **8**, nit. The integer probe of `Require` accepted or refused a specifier wrongly for a call that formats a
  floating-point number or a date. Fixed in `668a77518`: an overload takes one sample for each argument, and the
  remarks of the count form state what it covers.
- **9**, nit. This file overstated one test and one flaky note. Fixed in this file: the first section says that a
  correct translation reaches `FileNamePolicy.Validate`, and the flaky tests are described as they failed. The TEST-1
  entry of `BACKLOG.md` says the same, fixed in `d245b7096`.
- **10**, nit. The plural form entry left out `ItemCountFormat` of the drag options and named one package of the
  four that hold the texts. Fixed in `d245b7096`.
- **11**, nit. `DragOptions.ItemCountFormat` had no format check, so a translated `{1}` threw when a drag of several
  items started. Fixed in `99a83cace`: it is checked at assignment, `Nickelony.Toolkit.DragAndDrop` references
  `Nickelony.Toolkit.Localization`, and a test refuses `{1}`.
- **12**, nit. The `AttachWindow` documentation named no call, and the readme bullet bolded a fragment. Fixed in
  `ec36aa24b`.
- **13**, churn. The version bump of the first round. Not changed: it is harmless, and the second round bumps the
  version again.
- **Conflict with AGENTS.md.** The rule that a review that served its purpose is deleted contradicted this file.
  Fixed in `d31b9805a`: AGENTS.md names this file as the one exception, and a guard fails when another file names it.
- **The InteractiveWindow category.** It deselects every AvalonDock test in the build workflow. Not changed: every
  test of that project shows a real floating window, so none is headless-safe. Documented in `6d03518fd`: the tests
  run on a developer machine, and the engine-free docking tests run in the workflow.
- **Home of the check.** Not changed: `Nickelony.Toolkit.Localization` stays the home of `CompositeFormatValidation`,
  because it is a leaf of the lowest tier, and a package outside `CodeKit` may not reference the validation of
  `CodeKit.Text`.
- **A rule for format validation.** Not added to `CONVENTIONS.md`: the vocabulary row of the `...Labels` and
  `...Messages` records already states it, and the tests of each record refuse a wrong index.

## 2026-11-22 (third review): 93b9b0dfb..fe8234b23

- **A1**, should-fix. Three pages said that `Nickelony.Toolkit.DragAndDrop` references no other package, though it
  references `Nickelony.Toolkit.Localization` for the check of its count format. Fixed in `e70e33cc9`: the package
  readme, the drag-and-drop design and the namespaces guide name the one package.
- **A2**, should-fix. A single `char`, `byte`, `short`, `ushort` or `sbyte` sample bound to the count overload of
  `CompositeFormatValidation.Require`, so `Require("{5}", name, '?')` took 63 as the argument count and accepted a
  text that throws where it is formatted. Narrowed in `b23a7077c`: the sample form is `RequireWithSamples`, so a call
  with two or more samples, a date, a double or an enum no longer compiles against `Require`, and the tests pass a
  single `char`, `byte`, `short`, `sbyte`, `ushort` and `int` sample and an enum sample. That commit did not close the
  trap, because `Require` with a count still took a single `char`, `byte`, `sbyte`, `short` or `ushort` by implicit
  conversion; the round 3 review below records the commit that closed it. `Require` with a count keeps its name and
  its meaning. No host outside this repository calls either overload.
- **A3**, nit. `NoReasonFormat` was checked with an integer although its call formats an enum, so `{0:N0}` passed
  the check and threw where the failure is reported. Fixed in `b23a7077c`: the check uses `RequireWithSamples` with
  a `DocumentDeleteOutcome` sample, and a test refuses `{0:N0}` and accepts `{0:G}`.
- **A4**, nit. The rule and the guard described different scopes. Fixed in `3f108f220`: the rule and the readme of
  the guards say that the guard also names the record, rule 3 points at the exception that Living documentation
  makes, and the scan of the guard reads JSON, plain text, XAML, AXAML and ignore files besides the files of the
  spelling scan.
- **A5**, nit. The paragraph about the build workflow named no category. Fixed in `b8cabebe4`: it names
  `InteractiveWindow`, and the policy bullet no longer repeats that the category is deselected.
- **A6**, nit. Three doc lines that earlier fixes joined into one line run past the wrap width (`ZA0901`). Not
  changed: owner formatting pass.
- **Stanza pins.** The `ZA` pins of `.editorconfig` used a retired numbering, so some of them named no rule. Fixed
  in `085f6749d`: each of the 124 rules of the Stanza checkout has one pin in the `[*.cs]` section, with the
  severity that Stanza's own `.editorconfig` gives it, under Stanza's headings. The three deviations that this
  file carried (`ZA0016`, `ZA0053` and `ZA0402`) are gone, `ZA0010` and `ZA0012` are off as in Stanza, and the
  `tests/**` section turns off `ZA0055` beside `ZA0052`, as Stanza does. `StanzaPinGuardTests` fails on an unpinned,
  repeated or unknown `ZA` id and is inconclusive when the checkout is absent. The warnings that the pins surface
  are left to the owner formatting pass: `ZA0402` 1033, `ZA0020` 706, `ZA0055` 204, `ZA0054` 19, `ZA0053` 3 and
  `ZA0016` 2 are new, and `ZA0011`, `ZA0012`, `ZA0014`, `ZA0002` and `ZA0056` report fewer sites. `ZA1101` reports
  215 sites that already existed, because the key `stanza_multiline_member_part` is not read; Stanza spells it
  `stanza_multi_line_member_part`. Not changed in that commit, because the options are outside the pins; a later
  commit renames the key to Stanza's spelling (owner: match Stanza), which turns on `ZA0302` at 16 sites that are
  left to the owner formatting pass.
- **Version.** `0feb6ea1a` versions the packages `1.0.0-preview.57`, because the public surface changed.

## Round 3 review (e70e33cc9..4b7d0cdcb)

- **1**, minor. The count form `CompositeFormatValidation.Require(string, string, int)` still took a single `char`,
  `byte`, `sbyte`, `short` or `ushort` as the count, so the call that A2 quotes, `Require("{5}", name, '?')`, still
  compiled and took 63 as the count; A2 said "Fixed" where it had only narrowed the trap. Fixed in `2ea341a4c`: a
  hidden overload of `Require` for each of the five types is an obsolete error that points at `RequireWithSamples` and
  at a cast to `int`, so the old spelling fails at compile time, while a literal `int` and an explicit `(int)` cast
  still bind to the count form. Tests read the attributes of the five overloads, show that the integer count is the
  only overload without the marker, and run the `int` path; a scratch compilation confirmed the error `CS0619` for a
  `char` and a `byte` count. The guard of the public arguments lists the throwing overloads in `ba3d2d4b2`. The
  public API baseline, the remarks and the localization guide follow, A2 above now says it was narrowed there, and the
  version moves to `1.0.0-preview.58` for the changed public surface, with the packages repacked into
  `artifacts/packages`.
- **2**, minor. `StanzaPinGuardTests` was inconclusive whenever `docs/rules` was absent, which hid drift when the
  checkout had supplied the analyzers but its rule pages had moved. Fixed in `a3681ff3b`: the checkout counts as
  absent only when the analyzer project is missing, the condition `Directory.Build.props` uses to drop the analyzer
  reference, and a missing rule folder fails the guard otherwise. The remarks of the class and the row of the guards
  readme say so.
- **3**, minor. `docs/EditorSharingGuide.md` named `ZA0404` (directive block padding) for the closing `#endif` that
  names its condition. Fixed in `79a5271f2`: the rule is `ZA0406`. The sample shape of the guide, which `ZA0402`
  now flags, is left to the owner formatting pass, as the review noted.
- **4**, nit. The exception documentation of `DocumentFileOperationMessages.NoReasonFormat` named only the index
  check. Fixed in `dd8af52c1`: it also names the format specifier that the name of an outcome rejects.
- **5**, nit. The findings-file guard did not read `ConfigureAwait.globalconfig`, the css, svg and manifest files,
  `LICENSE` or a `.cs` file outside the five source folders, and it read the ignored local files of `.vscode`.
  Fixed in `6e2e1f011`: the globalconfig is a hash-comment file of the comment scans, the other kinds join the scan
  for the name, `.vscode` is skipped, and the summary of `FilesContaining` is reworded. No `.cs` file sits outside
  the five folders today, so that walk guards the future only.
- **6**, minor (found by the test run). `RestartStartedByACanceledRequest_StillCompletesAndReopensTheDocument` asserted
  the `Ready` state at once after the second `didOpen`. Not a product bug: the coordinator sets `Starting`, replays the
  tracked documents, and only then settles the start and publishes `Ready`, so that the provider never reports ready
  while documents the replay owes are missing on the server. A reopen that is visible on the client before the state
  changes is the intended order. Fixed in `d88a5f3db`: the test polls with `TestPolling.ForConditionAsync` for `Ready`.

## 2026-11-22 (fourth review): eca0bdf98..8bd9f4f4b

- **1**, should-fix. The conversion half of `ThemeSemanticTokenStyleResolver` was a copy of the one in
  `TextMateThemeStyleResolver`: the decoration fields, the brush cache and the conversion. Fixed in `942442657`: the
  public `TextRunStyleCache` of `Nickelony.CodeKit.Editor.{Engine}` converts a color and four traits to a
  `TextRunStyle` once, and both resolvers call it, for WPF and Avalonia. `15050116f` renames its key type to a word of the
  vocabulary table. Tests pin the sharing, the decorations by location and the frozen WPF values.
- **2**, should-fix. The summary of `DocumentColorControllerOptions.PresentationProvider` said that `null` means no
  presentations, but `null` asks the color provider when it implements `IColorPresentationProvider`. Fixed in
  `cbcf5308c`. A host whose color provider implements the interface still cannot disable the presentations through
  the options; nothing asks for that, so it stays.
- **3**, should-fix (test). The wheel zoom tests called the `TryZoomWheel` seam only. Fixed in `0190d5336`: Avalonia
  raises a synthesized `PointerWheelEventArgs` with Control, and WPF raises a `PreviewMouseWheel` while the Control key
  state of the test thread is set, which marks the test inconclusive where the session cannot set it. Each checks
  `Handled` and the font size with `IsEnabled` off and on.
- **4**, nit. The remark claimed that the resolver draws many tokens without allocating. Fixed in `942442657`: it says
  that equal styles share one brush and one decoration collection. Not changed: a cache of the neutral style by token
  type, modifiers and language, because no benchmark shows that the walk over the rules matters.
- **5**, nit. The resolver tests counted decorations without checking which ones. Fixed in `b4f591f30`: they assert
  the location of each decoration, that tokens with equal traits share one collection even when their colors differ,
  and, on WPF, that the collections are frozen.
- **6**, nit. The sample created a resolver for each theme. Fixed in `e10bbb3a1`: it keeps one resolver and assigns its
  `Styles`.
- **7**, nit. Docs and metadata that the dependency change left behind. Fixed in `4f39705ae` and `cbcf5308c`: the
  namespaces column of the import map, the descriptions and tags of both language-feature packages, the Themes readme
  and the remarks of `IColorPresentationProvider`.
- **8**, nit. New `///` blocks that Stanza lays out (`ZA0901`, `ZA0054`). Fixed in `942442657`, `cbcf5308c`,
  `4f39705ae` and `9f7961d2c`: only the lines the branch wrote were re-wrapped, and the directive padding and the
  existing code were left alone.
- **Consumer report.** `TextMateHighlightingSession` lost the tokens of the first line for good when the text of an empty
  document was replaced right after `Start`; TombIDE worked around it by starting the session with the first text.
  TextMateSharp stores the tokens of a line and marks it valid without checking that the line was invalidated after its
  text was read, so a change during the tokenization of the empty first line left it valid with the tokens of the empty
  text, and nothing queued it again. Fixed in `b82a22a4f`: the line list counts the document changes and the oldest
  generation each thread read a line at, and the session invalidates the lines of a published token change again when a
  change landed in between. A test starts a session on an empty document and replaces or inserts the text a hundred
  times in each engine, and it fails against the old code in the first rounds.
- **Version.** `80d357f1d` versions the packages `1.0.0-preview.61`, because the public surface and the session changed.

## 2026-11-23 (consumer report): 76cf15968..HEAD

Gaps that the TombIDE consumer found, and what became of each.

- **C1**, should-fix. A Tab or Enter pressed after the completion list opened and before it selected its best match
  closed the list, inserted nothing and swallowed the key. The presenter selects the initial item in a job it posts
  after the popup opens, and the Avalonia list posts its own best-match selection at the loaded priority, so the
  input handler found no selected item. Fixed in `f54a583d5`: the handler selects the best match first (the
  Avalonia seam runs the pending jobs of the list), and a list with nothing to insert closes and leaves the key to
  the editor. A test in each engine presses the key right after the popup opened, for a list with a best match
  and for one without. The headless key pipeline of Avalonia runs the posted work before it raises the key, so
  that test raises the key on the text area itself.
- **C2**, should-fix. The context menu that `CommandSurfaceEmitter.CreateContextMenu` returned in WPF was a private
  subclass, and WPF looks up an implicit style by the exact type, so a host style for `ContextMenu` never
  applied. Fixed in `45e27e96e`: the subclass asks for the style of its base by reference. The Avalonia emitter
  already returns a plain `ContextMenu`. A test puts an implicit style into the owner and checks the opened menu in
  each engine.
- **C3**, should-fix. Text blocks of the library templates and rows inherited their foreground, which an implicit
  `TextBlock` style of the host with a foreground setter overrides, so a selected row or a toggle glyph drew in
  the color of the host. Fixed in `4a04ba125` (quick pick rows), `e8285b09d` (find bar), `313ef9409` (review
  panel), `9e814756a` (tree list rows), `3becaa235` (message box message and WPF button labels), `f06ad8f22`
  (completion rows) and `73cc9eecd` (drag preview): each text block binds the foreground of the control or the row
  that holds it, so the states of that control reach the text. Each fix has a test that finds the text blocks
  which a host style would override: Avalonia installs a real host style, and WPF reads where each foreground comes
  from, because WPF applies an implicit style to template content only from the resources of the application, and
  an application that a test creates breaks the window activation of the tests after it. Not changed: the
  rename message of the tree list, the titles of the merge panel and the captions of the color picker, which take
  their color from a style that the control sets itself (WPF) or from a style class (Avalonia), and the tests did
  not probe them; a WPF template trigger on a text block loses to an implicit style too, so the one that remains is
  the expander of the tree list, which takes no implicit style instead.
- **C4**, should-fix. The `AttachWindow` hook of the AvalonDock presenter ran only for a window that the user
  floats, because AvalonDock raises its created event for no other. A floating panel that `RestorePanels` brought
  back never reached the hook, so the key bindings and the modeless keyboard interop of the host missed it. Fixed in
  `fd2f065b6`: the presenter reads the windows of the manager after a restore and after the layout of the manager
  changed, and hands each window without attachments to the hook, once. A test restores a layout with a floating
  panel and checks that the hook ran once for the restored window. The floating document windows that the
  presenter makes itself already reached the hook. The Dock presenter of Avalonia gets every window from the
  factory event, which the factory raises for each window it opens, so it was not changed.
- **C5**, nit (review of the TextMate race fix). The thread local of `TextMateDocumentLineList` was never disposed.
  Fixed in `db524c45a`: `Dispose` releases it under the lock that every read and every revalidation holds, so a
  tokenizer that is still inside a pass reads and reports without touching a released object. A test reads and
  revalidates after the dispose.
- **C6**, nit (review of the TextMate race fix). A keystroke during a long first tokenization invalidates the whole
  published batch again. Not changed: the batch is bounded by what the model published, and narrowing it to the
  lines that were read before the change would need the edit history, because the line indices shift with each edit.
- **C7**, flaky tests. `GetHoverAsync_RestartsAfterConsecutiveTimeoutsOnSameConnectionGeneration` failed under load
  at the base commit too (once in eight runs of the project with four copies running at once, and not in twenty
  runs of the test alone), so it is not new. The cause: a timer can fire before the due moment that the start and
  the timeout give, so the request that starts as soon as the timed-out one returns counted as one that waited
  during the timeout and the streak stayed below the threshold. Fixed in `4ea12e8f3`: the due moment never passes
  the clock when the timeout is recorded, and a test reads a clock that lags the timers by a millisecond and fails
  without the fix. The eight loaded runs after the fix passed, where six of eight failed before it on this branch.
  `TimeoutReset_FromASupersededGeneration_DoesNotClearTheActiveStreak` did not fail in any run.
- **C8**, should-fix. `EditorLayout.Open` with `isPreview` replaces the preview tab of the target group, so a host that
  opens a lookup into a new group beside its code (the "open to the side" pattern) first had to call `KeepOpen` on each
  preview tab of the code group, or the lookup replaced the code tab of the user. TombIDE did that before it moved
  the new tab with `MoveToNewGroup`. Fixed in `7049145e1`: `OpenBeside` makes the group beside another group and
  opens the document in it, with the same `tag`, `activate` and `isPreview` as `Open`, so no other group is
  touched. `Open` keeps its behavior. `EditorLayout` is engine-free, so the Dock and the AvalonDock adapters take
  the method as it is. Tests check that the preview tab of the code group stays, that a later preview of the new
  group replaces only its own preview tab, the activation, a document that another group shows already, a
  floating area and the rejected arguments.
- **C9**, should-fix. `EditorAvalonDockPresenter.AddPanel` placed a panel by side only, so a host that wanted panel B
  below panel A, or as a tab of the group of A, wrote AvalonDock layout text and handed it to `RestorePanels`. Fixed in
  `36ceb44c5`: a `DockedPanel` takes an `AnchorId` and a `Relation` (`DockedPanelRelationKind`: `Below`, `Above`,
  `Left`, `Right` or `TabbedWith`). A docked anchor gets the panel in its column or row, with a group that
  holds both panes where the column runs the other way. A hidden anchor counts while the pane it left is in the layout,
  and an auto-hidden anchor makes the panel auto-hide on the same edge. A panel whose anchor is absent, or floats
  (except for `TabbedWith`), stands on its side, and a restore places a panel that the saved text lacks beside its anchor.
  Not changed: the size of a panel that starts a new row or column with its anchor, because AvalonDock resets the size of
  the panes of a new group when it first lays the group out, so the two share the room equally, and the Dock adapter
  of Avalonia, which the host did not ask for.
- **Version.** `8416f1909` versions the packages `1.0.0-preview.62`, and `cad719b21` versions them `1.0.0-preview.63`.

## 2026-11-23 (checkpoint review): 76cf15968..bd81a6ff4

A read of the docking, message box, tree list and completion changes that the TombIDE consumer needed. The reviewer confirmed
B1, B2 and B4 with probe tests before they were fixed.

- **B1**, blocker. A panel placed by `AnchorId` replaced the pane of its anchor with a `LayoutPanel`. When the pane stood in a
  `LayoutAnchorablePaneGroup`, which AvalonDock creates whenever the user docks a panel beside another, the replace was
  a silent no-op, the anchor pane moved into a detached group, and neither panel stayed in the layout. Fixed in `8c33883db`: a
  pane group gets a group of its own kind, as the drop target of AvalonDock makes. Tests put the anchor in a pane group
  that stands in a row and in a column, for every relation, and check a restore of a layout that lacks the panel. The
  cross-orientation cases fail against the old code.
- **B2**, blocker. The WPF button label template drew a plain text block, so `"_Ja"` showed its underscore and the button
  answered no access key. Fixed in `8a601f02d`: the template uses an access text with the bound text and foreground. A
  test checks that the labels sit in access texts and that no plain text block shows an underscore. It does not read the
  drawn text, because an access text of a control that no window shows keeps the underscore in WPF too.
- **B3**, should-fix. The Avalonia tree list rows dropped the subscription that `Bind` returned for each label text
  block, and the Avalonia message text did the same, so a removed block stayed subscribed for the life of the row or the
  content. Fixed in `95064b554` (tree list) and `8a601f02d` (message text): the seam returns the subscription, and the
  owner disposes it when the block leaves. The WPF binding holds its source weakly, so it returns nothing. Tests drop a block
  and check that it is collectable; they fail without the fix.
- **B4**, should-fix. The lookup that lets a panel placed by side join the pane of another panel on its side included
  panels that an anchor placed, whose `Side` is only a fallback, so `outline` on the left became a tab of the bottom
  output pane. Fixed in `8c33883db`: the lookup skips anchored panels. A test fails against the old code.
- **B5**, should-fix. `ApplyPendingSelection` ran every dispatcher job at the loaded priority or above inside the Tab and
  Enter key handler. Fixed in `e269057b7`: the seam selects the first item of the list box, which the filtering list has
  filled already, and leaves the engine's selection job to run later, so the item can differ from the best match of the
  engine only in the moment before that job. It replaces the pump that the fix of **C1** added. A test queues a job,
  presses the key before the initial selection and checks that the job has not run; it fails against the old code.
- **B6**, nit. The `RestorePanels` remarks said a missing panel is added "at its own side". Fixed in `8c33883db`: they name
  the anchor case.
- **B7**, nit. The default panel size `250` stood in two files. Fixed in `8c33883db`: `DockedPanel.DefaultSize` is an
  internal constant that the property and the placement read.
- **B8**, nit. Repeated `OpenBeside` calls stack new groups. Not changed in behavior, because a host that keeps its group
  and opens later lookups through `Open` has no stacking, and an option would only restate that. Documented in `d87c3f0c1`: the
  remarks and the tabs guide say that every call makes a new group and that a host reuses the group of the first tab.
- **B9**, nit. The AvalonDock relation tests carried the `InteractiveWindow` category, which the build workflow deselects, and
  the WPF foreground tests read a value source that cannot see an access text. Fixed in `8c33883db`: the test host can
  leave its window hidden, so the relation tests, which read the layout model only, run in the workflow (30 tests of that
  project pass under the workflow filter, where none did), and the test that floats a panel keeps the category. The access
  key test of **B2** reads the visual tree, not the value source.
- **B10**, nit. The comment of `RequestAttemptRunner.RecordTimeout` stated the cap of the due moment unclearly. Fixed in
  `1514c3e4e`.
- **Version.** `0e47c11e6` versions the packages `1.0.0-preview.64`.
- **Test count.** The first full run of `preview.64` reported 27,732 passed against 28,704 for `bd81a6ff4`, with the same 110 skipped
  tests. The whole gap was one project: the test host of `Nickelony.CodeKit.Editor.Wpf.Tests` crashed in WPF
  (`UCEERR_RENDERTHREADFAILURE` in the render thread of a window of the test) after 325 of its 1,314 tests, which the summary
  line of `dotnet test` still shows as `Passed!`. The project passes all 1,314 tests alone and in a second full run, so the
  crash is the environment and not a change of this review: no category, filter or discovery change dropped a test. The second
  full run of `609466a9f` reported 28,721 passed, 0 failed, 110 skipped, and no aborted run. Against `bd81a6ff4` the differences
  are the 17 new tests (AvalonDock relation +12, Avalonia completion +2, tree list +1, message box +2); a flaky failure in the
  language-feature WPF suite of the baseline run did not recur. A run is read for the line `Test Run Aborted` as well as for
  the totals. No shipped code changed, so the packages stay `1.0.0-preview.64`.

## 2026-11-23 (phase 6 review of the TombIDE consumer): 7aa4e949a..bbcdbe37f

The three library gaps that the owner approved after the TombIDE phase 5 and phase 6 reviews, and the four nits of the phase 6 review
that touch this repository.

- **G1**, gap. No API answered which name of a known set is closest to what the user typed: `ApproximateMatcher` finds a typo inside a
  longer text and `FuzzyMatcher` scores a quick pick. Fixed in `6f64765c0`: `EditDistanceCalculator.TryCalculate` measures the optimal string
  alignment distance of two whole strings within a bound, and `NameSuggester` returns the one nearest name or a ranked list, with a bound
  derived from the length of the input. Tests compare the calculator with a full-table reference, and the case folding is the one of
  `ApproximateMatcher`.
- **G2**, gap (phase 5 review, #12). A host that opens ASCII-only game script files as Windows-1252 had to read the file a second time to
  choose the candidate encodings. Fixed in `34ec027e3`: `DocumentOpenOptions.SelectNoBomEncodings` takes the bytes of the read that the
  decode uses. A byte-order mark still decides the encoding, a missing path never calls it, and the list it returns is the candidate list of the
  document afterwards. Not changed: a reload does not call the function again, because the document keeps the candidates that the open chose. H1 and H2 of the checkpoint review below change the argument of the function and that reload.
- **G3**, gap. `TreeListView` drew only the glyph text of `IconGlyphs`. Fixed in `a89eab04f`: `IconFactory` takes the row and returns an
  `ImageSource`, an `IImage` or an element, and `IconGlyphs` stays the default for a row where the factory returns `null`.
- **#22**, nit. The Avalonia completion seam selected the first item when a key outran the list, not the best match. Fixed in `8bdd149f3`: the
  seam repeats the match quality of the list and picks the item that the list would pick. A test compares the two choices for nine words, so a
  change of the ranking of the list fails it.
- **#23**, nit. The access key test of the WPF message box never pressed the key. Fixed in `59641dddd`: a test shows the box in a window and
  processes the access key through `AccessKeyManager`.
- **#24**, nit. The tree list label subscriptions relied on the index of the text block. Fixed in `01c9ae51e`: a subscription is kept by its
  text block, and a test shrinks and grows a label in the WPF and the Avalonia view.
- **#25**, nit. The placement beside an anchor in a pane group nests a group of the same kind. Not changed: a group of the other orientation is
  the only nesting that a placement makes, a group of the same orientation takes the pane directly, and AvalonDock has no collapse call to make.
  Pinned in `5fbc17c76`: a test places panels one by one and checks that no group holds one child or sits in a group of its own orientation.
- **Not done.** A restore from the recycle bin needs the native `IFileTrash`, which no package here wraps. It stays a known gap.
- **Version.** `bbcdbe37f` versions the packages `1.0.0-preview.65`.
- **Test count.** The full run of the solution after the last change of code reported 28,845 passed, 0 failed and 110 skipped tests in 102 test projects,
  and no run was aborted. A run of the `AvalonDockPanelRelationTests` class alone aborts the test host with a cross-thread error of a WPF
  window, with or without the new test, while the project passes whole.

## 2026-11-23 (checkpoint review of the phase 6 gaps): 7aa4e949a..45d22fc97

A read of G1 to G3 and #22 to #25 before TombIDE takes `1.0.0-preview.65`. No blocker. The reviewer ran the FuzzyMatching,
TreeList WPF and Avalonia, and encoding-selection tests (all pass) and probed `EditDistanceCalculator` against a full-table
reference with 200,000 random pairs and every bound from 0 to 7 (no mismatch), and `CaseFolding` against
`OrdinalIgnoreCase` for every BMP unit (no mismatch).

- **H1**, should-fix. `SelectNoBomEncodings` (`DocumentOpen.cs:117`) receives the bytes and not the path, so a policy that
  depends on the kind of file cannot live in shared options. TombIDE opens an ASCII-only game script as Windows-1252 and
  any other file with `[Utf8, Windows1252]` (`DocumentSession.OpenOptionsFor`, `IsGameScript(path)`). The session-wide
  options that `DocumentDraftRestorer`, `WorkspaceEditApplier` and `DocumentHistoryTracker` use to open files themselves
  cannot carry that rule: a selector there would also turn an ASCII-only `.lua` file into Windows-1252, so the host keeps
  its own pre-open of closed scripts. The selector helps only inside a per-call closure over the path. While the member is
  unshipped, pass a context, such as a `readonly record struct` with the `DocumentUri` and the bytes, which can also grow
  later without breaking hosts.
  Fixed in `b198dacd5`: `DocumentOpenOptions.SelectNoBomEncodings` is a `Func<DocumentEncodingContext,
  IReadOnlyList<TextEncoding>?>?`, and `DocumentEncodingContext` is a `readonly record struct` of the `DocumentUri` and the
  bytes as a `ReadOnlyMemory<byte>`. A test applies a path rule, an ASCII-only `.txt` file as Windows-1252 and a `.lua` file
  with the default candidates, in one set of shared options. The guide and the remarks say so.
- **H2**, should-fix. A reload decodes with the list the open chose (`DocumentReloader.cs:247`), as the batch says. Scenario: an
  ASCII-only script opens as `[Windows1252]`, then a checkout rewrites it as UTF-8 with `C3 A9`. The watcher reload shows the
  two characters `A-tilde` and `copyright` with no failure, because Windows-1252 maps both bytes, and the next accent the user
  types is saved as one Windows-1252 byte, so the file mixes two encodings. Under the default candidates the reload would
  have read UTF-8. TombIDE has the same gap today through `OpenOptionsFor`, so this is not a regression for it, but the
  library now owns the contract. Keep the selector with the document and run it again on a reload that names no encoding,
  unless a commit or save-as has already restricted the candidates.
  Fixed in `b198dacd5`: the document keeps the selector. A reload that names no encoding and a conflict resolution that
  adopts the disk call it again with the bytes they read, so an ASCII file that opened as Windows-1252 and is rewritten as
  UTF-8 reloads as UTF-8; a test pins that, and one more pins the same rewrite through a conflict resolution. A reload with
  an encoding, and a commit or a save-as in another encoding, make that encoding the only candidate and end the use of the
  function; tests pin both, and one pins that an unchanged file never calls it. A conflict resolution calls the function
  again as a reload does, because keeping the list that the open chose was the cause of the wrong decode; a test shows that
  an ASCII rewrite keeps Windows-1252 for a later save, which is the test that H3 asked for.
- **H3**, nit. The remarks of `SelectNoBomEncodings` (`DocumentOpen.cs:100`) say that a throwing function fails the open with the
  `LoadFailed` code. The catch in `DocumentOpener.cs:313-327` classifies the exception instead. An
  `UnauthorizedAccessException` reports `AccessDenied`, a `DecoderFallbackException` reports `InvalidEncoding`, and an
  `OperationCanceledException` makes the outcome `Canceled`. So a selector that reads a sidecar file and is denied reports a
  permission problem with the script. Wrap the call and report `LoadFailed`, or document the classification. Also, no test
  covers the claim that conflict resolution keeps the chosen list. The code path (`DocumentPersister.cs:294`) reads
  `document.NoBomEncodings`, so it holds by reading, but nothing pins it.
  Fixed in `b198dacd5`: the contract is that a function that throws, and a list that is empty or names an encoding twice,
  fail the operation with the failure code of its failed read, `LoadFailed` for an open and `ReadFailed` for a reload or a
  conflict resolution, never `AccessDenied` or `InvalidEncoding`, which describe the file. An `OperationCanceledException`
  cancels the operation instead of failing it. The remarks and the guide say so, and tests cover an open, a reload and a
  conflict resolution with an access error, a decoder error, a plain exception and a cancellation.
- **H4**, should-fix. `IconFactory` runs for every visible row on every `Refresh` (`TreeListView.Common.cs:386`). That
  happens on each scroll event, wheel step, focus change, controller state change and drag auto-scroll tick. For an element
  icon, the contract (`TreeListView.Common.cs:223-225`) requires a new element on every call. With 40 visible rows, one wheel
  step therefore creates 40 elements and lays them out again. A host that caches one element per key, as the remarks tell it
  to do for images, throws "already a child of another Visual" as soon as a scroll moves a row to another slot, because
  slot 0 takes the element before slot 1 releases it. Image icons are fine. Either call the factory only when a slot gets a
  different row key or `IconKey`, clearing that memory when `IconFactory` is set, or take a data template for host-drawn
  icons instead of elements. TombIDE does not set `IconFactory` yet.
  Fixed in `4a1edcbe8`: a row that stays on screen keeps its icon, in its place or in the place it moves to, and the factory
  runs again for a row that comes into view or whose key, kind, expansion or icon key changes. Setting `IconFactory` or
  `IconGlyphs` asks again for every visible row. A place that stops showing an element lets go of it before another place
  shows it, so a host that caches one element per key no longer throws when a row moves. The expansion is part of the
  identity because a folder icon follows it, which the finding did not name. The remarks, the guide and the two readmes no
  longer ask for a new element per call. Tests in WPF and Avalonia count the calls for a refresh, a wheel step and an expanding
  folder, and move a cached element between places; the last one throws in Avalonia against the old code, but WPF accepts
  that sequence, so its test pins the content and the visual parent of each place, and the call counts are what fail in WPF.
- **H5**, nit. `Clear` (`TreeListRowElement.Common.cs:156`) keeps `_iconContent` and `IconPart.Content` on a slot that
  `Refresh` hides (`TreeListView.Common.cs:392-396`). A hidden slot therefore keeps the image or element of the host alive
  until it is reused, and an element there still has its parent if the host returns it again. Reset the icon content to
  `string.Empty` in `Clear`.
  Fixed in `4a1edcbe8`: `Clear` takes the icon content off the place, and a test checks that the presenter holds nothing
  afterwards.
- **H6**, nit. Two statements in `EditDistanceCalculator` are wrong or incomplete. The remarks (`EditDistanceCalculator.cs:22-23`)
  say that swapping the two halves of a surrogate pair costs two substitutions. It costs 1, as the test
  `TryCalculate_SwapOfTheHalvesOfASurrogatePair_CountsAsOneSwapOfUnits` and the guide say, and a probe returns 1. The
  `comparison` parameter names `OrdinalIgnoreCase` without saying that it differs from `string.Equals` above the BMP: on .NET 8,
  `TryCalculate("\U00010400", "\U00010428", 0, OrdinalIgnoreCase, out _)` is `false` while `string.Equals` with the same
  comparison is `true`. A test pins this behavior, so state it on the parameter, which now reads as the BCL comparison.
  Fixed in `146c41940`: the remarks say that the swap costs 1, and the `comparison` parameter and the guide say that
  `OrdinalIgnoreCase` folds each UTF-16 unit on its own, so U+10400 and U+10428 are one substitution apart although
  `string.Equals` reports them as equal.
- **H7**, nit. `NameSuggester` removes duplicates with `StringComparer.Ordinal` whatever the comparison is (`NameSuggester.cs:87`,
  `162`). Under `OrdinalIgnoreCase`, `TryFindNearest("foo", ["Foo", "FOO"], ...)` returns `false` because both are exact
  matches, and `Suggest("fo", ["Foo", "foo", "FOO"], ...)` fills all three slots with one name. The guide states this, but
  the XML docs (`NameSuggester.cs:44`, `121`) say only that "a repeated name counts once". For a case-insensitive script
  language whose command list merges two sources with different casing, the "did you mean" disappears. Use
  `StringComparer.FromComparison(comparison)`, or qualify the XML doc.
  Fixed in `146c41940`: both methods remove duplicates with `StringComparer.FromComparison(comparison)`, so names that are
  equal under the comparison count once and the first spelling wins. The two tests of the finding are there, and the two
  older tests that expected a tie and three slots now expect one name.
- **H8**, nit. Three tests pin less than their entries claim:
  - The #24 test `ALabelThatShrinksAndGrowsAgain_StillFollowsTheForegroundOfTheRowInEveryBlock` passes against the old
    index-keyed list too. By reading, the old code added one entry for each new block and released the entries from
    `needed` after the removal, so the indexes stayed aligned. The change is a robustness refactor and the test is a fair
    behavior test, but it is not a regression test.
    Fixed in `1b22bab50`: a new Avalonia test starts from a label panel that the template has filled first, so the index of a
    block is not the index of its subscription, and it fails against the index-based list; it was run with the fix reverted.
    The old test stays as a behavior test. WPF has no subscription to leak, because its binding is weak, so the test is
    Avalonia only.
  - The #23 test carries `TestCategories.InteractiveWindow` (`MessageBoxContentTests.cs:143`), which the build workflow
    deselects (B9), so CI never presses the access key. Check whether the hidden-window host registers access keys, or
    record that the test runs only locally.
    Fixed in `1b22bab50`: a second test presses the key over a message-only `HwndSource`, which registers the access keys of
    the box without a shown window, so it carries no `InteractiveWindow` category. It passes here, on a session with a
    desktop. Whether a headless runner can create the message-only window was not tried, and the test needs the category back
    where it cannot.
  - The #22 key tests create every item with the same priority, so the priority tie-break of `FindBestMatch`
    (`CompletionSeam.cs:139`, Avalonia) is never compared with the list. Add one data row with items of equal quality and
    different priorities.
    Fixed in `1b22bab50`: seven rows give items the same match quality and different priorities, or a lower quality and a
    higher priority. The test compares the item that an early key inserts with the item that the list selects, and it fails
    when the seam breaks the priority tie.
- **Verdict.** TombIDE can take `preview.65` as-is. No existing call changes behavior: `Bind` is internal, an `IconGlyphs`
  host draws the same text, and the new options default to `null`. It should not build on `SelectNoBomEncodings` until H1
  settles the delegate's shape, because that fix changes its signature.
- **Outcome.** All eight findings are fixed. The delegate changed its shape as the verdict asked, so TombIDE builds on `1.0.0-preview.66`, which
  carries the context, and not on `preview.65`.
- **Version.** `f05eef474` versions the packages `1.0.0-preview.66`.
- **Test count.** The full run of the solution after the last change of code reported 28,883 passed, 0 failed and 110 skipped tests in 102 test projects,
  and no run was aborted. One earlier full run failed `Typing_OverALongList_RealizesOnlyTheVisibleRows` of the WPF quick pick, which waits for the dispatcher for
  15 seconds and timed out under the load of the whole run; it passes alone and in the next full run, and nothing it reads changed.

## 2026-11-23 (verification of the checkpoint fixes): 1cecfe37b..bbdaf9faf

A read of the fixes of H1 to H8 and a run of the affected tests before TombIDE takes `1.0.0-preview.66`. The CodeKit.Documents, TreeList
WPF and Avalonia, FuzzyMatching, LanguageFeatures Avalonia, MessageBox WPF and Repository tests pass (954, 130, 151, 245, 1,080, 185 and
293 passed, 3 skipped, none failed). In a probe worktree with the fixes reverted, the three new call-count tests of H4 fail in WPF, they and
the cached-element test fail in Avalonia, the new #24 test fails in Avalonia, and the three new H7 tests fail. The #23 test runs under the
filter of the build workflow. The #22 rows were not run against a seam without the tie-break, because the output path of that test project
in the probe worktree is longer than the Windows path limit; by reading, the first row (`print` at 0 and `printf` at 5, both prefixes of
`pri`) makes the list select `printf` and such a seam insert `print`, so the test fails there.

- **H1 to H3**, verified, with J1 below. Every decode of a read goes through `StampedFileWorker.DecodeContent`: the open, a reload without
  an encoding and a resolution with the disk call the selector, and a reload with an encoding does not. A selector failure is built inside
  the worker with the code of the operation, so no path reaches `ClassifyReadFailure`. An `OperationCanceledException` reaches the catch
  of the open and the new catches of the reload and the resolution, which return `Canceled` as the other early returns of those methods do.
  The selector is read outside the lock only under the disk gate, as `NoBomEncodings` is, and `RestrictNoBomEncodings` replaces the list
  and drops the selector together under the lock.
- **H4 and H5**, verified. The identity is unique among the visible rows, because a loading, error or placeholder row carries the key of
  its parent and `Kind` tells it apart. The hidden places are cleared first, and every place whose next icon differs lets go of its icon
  before any place binds, so an Avalonia `ContentPresenter`, which swaps its child as soon as the content changes, never takes a control
  that another place still holds. A refresh while the Avalonia view is detached from the logical tree was not probed.
- **H6 to H8**, verified as the entries state them.
- **J1**, should-fix. The selector now runs again on each reload, but a commit in the encoding that the selector chose keeps it
  (`LogicalDocument.cs:167` restricts only when the encoding changes), and the document keeps `options.NoBomEncodings` as the fallback,
  not the chosen list (`DocumentOpener.cs:301`). With the selector of the guide (`DocumentStoreFileSystemGuide.md:180`) and the default
  `NoBomEncodings` of `[Utf8]`, the store cannot reload a file that it wrote itself. Scenario: an ASCII-only script opens as Windows-1252,
  the user types an accent and commits (`63 61 66 E9`), and another editor appends a line. The watcher reload calls the selector, which
  returns `null` for the non-ASCII bytes, `[Utf8]` rejects `E9`, and the reload fails with `ReadFailed` and `InvalidEncoding`; a
  resolution with the disk fails the same way. Under `preview.65` the document kept `[Windows1252]` and reloaded. A probe test confirmed
  the failure. TombIDE is not affected, because its shared fallback is `[Utf8, Windows1252]`; there the residual case is a Windows-1252
  file whose accented bytes happen to form valid UTF-8, which now reloads as UTF-8. Either add the encoding that the document last decoded
  or wrote to the fallback when the selector returns `null`, or state in the remarks and the guide that `NoBomEncodings` must hold every
  encoding the selector can return, and set it in the example.
  Fixed in `2c4c878b5`: a read of the document that names no encoding, and a conflict resolution that adopts the disk, add the no-BOM
  encoding that the baseline last decoded or wrote to the end of the candidates when the selector's list or the fallback lacks it. The
  scenario of the finding is a test: an ASCII file opens as Windows-1252, an accent typed and committed gives `63 61 66 E9`, another
  editor appends a line, and the reload and the resolution with the disk both succeed; the reload test fails against the old code.
  The remarks of `SelectNoBomEncodings` and the guide say so.
- **J2**, nit. The remarks of `IconFactory` (`TreeListView.Common.cs:231`) and the guide (`TreeListGuide.md:238`) say that a host may
  cache an element "per key", right after the sentence that caches an image by its icon key. An element cached per icon key is returned
  for two visible rows of the same kind, such as two folders, so the second place takes it from the first: Avalonia throws as H4 described,
  and WPF moves it, so the first folder shows no icon. Say per row key (`TreeListRow.Key`).
  Fixed in `74c2e6701`: the remarks and the guide say that a host caches one frozen image for each icon key and, for an element, one
  element for each row key, never for each icon key, because two visible rows of one kind share an icon key and an element has one place.
- **J3**, nit. `_icons` (`TreeListView.Common.cs:108`, `357-385`) only grows and is never cleared, so after the visible rows shrink, and
  after `Dispose`, the view still references the images and elements of rows that are gone, which H5 removed from the places. Clear the
  entries from `rows.Count` on, or keep the array local to the draw.
  Fixed in `74c2e6701`: the view clears the entries of `_icons` from `rows.Count` on after each draw and drops the array when it is
  disposed.
- **J4**, nit. The remarks of `SelectNoBomEncodings` (`DocumentOpen.cs:98`) say that the function runs on the thread that completes the
  read, but not that opens, reloads and resolutions of different documents call it at the same time. A host that caches in a plain
  `Dictionary` inside the function races. State that it must be safe to call from several threads.
  Fixed in `2c4c878b5`: the remarks of `SelectNoBomEncodings` and the guide say that opens, reloads and resolutions of different
  documents call it at the same time, so it must be safe to call from several threads.
- **J5**, nit. `TreeListViewTests.cs:846`, added in `4a1edcbe8`, raises the Stanza warning ZA0001 (no blank line before the multi-line
  `Assert.IsTrue`).
  Fixed in `74c2e6701`: a blank line stands before the multi-line assert.
- **Verdict.** TombIDE can adopt `preview.66` as-is. Its session options already pass `[Utf8, Windows1252]` with the selector, so J1 does
  not reach it; a host that keeps the default `[Utf8]` fallback should wait for J1. J2 to J5 change no behavior that TombIDE uses.

## 2026-11-23 (preview.67 batch): 9cc723da8..HEAD

The fixes of J1 to J5 above, and the upstream items that the visual audit of the TombIDE studio found. The audit is the list of the
studio's own defects, so this section records only what changed in the packages.

- **Color map**, `ea0b5a121`. `EditorColorMap` maps 35 more keys of a Visual Studio Code theme onto keys of the language features and of
  the Markdown renderer: `breadcrumb.*`, `editorStickyScroll.background`, `editorHoverWidget.*`, `editorSuggestWidget.*`,
  `editorActionList.*`, `textLink.foreground`, `textCodeBlock.background`, the word highlights, the inlay hint, the inline value, the ghost
  text and the code lens. `EditorThemeColorApplier` finds a name in `EditorResourceKeys`, then in the holders of the two sibling packages when
  the application ships them, which it finds by name because those packages reference it. `tab.*` stays unmapped on purpose. The Dark and
  Light defaults of each entry equal the theme files of its package, which the parity guard now reads for every owning package.
- **Find bar**, `23d64b455`. The default template follows the VS Code find widget in WPF and in Avalonia: a chevron column over two rows, flat
  input frames with the border of the box at rest and the focus border while the keyboard is in the box, and the three match switches
  inside the query box and the preserve-case switch inside the replace box. Buttons have no border until they are on or focused.
  The icons are twelve geometry keys drawn as strokes in the foreground of the button. `FindBarToggleBorderBrushChecked`,
  `FindBarInputBorderBrushFocused` and `FindBarButtonBorderBrushFocused` are new, the checked background is a translucent accent, and the input
  border is transparent at rest in Light and Dark. The WPF `InputBox` style now has `BasedOn` and a flat template. The three caption
  options of `FindBarLabels` are deleted, because the buttons show icons, and the part guard allows the three part names that the flat text
  box needs under the names of the framework. `Focused` joins the state words of the key vocabulary.
- **Document tab**, `baed7dd18`. The WPF tab template has four opt-in keys, and the default look is unchanged: a stripe of zero height, a
  transparent look and no inset. The stripe and the inset have one value in every variant and live in `Generic.xaml`. The Avalonia dock
  adapter has no tab template of its own, so the keys exist for WPF only.
- **Small items**, `8aef13b9e`. The WPF breadcrumb menu shows its scroll bar only on overflow (Avalonia already did, and now says so). The
  description and the kind of a completion row keep 12 pixels clear of the right edge. `TreeListRowElementExpanderFontSize` sizes the
  expander triangle, and `TreeListRowElementReadOnlyFontStyle` switches the italic of read-only rows off.
- **Optional items**, `51d61e3cf`. `BreadcrumbBar.IconFactory` puts an icon before the name of a segment and of each entry of a sibling list.
  The default set of kind and severity icons is not built: TombIDE draws its own, and a set needs a theme-aware element in WPF and in Avalonia
  that is worth designing apart from this batch.
- **Version.** `267dedb36` versions the packages `1.0.0-preview.67`.
- **Test count.** The full run of the solution after the last change of code reported 28,940 passed, 0 failed and 110 skipped tests in 102
  test projects, and no run was aborted. An earlier full run of the same tree aborted when a WPF test host lost its render thread
  (`UCEERR_RENDERTHREADFAILURE`) and failed `Soak_FolderOperationsOverTrackedFiles_LeaveEveryTrackedDocumentAgreeingWithItsFile` with seed
  1573429609; the soak passed fifteen runs of its own class afterwards, and nothing that the batch changed reads a stamp or a folder move.

## 2026-11-23 (checkpoint review of the preview.67 batch): 9cc723da8..9c361aaba

A read of J1 to J5 and of the B1 to B5 items before TombIDE takes `1.0.0-preview.67`. No blocker. The reviewer ran the Repository guard
(293 passed), Documents (956 passed, 3 skipped), the AvalonDock dock (88), Themes (66), Editor WPF (1,327 passed, 2 skipped) and Avalonia
(1,320), LanguageFeatures WPF (1,094) and Avalonia (1,084), Markdown WPF (275) and Avalonia (255), and TreeList WPF (132) and Avalonia (153)
test projects, with no failure and no aborted host. The soak failure did not reproduce: 20 runs of
`Soak_FolderOperationsOverTrackedFiles_LeaveEveryTrackedDocumentAgreeingWithItsFile` alone and 8 runs of the soak class four at a time,
all with `NICKELONY_SOAK_SEED=1573429609`, passed. The seed fixes the operation scripts but not the interleaving, and the tree keeps no log
of the failed run, so the failure stays unexplained. `UCEERR_RENDERTHREADFAILURE` did not recur either.

Held by reading or by a probe: J1 appends the last encoding after the chosen candidates, so a UTF-8 rewrite still decodes as UTF-8 and the
H2 tests pass; a reload with an encoding, or a commit or save-as in another encoding, restricts the candidates to that encoding, which is
then also `LastNoBomEncoding`, so the preview.66 rules are unchanged. J3 clears `_icons` from `rows.Count` on and drops it on `Dispose`.
The import guard now fails a mapped key that no holder or two holders declare, and it compares the Dark and Light values with the theme
files of the owning package in WPF and in Avalonia, so a renamed key cannot be skipped silently. The new find bar keys are in the WPF Light, Dark
and Classic files and the Avalonia Light, Dark and HighContrast dictionaries, and HighContrast and Classic keep an opaque input border.
The trigger order matches in WPF and in Avalonia (checked beats hover, the focus border beats the checked border). The find bar parts still get
their automation names and tooltips from `Labels` in code (`FindBar.cs:144` in WPF, `:131` in Avalonia), so deleting the captions removes
no name. A probe showed that `BasedOn="{StaticResource {x:Type TextBox}}"` in the theme dictionary resolves to the system style, not to an
implicit `TextBox` style of the host: a host style with `Height` 24 and a red background left the query box 22 high and white. The tab
accent keys default to a zero thickness and transparent brushes, and the `MultiDataTrigger` stands after the `IsSelected` trigger, so the
dimmed brush wins while `LayoutDocument.IsActive` is false.

- **K1**, should-fix. B1 writes 35 more keys into the dictionary the host passes, and `EditorColorMap.Resolve`
  (`EditorColorMap.cs:175`) fills every key that the theme file leaves out with the Dark or Light default of the package. As a result,
  `Apply` now replaces every popup, breadcrumb and Markdown color that a host set in a merged dictionary of the same resources, even
  for a theme that names none of those colors. TombIDE passes `Application.Resources` (`EditorThemeService.cs:180`) and maps those keys
  to its DarkUI palette in a merged dictionary (`NickelonyThemeBridge.xaml:95-120`). Those entries are now dead while a theme is
  applied.

  Two scenarios show the change. With the Black palette and a theme without `editorSuggestWidget.*`, the completion popup, its tooltip
  and the code action menu turn `#252526` instead of `Color_Background`. With a Light editor theme on a Dark palette, the breadcrumb
  menu, the hover and any Markdown that the host renders outside an editor turn light, because the writes are application-wide.

  Record this as a visible change for hosts. Also consider writing a sibling key only when the file names one of its sources, or put
  the sibling holders behind an option, so a host bridge keeps the surfaces that the theme does not describe.
  Fixed in `e56300847`: `EditorColorMap` marks the 35 keys beside the editor as written only when named. `ColorThemeReader` leaves one of
  them out of `ColorTheme.Colors` when the file sets none of its sources, so `EditorThemeColorApplier.Apply` never touches it, and a host's own
  breadcrumb, popup, hover and Markdown brushes stay. A theme that names `editor.background` still writes `BreadcrumbBarBackground` and
  `StickyScrollStripBackground`, which list it as a source. The keys of the editor itself keep their Dark and Light defaults. A handle
  that is disposed before the next `Apply` puts the host's value back under a key that the next theme does not name, and the doc comments of
  the applier, `ColorTheme`, the Themes README and the theming guide say so. Tests: the reader leaves the keys out for a file without their
  sources, and the applier keeps a host brush, changes it for a theme that names it and returns it for a theme that does not.
- **K2**, should-fix. With an `IconFactory`, the content of a segment button becomes a `StackPanel` of the icon and the name
  (`BreadcrumbBar.Common.cs:278-306`). Before, it was the name string. WPF derives the automation name of a button from string or
  `TextBlock` content only, so the segment loses its name: a probe button with that content reports an empty name where the string
  button reports `first`. Avalonia was not probed. The entries of the list set `AutomationProperties.Name` themselves, but the
  segments do not. Set it to `symbol.Name` in `CreateSegment` (`:326` creates the button), and assert it in
  `IconFactory_ForASymbol_ShowsTheIconBeforeTheNameOfItsSegmentAndInItsEntryOfTheList` (`BreadcrumbBarTests.cs:323`).
  Fixed in `150e832f1`: `CreateSegment` sets `AutomationProperties.Name` to `symbol.Name` in WPF and in Avalonia, and the icon test asserts it
  with and without a factory.
- **K3**, should-fix. `TreeListRowElementExpanderFontSize` changes the default look. Before, the triangle inherited the row font
  (`Style="{x:Null}"` stops implicit styles). Its size is now a fixed 14 (`TreeListRowElement.xaml:14`, `.axaml:46`). In WPF the default
  grows from the 12 of the system font. A host such as DarkUI, which sets 11, sees a larger chevron. A host with a large tree font now
  sees a smaller one, because the triangle no longer follows the row font. Avalonia under Fluent keeps 14 unless the host sets a font
  size. The batch section and the guide present the key as opt-in. Record it as a default change of the TreeList packages. Also say
  that the place is a fixed `ExpanderWidth` of 16 (`TreeListRowElement.Common.cs:80`), so a size much above that clips the glyph.
  Fixed in `a14173957`: the key is an opt-in override again and the theme files no longer define it, so the triangle follows the font of the row as
  in `preview.66`. The row element sets the size from the key only when the key resolves, and clears it again when the key goes. The place of
  the triangle is `Math.Max(16, Math.Ceiling(size))`, where the size is the key or the font of the list. It travels in
  `TreeListViewLayout.ExpanderWidth`, so the hit area of the triangle, the drop line, the rename box and the compact label hit test follow it.
  The guard gets one row for an undefined key.
- **K4**, should-fix (documentation). J1 holds only while the document stays open. The guide example
  (`DocumentStoreFileSystemGuide.md:176-186`) keeps the default `[Utf8]` fallback. Scenario: an ASCII script opens as Windows-1252 and
  `cafe` with an accent is committed as `63 61 66 E9`. After the document is closed, reopening the file fails with `InvalidEncoding`,
  because the selector returns `null` for non-ASCII bytes. The same happens when `DocumentDraftRestorer`, `WorkspaceEditApplier` or
  `DocumentHistoryTracker` opens the file with the session options. The remarks (`DocumentOpen.cs:107-112`) say that the store reads
  back what it wrote, without that limit. Set `NoBomEncodings = [TextEncoding.Utf8, TextEncoding.Windows1252]` in the example, or say
  that the guarantee ends when the document closes. TombIDE already passes both encodings.
  Fixed in `0ab535827`: no small code change makes the reopen work, because the selector is the only way to name the encoding and it returns
  `null` for the bytes. The remarks of `SelectNoBomEncodings` and the guide say that the guarantee ends with the document and that
  `NoBomEncodings` must list every encoding the selector can return for a file that the store reopens, and the guide example lists
  `[Utf8, Windows1252]`. Two tests pin the failure with the default list and the reopen with both listed.
- **K5**, nit. WPF and Avalonia show the focus border of the find bar buttons on different triggers. WPF uses `IsKeyboardFocused`
  (`FindBar.xaml:129`, `:166`) and Avalonia uses `:focus-visible` (`FindBar.axaml:334`, `:378`). A switch keeps the focus after a mouse
  click, because nothing hands it back to the query box (`FocusQueryBox` runs only on open). In WPF, a clicked switch therefore shows
  the focus border, and the query frame shows its focus border through `IsKeyboardFocusWithin`. Avalonia shows neither. Either
  return the focus to the query box after a click of a switch, as the VS Code widget does, or record the difference.
  Fixed in `843c5faf3`: the toggles already hand the focus back to the query box on a click, so the difference lay in the buttons that keep it,
  such as the chevron. WPF now triggers on an internal attached property `FindBar.ShowsFocusBorder`, which a class handler sets from the
  last input device (the keyboard shows the border, a click or no input does not) and clears on the loss of the focus, as `:focus-visible` does
  in Avalonia. The query frame keeps its focus-within trigger in WPF and in Avalonia.
- **K6**, nit. In Light and Dark the input border is transparent at rest (`Light.xaml:30`, `FindBar.axaml:21`). The Light query box is
  then white on `#F3F3F3`, about 1.1:1, so the edge of the box shows only while it has the focus. WCAG 1.4.11 asks for 3:1 on the
  boundary of an input. HighContrast and Classic are fine. Record this as a deliberate VS Code look, or give Light a faint border.
  Fixed in `54440ac8f`: `FindBarInputBorderBrush` is an opaque `#858585` in the WPF and Avalonia Light themes, 3.3:1 against the bar and 3.7:1
  against the box, and a test measures it. Dark keeps its transparent edge, as the VS Code look has it.
- **K7**, nit. The lookup by name (`EditorThemeColorApplier.cs:99-115`) has two weak spots. First, `Type.GetType(..., throwOnError:
  false)` still throws `FileLoadException` or `BadImageFormatException` for an assembly that is present but cannot load. The
  `Lazy` at `:67` caches that exception, so every later `Apply` throws. Second, the type names are built at run time, so a trimmed
  Avalonia host loses the sibling holders silently. Catch those two exceptions, and add `DynamicDependency` attributes for the two
  holders.
  Fixed in `d6eb9dd69`: the lookup catches `FileLoadException` and `BadImageFormatException`, traces a warning once and leaves the holder out for
  good, so a later `Apply` does not rethrow. The two sibling holders have `DynamicDependency` attributes. A registration would need a call
  from every host, so reflection stays. Tests cover both exceptions.
- **K8**, nit. `TheSelectedTab_OfAGroupThatDoesNotHoldTheActiveDocument_TakesTheDimmedStripe` (`AvalonDockThemeTests.cs:162`) has one
  group and sets `ActiveContent = null` (`:180`). It never covers the case its name describes, two groups with the active document in
  one, and no test covers a floating document window. By reading, the binding to `LayoutDocument.IsActive` (`EditorDock.xaml:181`) is
  right for both, because only one document is active per manager. A two-group test would pin it. The summary of
  `EditorAvalonDockPresenterTabAccentBrushInactive` should also say that every group dims while a tool window has the focus.
  Fixed in `b17c42fc2`: two tests, one with two groups and one with a floating window (its content hangs on an `HwndHost`), pin that the active
  stripe follows the active document and the other selected tabs are dimmed. The summary of `EditorAvalonDockPresenterTabAccentBrushInactive`
  and the keys guide say that every group dims while a tool window has the focus.
- **K9**, nit. Each `ShowPath` rebuilds the segments without comparing paths, and each opening of a list builds an entry for every
  sibling, with no virtualization. The factory therefore runs again on every symbol refresh and every list opening: for a file of 500
  top-level functions, that is 500 elements per opening. A factory that throws propagates out of `ShowPath`. The remarks say "once
  for the segment and once for the entry", which reads as once in all. Say once per build of the segments and per opening of the
  list, and say what a throwing factory does.
  Fixed in `bf27e1770`: the remarks and the guide say that the factory runs for each segment on every `ShowPath` and for each sibling on every opening of
  a list, and name the cost of 500 icons. A throwing factory is not caught, because `TreeListView.IconFactory` does not catch one either and
  the contracts match; the remarks say so, and a test pins that the exception leaves `ShowPath`.
- **Verdict.** TombIDE can adopt `preview.67` as-is: nothing is a blocker. K2, K4 and K7 to K9 do not reach what TombIDE uses today,
  and K1, K3, K5 and K6 change only how things look. Before adoption, check K1 in the studio, because the editor theme now colors the
  popups, the breadcrumb menu and the Markdown in place of the DarkUI bridge. Also check the larger explorer chevron (K3).

## 2026-11-23 (preview.68 batch): 9c361aaba..HEAD

The fixes of K1 to K9 above, one commit for each finding, and the version `1.0.0-preview.68` of `919f80f22`. A host sees these differences
from `preview.67`:

- **Keys beside the editor.** `ColorTheme.Colors` holds a key of the breadcrumb bar, the sticky scroll strip, the popups, the inline decorations
  or the Markdown renderer only when the file names a source of it, so `EditorThemeColorApplier.Apply` leaves the other keys to the host.
  A host that read a Dark or Light default from the map for one of these 35 keys gets no entry for it.
- **Tree list expander.** `TreeListRowElementExpanderFontSize` has no default value: the triangle follows the font of the row, as in
  `preview.66`, until a host sets the key. The place of the triangle is at least 16 and grows with the size, and `TreeListViewLayout` is
  internal, so no public API changes.
- **Breadcrumb segment.** Its button always has the automation name of its symbol.
- **Find bar.** `FindBarInputBorderBrush` is `#858585` in the Light themes. A WPF button shows `FindBarButtonBorderBrushFocused` only for a focus
  that the keyboard moved.
- **Theme applier.** A sibling holder that cannot load is left out with a trace warning, and the holders carry `DynamicDependency` attributes.
- **Documents.** The guide example for `SelectNoBomEncodings` lists `NoBomEncodings = [Utf8, Windows1252]`, and the remarks say that the
  read-back of the selector ends with the document. Behavior is unchanged.
- **Test count.** The full run of the solution reported 28,967 passed, 0 failed and 110 skipped tests in 102 test projects, and no run was
  aborted. The first full run of the final tree had two failures. `NoBannedPhrases` failed on the wording of this record and passed after the
  fix. `Typing_OverALongList_RealizesOnlyTheVisibleRows` of the WPF quick pick timed out in `PumpUntil` while the run held the machine, and
  passed on a rerun of its project; no change of this batch reaches the quick pick. The totals take the passing rerun of each of those two projects.
- **Pack.** `dotnet pack Nickelony.slnx -c Release` into the feed of the sibling checkout wrote the packages of `1.0.0-preview.68`.

## 2026-11-23 (verification of the preview.68 batch): ea30db7f2..773beda63

A read of the fixes of K1 to K9 and of the visible changes that the preview.68 section lists, before TombIDE takes `1.0.0-preview.68`. The
reviewer ran the Repository guard (293 passed), Themes (68), Documents (958 passed, 3 skipped), the AvalonDock dock (90), Editor WPF (1,336)
and Avalonia (1,324), LanguageFeatures WPF (1,097) and Avalonia (1,087), TreeList WPF (134) and Avalonia (155) and QuickPick WPF (82) test
projects one at a time, with no failure except one TreeList WPF failure in the first run, while a probe of the reviewer showed a window
beside it; five later runs of that project passed, and the quiet log of that run does not name the test. Run side by side with the other
WPF projects, Editor WPF also failed one unnamed test in one of five runs, and TreeList WPF failed the clipboard test that the flaky item names.
K2, K4, K6, K8 and K9 are verified:
the segment button carries `symbol.Name` in WPF and in Avalonia, the remarks and the guides say what the findings asked, `#858585` measures
3.3:1 against `#F3F3F3` and 3.7:1 against white, and the two dock tests hold the active stripe on the active document. K7 is verified for the
exceptions: they are what `Type.GetType` with `throwOnError: false` still throws for a present assembly that cannot load, and the list is
built once. K5 is verified:
the two class handlers are static and registered once in the static constructor, so they hold no bar and leak nothing, and
`MostRecentInputDevice is KeyboardDevice` is the test that WPF itself makes before it shows a `FocusVisualStyle`. K1 and K3 close their
findings for the case that the findings named, with the new findings below.

- **L1**, should-fix (K1, WPF). The restore of the applier does not return a value that the host keeps in a merged dictionary.
  `Contains` (`EditorThemeColorApplier.cs:166-172`) asks `ResourceDictionary.Contains` and the indexer, which both search the merged
  dictionaries, so `Existed` is true and `Previous` is the brush of the host. `Lease.Dispose` (`:194`) then writes that brush into the
  dictionary itself instead of removing the key. A probe showed it: a merged dictionary maps `K` to red, the applier writes blue and is
  disposed, and `K` is now an own entry of red; swapping the merged dictionary for one that maps `K` to green still reads red. TombIDE passes
  `Application.Resources` and merges a fresh copy of `NickelonyThemeBridge` on every palette swap, so each theme change pins the brushes of
  the palette that was current into `Application.Resources`, and a later theme that does not name a key shows the pinned color of an old
  palette instead of the current bridge. The K1 tests put the host brushes in the dictionary itself, so they pass. Record `Existed` from the
  own entries only (`resources.Keys` lists only those in WPF) and remove the key otherwise, and add a test with the host brush in a merged
  dictionary. Avalonia is right already: a probe showed that `IResourceDictionary.TryGetValue` does not read a merged dictionary.
- **L2**, should-fix (K1). A theme that names one key of a surface now writes that key alone, so a background and its foreground can come
  from two sources. The "named" test of `Resolve` (`EditorColorMap.cs:189-191`) counts the fallback sources too, and most surfaces list a
  background source that themes set often and a foreground source that they set rarely. Examples: `BreadcrumbBarBackground` falls back to
  `editor.background` (`:101`) while `BreadcrumbBarForeground` reads only `breadcrumb.foreground` (`:102`); `MarkdownRendererForeground`
  falls back to `editor.foreground` (`:144`) while `FeaturePopupChromeBackground` reads only `editorHoverWidget.background` (`:110`); many
  themes set `editorSuggestWidget.background` or `editorWidget.background` without the foreground. Scenario: a Light editor theme on a Dark
  host. In `preview.67` the map wrote the Light default for the foreground; now the bar or popup takes the light background of the theme and
  keeps the light text of the host, and the Markdown of a hover or of the chat transcript takes the dark text of the editor over the dark
  popup of the host. Decide per surface (the bar, its menu, the sticky strip, the hover with the Markdown, the completion popup, the code
  action menu) from the surface's own sources only, and when a surface is named, write all of its keys with the kind defaults for the
  missing ones. Record the pairing rule in the theming guide.
- **L3**, nit (K3). The size of the triangle and its place are read once per `Refresh`, no longer tracked. In `preview.67` the expander
  bound the key with `DynamicResource`; now `TreeListSeam.TryGetExpanderFontSize` is read in `ShowRow` and in the `ExpanderWidth` getter
  (`TreeListView.Common.cs:667-675`), and of its layout properties the view refreshes on a change of `RowHeight` or `IndentWidth` only. A host that changes the key
  or the `FontSize` of the list at run time sees the old glyph or the old place until the next scroll, selection or expansion, and a larger
  row font is clipped meanwhile. The getter also walks the resources on every pointer move over a row (`IsOnExpander`, `:759`) and once per
  row per refresh. Resolve the size once per refresh into `TreeListViewLayout` and use it for the place and the glyph, and refresh on a
  change of `FontSize` and of the resources. Also, the place follows the font of the list while the glyph follows the font of the row, so a
  host style that sizes `TreeListRowElement` alone clips the glyph; the layout value would fix that too.
- **L4**, nit (K5, test). The tests cannot reach the keyboard branch through input, but a real test is feasible. A probe showed that
  `InputManager.ProcessInput` with a synthesized `KeyEventArgs` does not change `MostRecentInputDevice` and does not move the focus.
  Posting `WM_KEYDOWN` and `WM_KEYUP` for `VK_TAB` to the `HwndSource` of an activated test window (the activation that
  `TestWindowActivation` already sends) goes through `HwndKeyboardInputProvider`: `MostRecentInputDevice` became the keyboard, the Tab moved
  the focus to the next button, and its `GotKeyboardFocus` handler saw a `KeyboardDevice`. So a test can focus the query box, post Tab until
  a button of the bar takes the focus, and assert `ShowsFocusBorder` and the focused brush; then focus that button by code after a posted
  mouse message, or set the internal setter of `InputManager.MostRecentInputDevice` to `Mouse.PrimaryDevice` by reflection, for the click
  case. Posted `WM_LBUTTONDOWN` messages did not focus the button in the probe, so the click side needs the reflection or more work.
- **L5**, nit (K7, not probed). The two `DynamicDependency` attributes name assemblies that a host may not ship. ILLink reports IL2035 for
  an assembly that it cannot resolve, so a trimmed Avalonia host without the Markdown or the language feature package may see a trim warning
  (folded into IL2104 by `TrimmerSingleWarn`). Check a trimmed publish of a host without the Markdown package before calling the trimming
  story done.
- **Flaky test.** `Typing_OverALongList_RealizesOnlyTheVisibleRows` (`QuickPickPresenterPerformanceTests.cs:26`) is fragile, but not
  because 15 seconds is short. Alone it takes about a second for some 30 waits. The reviewer reproduced the timeout three times: twice
  in three rounds of the QuickPick, TreeList, Editor and LanguageFeatures WPF projects run side by side, and once in 20 runs of the test
  alone while another process ran the TreeList clipboard tests in a loop; 25 runs alone beside the four long WPF projects passed. Each
  failure stopped at the same wait, `QuickPickPresenterTestHost.Type` (`QuickPickPresenterTestHost.cs:88`), which waits for the provider to
  receive the typed query. That needs one 1 ms timer and one dispatcher post, so load does not stretch it to 15 seconds. The likely cause is
  that the session was dismissed: `SetText` does nothing while no session is open (`QuickPickController.cs:242`), and the presenter
  dismisses on `Window.Deactivated` and when the popup frame loses the keyboard focus (`QuickPickSeam.cs:177-196`), which a foreground or
  focus change in another process can still reach past `TestWindowActivation`. In both side-by-side failures the TreeList test
  `AFileAndAFolder_ComeBackWithTheCutFlag_AndTheClipboardEmptiesWhenCleared` ran in the same second, and in the second round it failed too
  with `CLIPBRD_E_CANT_OPEN` after 15.5 seconds, so a process held the clipboard for as long as the quick pick waited. A hang dump was not
  caught (a run under `--blame-hang-timeout 7s` did not reproduce in 60 tries), so the dismissal is inferred, not seen. Fix, in order:
  make the waits of the test say what they waited for and the state they found (`Controller.State.IsOpen`, the last query of the
  provider), and record a stack trace from `Controller.Changed` when `IsOpen` turns false, so the next failure names its cause; then keep
  the perf test from depending on dismissal at all, for example by reopening the session when it was dismissed or by measuring through a
  host that does not subscribe the dismissal; and only then think about the timeout. A longer timeout would not help a dismissed session.
- **Verdict.** TombIDE can adopt `preview.68` as-is: nothing is a blocker, and L1 to L3 change colors and sizes only. Before
  adoption, check two things in the studio: swap the palette, then pick an editor theme that names fewer popup or breadcrumb colors than
  the one before (L1); and show a Light editor theme on a Dark palette and read the breadcrumb bar and a hover (L2). TombIDE writes its own
  popup colors after the applier, which hides part of L2 but not the breadcrumb bar.
- **Outcomes of L1 to L5 and the flaky tests (preview.69).** One commit for each finding, and the version `1.0.0-preview.69` of the
  last commit. A host sees these differences from `preview.68`:
  - **L1, fixed.** `EditorThemeColorApplier` counts a key as present only when the dictionary that it writes into holds that key itself,
    and `Dispose` removes every other key it wrote. A brush that a merged dictionary supplies stays with that dictionary, so the next
    swap of the merged palette shows, and `Application.Resources` holds no copy of an old palette. A value that the dictionary itself
    held is still put back. Tests: a host brush in a merged dictionary (apply, dispose, swap, read) and the same key in the dictionary
    and in a merged one, for WPF and Avalonia. The Avalonia lookup reads no merged dictionary, and the same tests pin that.
  - **L2, fixed.** `EditorColorMap` groups the keys that are drawn over each other into surfaces: the breadcrumb bar, the breadcrumb
    menu, the sticky scroll strip, the hover with its Markdown, the completion popup with its tooltip, and the code action menu. A file
    describes a surface by the keys that belong to it alone (`breadcrumb.*`, `breadcrumbPicker.background`, `editorStickyScroll.background`,
    `editorHoverWidget.*` with `textBlockQuote.border` and `textCodeBlock.background`, `editorSuggestWidget.*`, `editorActionList.*`),
    and a key that several surfaces share (`editor.background`, `editor.foreground`, `editorWidget.*`, `textLink.foreground`,
    `descriptionForeground`) describes none. A described surface writes every key, from the file or from the Dark or Light colors of
    the theme kind, and an undescribed surface writes none, so a host keeps its own colors for it. Visible changes: a file that names
    only `editor.background` no longer colors the breadcrumb bar or the sticky strip, a file that names only `editorWidget.*` no longer
    colors the breadcrumb menu or the code action menu, and `MarkdownRendererForeground` reads `editorHoverWidget.foreground` alone,
    so it matches the hover text. Tests: each describing key writes exactly its surface in a Light and in a Dark file, a surface with
    a missing text color takes the text of the kind of the file, and a file that names only shared keys writes none. The theming guide
    lists the surfaces and their describing keys.
  - **L3, fixed.** The list resolves the size of the triangle once per refresh into `TreeListViewLayout`, which carries the place and
    the font size, and the row puts the glyph on that size, so the place and the glyph never differ. Without the key the size is the
    `FontSize` of the list, which its rows inherit. The list refreshes when the key or its `FontSize` changes, through a dynamic
    resource reference of the list in WPF and a resource observable in Avalonia. No pointer move and no row looks the key up. The key
    documentation and the list guide say so.
  - **L4, fixed.** `FindBarFocusBorderTests` has a real test: the Tab key as `WM_KEYDOWN` and `WM_KEYUP` posted to the activated host
    window moves the focus from the query box to a button, and the button draws the focused border. A posted mouse message does not
    focus the button, so the click case sets the most recent input device of the input manager to the mouse by reflection, and a
    focus after it draws no border. The test carries `TestCategories.InteractiveWindow`.
  - **L5, found and fixed.** A trimmed publish of a minimal Avalonia host without the Markdown package and without the language
    features package reported IL2035 for both `DynamicDependency` attributes, and it reported IL2075 and IL2057 for the lookup by
    name. A second problem showed in the same probe: the trimmed host applied no key, because nothing kept the public properties of
    `EditorResourceKeys`. `FindHolders` now carries a dependency for `EditorResourceKeys` and suppresses IL2035 with its reason, and the
    two reflection calls suppress IL2075 and IL2057 with theirs. The probe publishes without a trim warning and applies one key, and
    a probe that references the Markdown and the language features packages applies three keys. WPF has no trimming support, so only the Avalonia build was probed.
  - **Flaky quick pick test.** The waits of `QuickPickPresenterTestHost` now fail with what they waited for and the state they found:
    whether the session is open, how many queries the provider received, the last one, and the stack of the call that closed the
    session last, which the host records from `Controller.Changed`. The performance test opens the session again when it finds it
    closed, so a dismissal by the machine no longer decides it, and the timeout stays as it was. The next failure of a
    quick pick wait names its cause.
  - **Clipboard tests.** The retry around the clipboard that the TreeList tests already had cannot help when another test process holds
    the system clipboard for as long as it retries. The WPF clipboard host takes a semaphore that every test process of the machine
    shares for the length of a test, so two processes no longer contend for the clipboard.
  - **Test count.** The full run of the solution reported 28,980 passed, 0 failed and 110 skipped tests in 102 test projects, and no
    run was aborted. No project needed a rerun. The one change of the tree after that run is this record.
  - **Pack.** `dotnet pack Nickelony.slnx -c Release` into the feed of the sibling checkout wrote the packages of `1.0.0-preview.69`.

## 2026-11-23 (verification of the preview.69 fixes): 264137b60..9be147ed8

A read of the fixes of L1 to L5, of the quick pick waits and of the clipboard semaphore, before TombIDE takes `1.0.0-preview.69`. The
reviewer ran the Repository guard (293 passed), Themes (72), Editor WPF (1,339) and Avalonia (1,326), LanguageFeatures WPF (1,097) and
Avalonia (1,087), Markdown WPF (275) and Avalonia (255), TreeList WPF (135) and Avalonia (156) and QuickPick WPF (83) test projects one at a
time, without a category filter, so the new `InteractiveWindow` test ran: no failure. Two probes outside the tree checked the packages of
the local feed: the theme reader on the bundled TombIDE themes, and a trimmed self-contained publish of a minimal Avalonia host.

- **L1, verified.** `HoldsOwn` (`EditorThemeColorApplier.cs:187-201`) reads `ResourceDictionary.Keys`, which lists the own entries only in
  WPF, and the Avalonia `TryGetValue` reads no merged dictionary, as the new tests pin. The single applier that a host disposes before it
  applies the next, which is what TombIDE does (one applier on `Application.Resources`, and the tab lease, with other keys, disposed
  first), is right. Nit, not new: `Lease.Dispose` (`:209-225`) assumes that handles on one dictionary are disposed in reverse order and
  that nobody else writes the keys in between. Apply A, apply B, dispose A, dispose B leaves the brush of A as an own entry (B recorded
  it as the previous value), which is the pinning of L1 again; and a value that the host writes under a key of the map while the handle
  lives is replaced by the recorded value, or removed, on dispose. Either say in the remarks that handles are disposed in reverse order
  and that the applier owns its keys until then, or restore a key only while it still holds the brush that this handle wrote.
- **M1**, should-fix (L2). The Markdown keys belong to the hover surface, but the Markdown renderer also draws the documentation of the
  completion tooltip, over the background of the completion surface. `CompletionTooltipPresenter.cs:424` shows the element that the
  host's `BuildMarkdownContent` returns, and with the default theme the renderer binds its text to `MarkdownRendererForeground`
  (`MarkdownFlowDocumentEmitter.cs:47`), so a theme that describes one of the two surfaces and not the other mixes sources in the
  completion tooltip. The probe shows it with the bundled TombIDE themes: `vs15` names `editorHoverWidget.foreground` and no
  `editorSuggestWidget.*` key, so the map writes `MarkdownRendererForeground` `#DCDCDC` and no completion key. On the Light palette the
  completion tooltip keeps the white background of the palette and its Markdown documentation is `#DCDCDC` on white, 1.4:1. The same holds
  for `monokai`, `obsidian`, `sharplua-classic`, `tomorrow-night` and VS Code `dark_modern` (which describes the hover through
  `textCodeBlock.background`) on the Light palette, and for `ng-center` (`#000000`) and `tomorrow` on the Dark palette. TombIDE passes
  `BuildMarkdownContent` (`CompletionFeature.cs:51`), and its pending removal of `PalettePopupColors` exposes this; the new contrast check
  of the studio tests covers the hover pair only. The chat transcript has the same shape: its text is `MarkdownRendererForeground` over
  `ChatTranscriptViewBackground`, which no surface writes. Fix: either let the completion tooltip scope the Markdown keys to its own colors
  (resources on the tooltip that map `MarkdownRenderer*` to the `CompletionPresenterTooltip*` keys), or describe the hover and the
  completion popup as one popup surface, and add a test that renders a Markdown documentation in the completion tooltip under a theme that
  describes only one of the two.
- **L2, otherwise verified.** The six surfaces match the guide, the describing keys of one surface describe no other, and the shared keys
  (`editor.*`, `editorWidget.*`, `textLink.foreground`, `descriptionForeground`) describe none. A described surface may still take a shared
  fallback such as `editorWidget.foreground` for the breadcrumb menu or `textLink.foreground` for the links of the hover, but those come
  from the same file, so the surface has one source. Dropping `editor.foreground` for `MarkdownRendererForeground` is right: a theme that
  names only `editorHoverWidget.background` now takes the kind default for both `FeaturePopupChromeForeground` and the Markdown text, which
  matches VS Code (the hover text falls back to the widget foreground, not to the editor text) and keeps the two equal. Nit:
  `BreadcrumbBarSegmentBackgroundHover` and `...Pressed` (`EditorColorMap.cs:113-114`) stand alone, so a file that names
  `toolbar.hoverBackground` without a breadcrumb key draws its overlay over the bar of the host; the overlays carry alpha, so the effect
  is small, but they belong to the breadcrumb bar surface.
- **L3, verified.** `ResolveExpander` runs once per `Refresh` and the row reads the size from the layout, so place and glyph agree, and
  `IsOnExpander` reads the cached width. WPF refreshes through a resource reference on a private property and `OnPropertyChanged` for
  `FontSize`, which also fires for an inherited change; Avalonia through a resource observable and a class handler on `FontSizeProperty`
  (the same property object as the inherited `TextElement` one). The tests cover a key and a font size set on the list; a key in the
  application resources and a font size inherited from an ancestor ride on the same propagation and are not tested. A behavior change
  worth a line in the changes: the glyph now always takes the list size, so a host style that sets the font of `TreeListRowElement` alone
  no longer changes the triangle.
- **L4, verified.** The test posts real `WM_KEYDOWN` and `WM_KEYUP` for `VK_TAB` to the activated window, reaches a button, and checks the
  border and the brush; the click side sets `MostRecentInputDevice` by reflection and asserts that the setter exists, so a WPF change fails
  loudly. The category keeps it out of CI. Nit: the reflection leaves the mouse as the recent device for later tests of the process; no
  test depends on it today.
- **L5, verified by a probe.** A trimmed, self-contained publish (`PublishTrimmed`, `TrimmerSingleWarn` false) of a host that references
  only `Nickelony.CodeKit.Editor.Avalonia` reported no warning and applied one key of three (the editor key; the Markdown and language
  feature keys are skipped by name); the same host with the Markdown and language features packages, which its code never uses, reported no
  warning and applied all three, so the dependencies keep those assemblies and their holders. The suppressions are narrow and their
  justifications hold: IL2035 is the absent package, IL2057 is a private resolver fed only the two constant names, and IL2075 reads public
  static properties of types that the dependencies keep. A renamed holder would be hidden by the IL2035 suppression in a trimmed build, but
  the untrimmed theme color tests of the Markdown and language features resolve the same constants and would fail.
- **Quick pick, verified.** The dismissal on `Window.Deactivated` and on a focus loss of the frame is the product behavior, and only the
  performance test reopens (`QuickPickPresenterPerformanceTests.cs:66`), because it measures realized containers, not the session. The
  presenter tests still fail a dismissed wait, now with the state and the stack of the close, so a real spontaneous close would still
  surface there. Nit: the reopen is silent; write `host.DescribeState()` to the test output when it happens, so a run that reopens often
  is visible. A dismissal inside `host.Type` itself still fails the performance test, now with a named cause.
- **Clipboard semaphore**, nit. The host releases in `Dispose` and every test holds it in a `using`, so an exception or an assertion
  releases it, and a timeout throws before the count is taken. Two gaps: the `Semaphore` handle is never disposed
  (`TreeListFileClipboardTests.cs:92`), and a test process that dies inside a test (a kill by `--blame-hang-timeout`, a stopped debugger,
  a crash) leaves the count at zero. Because each process that ran a clipboard test keeps its handle open until it exits, the object
  outlives the dead holder whenever another such process is alive, and every clipboard test of that process then waits 60 seconds and
  fails; it heals when the last handle closes, so it is not a lasting deadlock. A mutex fixes the crash case (`AbandonedMutexException`
  hands the next waiter the turn), but the tests await, so it would need a dedicated thread to own it. Simpler: an exclusive lock file in
  the temp folder opened with `FileShare.None`, retried for the same minute, which the system releases when the process dies and which has
  no thread affinity; and dispose the handle in `Dispose`.
- **Verdict.** TombIDE can adopt `preview.69`: nothing is a blocker and every affected project passes. Keep the palette override of the
  popup keys (or at least scope the Markdown of the completion tooltip to the completion colors) until M1 is fixed; dropping it now makes
  the completion documentation unreadable for the TombIDE dark themes on the Light palette and the TombIDE light themes on the Dark palette.
- **Outcomes of M1 and the nits (preview.70).** One commit for each finding, and the version `1.0.0-preview.70` of the commit before this
  record. A host sees these differences from `preview.69`:
  - **M1, fixed in `48cb73bec`.** The completion tooltip gives the keys of the Markdown renderer the values of its own keys while it shows a
    rendered documentation, through the new `EditorThemeColorApplier.AliasKeys(element, aliases)`. The mapping is
    `MarkdownRendererForeground` from `CompletionPresenterTooltipForeground` and the link, border, code background and muted keys from
    the new `CompletionPresenterTooltipLinkForeground`, `...DividerBrush`, `...CodeBackground` and `...MutedForeground`. The language
    features package references no renderer, so the names are strings and the applier finds the holders by name as before. The alias is a
    copy of the value that the open tooltip resolves, because a dictionary entry cannot refer to another key in WPF, and the tooltip takes
    it again at each documentation, so a palette switch reaches an open tooltip at the next selection. The change is the same in WPF and in Avalonia. What a host sees: the
    text, link, quote and table lines, code background and secondary text of a documentation in the completion tooltip follow the
    background of the tooltip, whether it comes from the theme file, from the Light or Dark theme of the package or from a key of the host
    on the window or the application; the hover keeps the keys of the renderer, and a host that wrote a renderer key on the tooltip in
    `ConfigureTooltip` has it replaced. The map writes the four new keys with the completion surface (39 keys beside the editor), and the
    `PalettePopupColors` override of TombIDE is not needed for the completion documentation. A host that overrides the colors of the
    tooltip sets the `CompletionPresenterTooltip` keys and nothing else. Tests: `CompletionTooltipMarkdownThemeTests` reads the text of the
    rendered Markdown against the background of the hover frame and of the tooltip for eight theme shapes (hover foreground and
    background only in a dark and a light file, hover foreground only, both surfaces in a dark and a light file, the suggest widget
    only, the code block background only, and no popup key) on a Light and a Dark host, and requires 4.5:1. Without the alias the
    tooltip test fails with 1.1:1 to 1.5:1 in five of the sixteen cases, in WPF and in Avalonia. No theme file of the reviewer ships in
    this repository, so a probe outside the tree ran the same test over every `*.json` of the theme folders of the TombIDE checkout
    (the seven TombIDE themes including `vs15`, `monokai`, `obsidian`, `sharplua-classic`, `tomorrow-night`, `tomorrow` and `ng-center`,
    and the VS Code files including `dark_modern`): all pass in the hover and the tooltip, in WPF and in Avalonia, except `tokyo-night-light-color-theme.json`.
    That file says `"type": "dark"` with a light editor background, so the kind default of its hover text is light on a light hover
    background (1.1:1 in the hover as well); it is a defect of the file and not of this change. The probe was removed.
  - **L1, fixed in `1884689d2`.** `Apply` keeps the writes that are live under a key, and a handle puts a key back or removes it only
    while the key still holds the brush of its own write. A handle that is disposed while a later one holds the key hands what it
    would put back to that later handle, so apply A, apply B, dispose A, dispose B leaves nothing of A. A value that the host writes
    under a key while the handle lives stays. Tests for both cases and for the reverse order, in WPF and in Avalonia.
  - **L2, fixed in `11ad64a66`.** `BreadcrumbBarSegmentBackgroundHover` and `...Pressed` belong to the breadcrumb bar surface, so a file
    that names only `toolbar.hoverBackground` writes neither, and a described bar writes both from the file or from the kind.
  - **L3, fixed in `509f55b45`.** Tests for a key that a dictionary above the list holds (the application resources in Avalonia, an
    ancestor in WPF, because the WPF tests run without an application) and for a font size that the list inherits from an ancestor.
    The list guide says that the glyph always takes the font size of the list until the key is set, so a style that sets the font of
    `TreeListRowElement` alone no longer changes the triangle.
  - **L4, fixed in `0c5e4b5f0`.** The test puts the earlier most recent input device back in a `finally` after the click case.
  - **Quick pick, fixed in `50cdbfd5b`.** The performance test writes `DescribeState()` to the test output when it opens a dismissed
    session again.
  - **Clipboard, fixed in `fe2e38e87`.** The WPF clipboard host takes an exclusive lock file in the temp folder (`FileShare.None`, retried
    for a minute), which the system releases when a process dies, and disposes the handle. The empty file stays in the temp folder.
  - **Test count.** The full run of the solution reported 29,010 passed, 0 failed and 110 skipped tests in 102 test projects, and no run
    was aborted. The one change of the tree after that run is this record.
  - **Pack.** `dotnet pack Nickelony.slnx -c Release` into the feed of the sibling checkout wrote the 98 packages of `1.0.0-preview.70`.

## 2026-11-23 (verification of the preview.70 fixes): 8702039c1..fd94be408

A read of the fixes of M1, L1 to L4, the quick pick and the clipboard lock, before TombIDE takes `1.0.0-preview.70`. The reviewer ran the
Repository guard (293 passed), Themes (76), Editor WPF (1,348) and Avalonia (1,335), LanguageFeatures WPF (1,099) and Avalonia (1,089),
Markdown WPF (275) and Avalonia (255), TreeList WPF (137) and Avalonia (158) and QuickPick WPF (83) test projects one at a time, without a
category filter: no failure. Two probes ran on a copy of the tree outside the checkout, which was then removed.

- **M1, verified, with one host-side consequence (should-fix in TombIDE, not in the library).** `ApplyContent`
  (`CompletionTooltipPresenter.cs:458-460`) aliases after the tooltip is open, so `Resolve` reads where the tooltip is drawn, and each
  selection calls it again through `ShowDescription`. The probe removed the call: the tooltip test then fails in five of the sixteen
  cases with 1.1:1 to 1.5:1 in WPF and in Avalonia, the cases and ratios that the outcome record names. The value copy is right for WPF,
  where an entry cannot point at another key. A theme or palette switch while the tooltip is open leaves the Markdown on the old values
  until the next selection; the guide says so, and in TombIDE the options dialog closes the popup first, so no fix is needed. The copies
  live in the resources of the tooltip of one popup and are replaced at each documentation, so nothing grows. `AliasKeys` has to be
  public because the language features package calls it and the `InternalsVisibleTo` guard allows grants to test assemblies only; the
  name-to-name shape matches `Apply`. The replaced `ConfigureTooltip` value is documented in the completion popup guide. The four keys
  have defaults in WPF Light, Dark and Classic and in the Avalonia Light, Dark and HighContrast variants, at parity (the WPF Aero
  files are empty on purpose and `Generic.xaml` merges Light), and `LooklessParityGuardTests` passes.
  - **Host consequence.** TombIDE keeps `PalettePopupColors`, which puts the palette over the `LanguageFeaturesResourceKeys` and
    `MarkdownResourceKeys` entries that `NickelonyThemeBridge.xaml` defines. That bridge defines the tooltip background, foreground and
    border (`NickelonyThemeBridge.xaml:98-100`) but not the four new keys. When a theme file describes the suggest widget, the map writes
    those four from the file or the kind, and the palette does not override them. Scenario: `light_modern` on the Dark palette. The
    tooltip background and its Markdown text come from the palette (dark, light text), but the code background is `#F8F8F8`, the muted
    text `#3B3B3B` and the link `#005FB8`. Inline code becomes light text on a near-white box. `OneDark-Pro` and `ayu-light` have the same
    shape on the opposite palette. With `preview.69` the Markdown read the renderer keys, which the bridge maps, so keeping the workaround
    unchanged regresses inline code, links and secondary text. TombIDE has two ways out: drop `PalettePopupColors`, so every popup key
    follows the editor theme, or add `CompletionPresenterTooltipLinkForeground`, `...DividerBrush`, `...CodeBackground` and
    `...MutedForeground` to the bridge, mapped like the renderer keys (`Color_Text_Info`, `Color_Border`, `Color_Background_Alternative`,
    `Color_Text_Muted`).
  - **Test gap, low.** `CompletionTooltipMarkdownThemeTests` measures only the body text (`TextBrushOf`, `:154`) against the tooltip
    background. The code background, link and muted pairing, which the four new keys exist for, is not measured, so the scenario above
    would pass. Add a check of the inline code foreground over `CompletionPresenterTooltipCodeBackground`.
- **L1, low (residual).** `Release` (`EditorThemeColorApplier.cs:318-340`) hands the recorded value of a handle to the next live write
  without checking that the next write replaced this one. Scenario: apply A, the host writes H under the key, apply B (B records H),
  dispose A (B now records the value from before A), dispose B. The key gets the value from before A, or is removed, and H is lost,
  against the remarks ("a value that the host writes under a key after the write stays"). A probe test fails in WPF and in Avalonia. A
  host removal between A and B has the same shape. Fix: hand over only when `ReferenceEquals(next.Previous, state.Brush)` and
  `next.Existed`. Otherwise keep what the next write recorded. The same-instance case is right: `ToBrush` creates a new brush for each
  write, so a key holds the brush of the handle only when the host writes back the very value it read, which is what the handle wrote.
  TombIDE does not hit the residual case, because it applies once and disposes before the next apply. The other orders and host writes
  are verified, and so is `ConditionalWeakTable`, which keys on the dictionary and frees its state with it.
- **L2, verified.** Both overlays are in the breadcrumb bar surface (`EditorColorMap.cs:169-177`), and the theme reader tests pin both
  sides.
- **L3, verified.** The new tests cover a key above the list and an inherited font size, and the guide states the behavior change.
- **L4, verified.** The test saves the earlier device before the click case and puts it back in a `finally`.
- **Quick pick, verified.** The reopen is written with `DescribeState()`.
- **Clipboard, verified.** `FileShare.None` on `%TEMP%\Nickelony.Tests.SystemClipboard.lock` excludes other processes and other tests of
  the same process. The handle closes on dispose, or when the process dies. The timeout path throws a `TimeoutException` with the last
  sharing violation as its inner exception. A file left behind is empty and is opened again with `OpenOrCreate`, so it is harmless, and
  `%TEMP%` is per user, like the clipboard session. No other test project still uses the old semaphore name. Nit: the lock is a field
  initializer, so a throwing `TreeListFileClipboard` constructor leaves the stream to the finalizer, and other processes wait for it up
  to the timeout.
- **Verdict.** The library side of `preview.70` is sound. TombIDE can adopt it once it either drops `PalettePopupColors` or adds the four
  new keys to its bridge. Adopting it with the workaround unchanged makes inline code, links and secondary text in the completion
  documentation unreadable for themes that describe the suggest widget on the opposite palette.

## 2026-11-23 (preview.71 batch): 08c6e740d..HEAD

The batch of the popup dismissal rules, the squiggles under a selection, the leftovers of the preview.70 verification, the breadcrumb first paint
and the find bar. Each item is its own commit, and the version `1.0.0-preview.71` is the last commit before this record.

- **Research, how Visual Studio Code closes its popups.** Read on the main branch of `microsoft/vscode`: `contentHoverController.ts`,
  `contentHoverWidgetWrapper.ts`, `suggestController.ts`, `suggestModel.ts`, `suggestWidget.ts`, `parameterHintsModel.ts`, `parameterHints.ts`,
  `actionWidget.ts`, `contextview.ts`, `lightBulbWidget.ts` and the `editor.hover.*` options in `editorOptions.ts`. The rules, with their links, are in
  `docs/EditorLanguageFeaturesPopupDismissalGuide.md`. Adopted for the CodeKit popups:

  | Trigger | Hover | Signature help | Completion | Code-action menu |
  | --- | --- | --- | --- | --- |
  | Pointer leaves | Closes; with `KeepOpenOverPopup` after 300 ms unless the pointer is over the popup (`editor.hover.sticky`, `hidingDelay`) | Not applicable | Not applicable | Stays |
  | Pointer button pressed elsewhere in the editor | Closes (new) | Closes (new) | Closes (new) | Platform menu closes on an outside press |
  | Pointer button down | No hover requested and none shown, an answer in flight is dropped (new) | Not applicable | Not applicable | Not applicable |
  | Caret moves | Closes (new) | Controller retriggers or dismisses | Filters in the range, closes outside it | Closes when the actions change |
  | Text changes | Closes | Retriggers | Filters | Closes when the actions change |
  | Scroll | Closes (new) | Follows the text | Follows the line, closes when it leaves the view | Stays |
  | Editor loses focus | Closes | Closes | Closes after pending input | Closes |
  | Window deactivates | Closes | Closes | Closes | Closes |
  | Esc | Closes, key handled | Closes, key handled | Closes, key handled | Closes |
  | Document replaced | Closes | Closes | Closes | Closes when the actions change |

  Deviations, all documented: the hover also closes on blur and deactivation (the WPF popup is a topmost window), on any text change (Visual Studio
  Code only cancels the pending computation) and on a caret move (Visual Studio Code closes it on the key); a caret that moved before the show does not
  close the popup, so a host can show a hover for a caret position that a command set. The hover is not sticky by default, as `editor.hover.sticky` is on
  in Visual Studio Code and `KeepOpenOverPopup` is off here; the grace is now the 300 ms default of `editor.hover.hidingDelay`, from 250 ms.
- **Item 1, popup dismissal, fixed in `8eba5f44c`.** A press of any pointer button in the text area closes the hover, the signature help and the
  completion popup, in WPF (`PreviewMouseDown`, handled events included) and in Avalonia (`PointerPressed`, tunnel). A press that starts inside the popup
  closes nothing. `FeaturePopupPresenter` takes the events that close it as `FeaturePopupDismissalKinds`, so the hover closes on a text change, a caret move,
  a scroll and a press, and the signature help on a press only. `HoverPointerSource` reports no offset while a button is down and asks the controller
  once at the press, so a selection drag opens no hover. Tests in WPF and Avalonia raise each event: `PopupDismissalTests` (hover and signature help),
  `CompletionPopupClosingTests`, `HoverPointerSourceTests` and `HoverControllerFactoryTests`.
- **Item 2, squiggles under a selection, fixed in `fc358af5b`.** The Selection layer draws its selection after its background renderers, so an opaque
  selection covered the underlines, and WPF AvalonEdit draws the renderers of no layer but Background and Selection. `DiagnosticsRenderer.AttachAboveSelection`
  adds a layer of its own between the selection and the text, in WPF and Avalonia, and `DiagnosticsControllerFactory` attaches it unless `configureRenderer`
  assigns another layer. The test renders a selected range and looks for the pen color in the bitmap; it failed before the change in WPF and Avalonia.
- **Item 3, leftovers of the preview.70 verification.** L1 in `373f5b310`: `Release` hands the saved value to the next handle only when that handle's saved
  value is the brush of the releasing one, so apply A, the host writes H, apply B, dispose A, dispose B leaves H, and the same for a host removal in between.
  The contrast test in `049e8170d` also reads the link, the inline code over its chip, and the muted text of the rendered documentation, in the hover and in the
  tooltip, on a Light and a Dark host; all pass, so the gap is closed without a finding. The clipboard lock in `fd6514bf6` is released when the construction of
  the clipboard throws, in the WPF and the Avalonia host.
- **Item 4, breadcrumb first paint: not reproduced in the library, in `d4a5b73dc`.** The bar takes its foreground from `DynamicResource` keys of its default
  style, its segments take it by binding to the bar, and the label and separators by inheritance, and nothing is captured at construction or by `StaticResource`.
  Probes built the bar before it had a tree, a template or its key, with the key on an ancestor before the show, after the first show, and with the bar collapsed
  while its path was built, in WPF and in Avalonia, and every text took the key. Three tests pin that. TombIDE creates the bar `Collapsed` and shows it later,
  which those tests cover. So the black text is not a value that the library leaves stale; the host should write the keys of the editor theme
  (`BreadcrumbBarForeground` among them) into a dictionary of the bar's own resource chain before the first layout of the editor, and check that an ElementHost
  does not put its WinForms `ForeColor` on the hosted root: a local `Foreground` on the bar outranks its style. This was not run in TombIDE.
- **Item 5, the find bar like the find widget, fixed in `fb728d7f8`.** Compared with `findWidget.ts`, `findWidget.css` and `findModel.ts` of
  `microsoft/vscode`. The bar had the chevron over two rows, the counter, the toggles and the icons already. New: placeholders `Find` and `Replace`
  (`FindBoxPlaceholder`, `ReplaceBoxPlaceholder`); `No results` for an empty query too, red only for a query that finds nothing; `?` while a search runs, with
  `Searching...` as its tooltip; previous and next disabled without a match; the replace buttons disabled while the query is empty; the selection scope switch
  disabled without a selection unless it is on; counter minimum width 69; the capitalization of the texts of the find widget (`Match Case`, `Previous Match`,
  `Toggle Replace`, ...) and the keys of its tooltips (`Previous Match (Shift+F3)`, `Next Match (F3)`, `Close (Escape)`); and Tab in the order of the widget,
  with a step past either end returning the focus to the editor. One difference from the brief: the find widget enables the replace buttons for a non-empty
  query and not for a match (`_updateButtons` in `findWidget.ts`), and the bar follows the source. Not done: the "More than N" cap text (the bar keeps its `+`
  suffix on a capped count, as the find widget does), and the sample was not driven through the agent bridge.
- **Test count.** The full run of the solution reported 29,099 passed, 0 failed and 110 skipped tests in 102 test projects, and no run was aborted. The one change of the tree after that run is this record.
- **Pack.** `dotnet pack Nickelony.slnx -c Release` into the feed of the sibling checkout wrote the 98 packages of `1.0.0-preview.71`.

## Verification of preview.71 (Opus)

Independent review of `08c6e740d..5516cb0ac` (9 commits). Read the full diff, ran the touched test classes on WPF and Avalonia, and ran cheap
mutations against the source (each reverted with `git checkout`; no code change is committed). Line numbers are those of `5516cb0ac`.

### Findings

1. **Medium. Avalonia: Tab through the find bar no longer shows the focus ring.** `shared/Editor/FindReplace/FindBar.Common.cs:1107` and
   `:1109` call `Focus()` with no navigation method. Avalonia sets `:focus-visible` only for `NavigationMethod.Tab` or `Directional`, and the
   bar's tunnel `KeyDown` handler now handles Tab before the engine's own keyboard navigation, so the `:focus-visible` styles of
   `Themes/FindBar.axaml:346` (flat buttons) and `:390` (chevron) never apply. A keyboard user who tabs to the match switches, the steps, close
   or the replace buttons sees no focus indicator; before this batch the engine's Tab navigation showed it. Confirmed with a throwaway probe in
   the Avalonia test project: after two `MoveFocus(false)` calls the match case switch has the focus and no `:focus-visible`;
   `Focus(NavigationMethod.Tab)` on the same control sets it. WPF is unaffected (its `ShowsFocusBorder` reads the most recent input device).
   Fix: move the focus call behind the engine seam and pass `NavigationMethod.Tab` on Avalonia, also for the editor at either end; pin it with a
   test that reads `:focus-visible` after `MoveFocus`.
2. **Medium. The "press inside the popup" tests do not pin the inside filter.** With `IsInside` forced to `false` in both `PopupSeam`s
   (`Avalonia/Presentation/PopupSeam.cs:74`, `Wpf/Presentation/PopupSeam.cs:73`) every test still passes on WPF and Avalonia, including
   `Hover_PointerPressedInsideThePopup_KeepsThePopupOpen`, `SignatureHelp_PointerPressedInsideThePopup_KeepsThePopupOpen` and
   `CompletionPopupClosingTests.PointerPressedInTheList_KeepsThePopupOpen`. A press raised on the chrome, the frame or the list never reaches the
   text area's route (the WPF popup has no logical parent; the Avalonia popup root routes to the `Popup`, which has no visual parent), so the tests
   pass whether or not the filter works. Either the filter is dead code in WPF and Avalonia, or the real route differs from the test's and nothing
   guards it. Fix: raise the press on the text area with a source inside the chrome (WPF `Source`/`OriginalSource`, Avalonia `source:`) so the
   filter is exercised, or drop the filter and record that a press in a popup never routes to the text area.
3. **Low. The removal of the press handler is not pinned.** Deleting `_pointerPress?.Dispose()` from `FeaturePopupPresenter.Close`
   (`FeaturePopupPresenter.cs:270`) and from both `CompletionPopupSession.UnsubscribeFromEngine` passes all 123 popup tests per engine.
   `SignatureHelp_PressSubscriptionOfAClosedPopup_IsRemoved` and `PointerPressedAfterTheCloseOfThePopup_ClosesNothingAgain` cannot fail, because
   a press on a closed popup is a no-op either way. A regression would add one `PreviewMouseDown`/`PointerPressed` handler to the text area per show
   for the life of the editor. Fix: an internal "has press subscription" probe on the presenter and the session, asserted after the close.
4. **Low. The scroll guard of the hover is not pinned.** Removing `if (_textArea.TextView.ScrollOffset != _scrollOffset)`
   (`FeaturePopupPresenter.cs:298`) passes all 1123 tests of the WPF language-features project. The comment says the view raises
   `ScrollOffsetChanged` for a layout that keeps its offset; if that holds, a regression closes every hover on such a layout. Fix: a test that
   raises the event with an unchanged offset (a re-measure, or the same offset set again) and asserts the hover stays.
5. **Low. A hover request in flight survives a caret move.** Only a press, a text change (the context version is `DocumentVersion`,
   `HoverControllerFactory.cs:114`) and a new pointer offset supersede a request. The popup's `CaretMove` close applies only once it is open, so
   with the pointer at rest over a word, an arrow key pressed while the provider is still answering is followed by the hover opening. Visual Studio
   Code's `_onKeyDown` hides the hover and cancels the computation. Fix: cancel the in-flight request on `Caret.PositionChanged` in the factory
   wiring, or fold a caret version into the context version.
6. **Low. `_isButtonDown` has no self-healing path.** `HoverPointerSource.cs:85` is cleared only by a release or a capture loss seen by the text area,
   or by a leave. In Avalonia `PointerCaptureLost` is a direct event of the text area, so a capture held by another element is not seen. A press whose
   release goes elsewhere while the pointer stays over the text area leaves the hover off until the next leave or press. Not reproduced; a
   defensive gap. Fix: clear the flag on a move that reports no pressed button (WPF `MouseEventArgs` button states, Avalonia
   `GetCurrentPoint(...).Properties`).
7. **Low. The factory attaches the overlay a second time for a host that already did.** `DiagnosticsControllerFactory.cs:160` attaches whenever
   `Layer` is still `Selection`. A host that reads the new public `AttachAboveSelection()` and calls it inside `configureRenderer` gets
   `InvalidOperationException` from `Create`, and its own subscription keeps the layer in the view. A host that wants the old below-selection
   drawing in the selection layer has no opt-out; only another layer turns the overlay off. Fix: skip the attach when the renderer has an overlay
   already (an internal `IsAboveSelection`), and say in the parameter doc that `configureRenderer` must not attach it.
8. **Low (behavior change for hosts).** The factory's renderer is no longer in `TextView.BackgroundRenderers`, and assigning `renderer.Layer`
   after `Create` no longer moves the underlines. A host that finds the renderer through `BackgroundRenderers.OfType<DiagnosticsRenderer>()`, or that
   hides the underlines by removing it, now does nothing. TombIDE has no such code (searched). Fix: a release note in the changelog, not only the
   guide bullet.
9. **Medium (TombIDE adoption, not a library bug).** TombIDE fills `FindBarLabels` from `TombLib/TombLib.WPF/Resources/Localization/EN/TombIDE.json`,
   which holds the old English texts (`Replace with`, `Match case`, `Show replace`, `Shift+Enter`, `Enter`, `Esc`, ...). The host values win, as the
   batch intends, so TombIDE keeps the old capitalization and key texts, and the two new members `FindBoxPlaceholder` and `ReplaceBoxPlaceholder`
   have no key, so `ControlStringsTests.EveryTextOfAFilledRecord_HasAKeyInTheStringTable` fails on adoption. `Searching` is now the tooltip of the
   counter, which shows `UnknownPosition`. Fix in TombIDE: add the two keys and update the English values when adopting preview.71.
10. **Low (pre-existing, more reachable now).** Enter on a focused button of the bar steps to the next match instead of activating the button.
    The bar's `PreviewKeyDown` (WPF `FindBar.cs:256`) and tunnel `KeyDown` (Avalonia `FindBar.cs:194`) report every focus outside the replace box as
    `FindBox`, so Enter on Close, Replace All, the selection scope switch or Replace runs `Step`. The new Tab order makes those buttons a normal
    keyboard stop. Visual Studio Code activates the focused button. Fix: treat Enter as a step only while the focus is within the query box (and as
    replace within the replace box), and let a focused button handle it.
11. **Low. Previous and next are disabled while a background search runs.** `FindBar.Common.cs:509` requires `!Controller.IsSearching`. In a
    document large enough for the background search, every edit or keystroke that goes over the budget flashes both buttons disabled, and when one
    of them holds the keyboard focus (reachable by Tab now) the engines move the focus off the disabled control and out of the bar, so Esc and Tab no
    longer reach it. The find widget enables them from the match count only. Fix: keep the last finished state while a search runs.
12. **Low (accessibility).** The default `ReplaceBoxName` (`FindBarLabels.cs:17`) is now `Replace`, the same name as the Replace button, so the group
    holds an edit and a button with the same UI Automation name. The counter, a polite live region, now announces `No results` at each open with an
    empty query and `?` at the start of each background search (it said `Searching...`). Fix: keep a distinct box name or add help text, and skip
    the live-region event for the empty-query and searching states.
13. **Low (engine divergence).** The WPF placeholder is an internal attached property (`Wpf/FindReplace/FindBar.cs:64`), so a host that replaces
    the WPF template cannot bind it from XAML, while an Avalonia template binds the public `Watermark`. The WPF placeholder is also not exposed to
    UI Automation. Fix: make the attached property public, or set `AutomationProperties.HelpText` from it as well.
14. **Nit. The Tab tests call `MoveFocus` directly.** The key wiring at `FindBar.Common.cs:1018` is untested, and the tests assert that the walk
    did not wrap, not that the editor got the focus. `MoveFocus` also returns `true` when the `Focus()` call fails, which swallows the Tab. Fix: raise
    a Tab through the bar and assert `editor.TextArea.IsKeyboardFocusWithin` at either end.
15. **Nit.** `shared/Editor/Diagnostics/DiagnosticsRenderer.cs:529` has a blank line right after the opening brace of `DrawUnderlines`, left from
    the extraction.
16. **Nit (doc).** `docs/EditorUsageVisualsGuide.md:136` says that assigning a pen does not redraw, but every pen setter calls `Invalidate()`. The
    text predates the batch; the bullet directly above it was rewritten in this batch.

### Checked and sound

- `FeaturePopupPresenter`: the caret, scroll, press, text and document subscriptions are added once on open and removed in `Close`; a show over an
  open popup subscribes nothing again and recaptures the scroll offset. The press is read in the preview or tunnel stage with handled events
  included, before the caret moves; any WPF button closes.
- In-flight hover after a press: the press supersedes the request, and the completion re-checks `GetHoveredOffset`. Removing `!_isButtonDown` from
  `GetHoveredOffset` fails `PointerPressed_WhileARequestIsInFlight_RejectsItsResult` and
  `GetHoveredOffset_WhileAPointerButtonIsDown_ReturnsNullUntilItIsReleased` on WPF and Avalonia. The 300 ms grace matches the code and the guide. The grace
  that the press arms runs after the close and finds nothing to hide.
- `DiagnosticsOverlay`: inserted above the selection layer and below the text, not hit-testable, unsubscribes from the view on dispose, the detach is
  idempotent (reference guard), the factory's `Detach` disposes it, no double draw when the renderer is also a background renderer, and a document
  replacement keeps the layer valid (same view). Moving the layer to `Below` fails `Draw_UnderASelectionThatCoversTheRange_StillShowsTheUnderline`
  on WPF and Avalonia.
- `EditorThemeColorApplier.Release`: walked apply A / host H / apply B, A / host removal / B, A/B/C released in and out of order, and reverse order;
  all leave the right value. Restoring the unconditional hand-off fails both new tests.
- `TreeListFileClipboard` test hosts release the window or the lock when the constructor throws (test-only change). The contrast test reads real
  brushes and fails on a missing one rather than passing.
- Find bar: host label overrides still win; the new members are in `PublicAPI.Unshipped.txt` in each project that holds the type; the `Shift+F3`, `F3` and
  `Escape` texts name keys the bar handles; the WPF and Avalonia placeholders hide while the box has text; the navigation guide matches the code.
- Test runs on this tree: language features WPF 1123 passed (full project); filtered popup, hover, completion, diagnostics, breadcrumb and contrast
  classes WPF 100 and Avalonia 95 passed; editor find bar, renderer and theme classes WPF 174 and Avalonia 171 passed; `FindBarLabelsTests` 8 passed.
- Not checked: real-input behavior in a running host (no TombIDE run), Avalonia capture semantics during a selection drag outside the view.

## 2026-11-23 (preview.72 batch): d4af149eb..HEAD

The fixes of the Opus verification of preview.71, the three items of the TombIDE adoption (A to C) and the two of the review of its agent bridge (D and E). One commit for a
finding or a small group, and the version `1.0.0-preview.72` is the last commit before this record. A mutation of the source, reverted after the run, shows that each new test fails
without its fix. A mutation that is reverted by moving a file back leaves the file older than the build output, so the next build kept the mutated binary; the mutation script now
touches the file, and the full run was built with `--no-incremental`.

- **Finding 1, fixed in `82d1c9be0`.** The bar takes the focus through the seam: `Focus(NavigationMethod.Tab)` in Avalonia, so `:focus-visible` applies, also for the editor at either end. The
  test reads the class after `MoveFocus`, and fails with the plain `Focus()`.
- **Findings 2 to 4, fixed in `3494fab1a`.** A press that starts in a popup never reaches its text area in either engine (a test raises it on the content and counts the presses that reach the text
  area, and none do), so the `IsInside` filter was dead code and is removed, with the `popupContent` parameter of `SubscribePointerPress`. The presenter and the completion session say whether they hold the
  press handler, and the tests read it after several shows and closes; a test raises `ScrollOffsetChanged` for a layout that kept its offset. Deleting the `Dispose` of the handler and the scroll guard each
  fails a test in WPF and in Avalonia.
- **Findings 5 and 6, fixed in `c9912587f`.** The context version of the pointer source, renamed from the document version, also advances on a caret move, so a hover request in flight is dropped when a key moves the
  caret. A pointer move carries whether any button is down, and the source takes its state from it, so a press whose release another element took no longer keeps the hover off. Each has a test and a mutation.
- **Findings 7, 8, 15 and 16, fixed in `c496a7322`.** `DiagnosticsRenderer.HasAssignedLayer` and `IsAboveSelection` are public. The factory adds the renderer to the background renderers when the host assigned `Layer`, `Selection` included,
  which is the opt-out, and attaches the layer above the selection otherwise, unless the callback attached it itself, which gets no second layer and no exception. The factory remarks and both guides say that the renderer is no
  longer in `BackgroundRenderers` by default. There is no changelog file, because `AGENTS.md` forbids one; this record and the guides carry the note. The blank line and the guide bullet on the pens are fixed.
- **Finding 9** is TombIDE's: it adds the two placeholder keys and updates the English values of `FindBarLabels` when it adopts these packages.
- **Findings 10 to 14, fixed in `82d1c9be0`.** Enter steps only from the query box, replaces from the replace box and is left to a focused button. Previous and next keep the state of the last count while a search runs. The
  replace buttons are named `Replace (Enter)` and `Replace All (Ctrl+Alt+Enter)` beside the box `Replace`. The counter announces only results of a query: not the empty query, not the `?` of a running search and not a position
  that is unknown yet; an attempt to announce a text once was dropped, because a transient state of the controller made it flicker in WPF. The WPF placeholder is a public attached property, and the placeholder is the help text
  of its box in WPF and Avalonia. The Tab tests raise real key events (the modifiers of the keyboard device cannot be pressed in WPF, so Shift+Tab there goes through `MoveFocus`), assert that the editor holds the focus past either end,
  and `MoveFocus` returns `false` when no control takes the focus, so the Tab is left to the engine.
- **A, breadcrumb segment, fixed in `47be137a1`.** The keyed WPF segment style bound its foreground, font family and font size to the ancestor bar. It sets none of them now and overrides the theme style of the platform
  button, which set the foreground itself, so the segment inherits the values through the tree whenever it joins. I could not reproduce the black text with the old binding in a window, an `HwndSource` or a collapsed bar, so the test pins the cause that
  TombIDE named: the segments exist before the template and the tree, and their foreground comes from inheritance (`BaseValueSource.Inherited`), which fails with the old style. The host override of the segment style key can be removed. Avalonia
  already inherited.
- **B, toolbar order, fixed in `c87b24b9c`.** `WithToolbarPlacement(toolbar, beginsGroup, order)` takes an order, `0` by default, and `CommandPlacement.Order` reads it. The surface arranges the buttons of a toolbar by a stable sort, so commands
  without an order keep the catalog order, a negative order goes first, and the menus never change. A separator that `beginsGroup` asks for stays before its command. The guide says so; tests in the surface, the descriptor and both emitters.
- **C, prompt input style, fixed in `2404a7621`.** A WPF host defines a `Style` under `MessageBoxResourceKeys.MessageBoxContentInputStyle`, which the field looks up once it is loaded and sets only when the key resolves, and an Avalonia host styles the
  class `MessageBoxContentInputStyleClass`. Both are in the box guide, with tests for a window and an overlay.
- **D, pipe squatting, fixed in `f36c88b7f`.** `UserPipe.VerifyServer(client)` reads the mandatory label of the connected pipe with `GetSecurityInfo` and refuses a server below the medium level and below the client's own, with
  `UnauthorizedAccessException`; the agent bridge relay and the single instance closer call it after they connect. The tests label a pipe low after its creation, which a process may do for a level at or below its own, and show the relay
  refusing it with exit code 1 before it writes anything. The server end needed no change: an object takes the label of its creator, or the medium level, with no write up. An explicit label at creation needs no privilege (the
  creation through the managed pipe security failed with "A required privilege is not held", which the verification of preview.72 traced to that path and not to the kernel), but it would add nothing for a creator
  of medium integrity, so the server end keeps the default. The bridge guide says so.
- **E, refusal hold, fixed in `d45324919`.** A tracker that every session of the server shares keeps the cooldown, keyed on the cleaned client name and the command, so an agent that reconnects, or a second session of it, is not asked again
  while the hold lasts; another client and another command are asked. The old test that expected a question in another session now expects it for another client. The helper types took the names that the vocabulary guard accepts (`PipeIntegrityReader`,
  `CommandMcpRefusalTracker`, `FakeLowIntegrityServer`).
- **The record of the review.** The guards read `REVIEW_FINDINGS.md`, so the wording of the Opus section changed where a word is a census word or a British spelling; its content did not.
- **Test count.** The full run of the solution, built with `--no-incremental`, reported 29,159 passed, 0 failed and 110 skipped tests in 102 test projects, and no run was aborted. The one change of the tree after that run is this record.
- **Pack.** `dotnet pack Nickelony.slnx -c Release` into the feed of the sibling checkout wrote 98 packages of `1.0.0-preview.72` (98 `.nupkg` and 98 `.snupkg`), and the pack log has no error.

## Verification of preview.72 (Opus)

Independent review of `5516cb0ac..50049195e` (11 code commits and the record). Read the full diff, ran the touched test projects, and ran
throwaway probes (removed after the run; no code change is committed): a Win32 probe that impersonates a low-integrity copy of the test
token, and an Avalonia probe that logs the name changes of the counter's automation peer. Line numbers are those of `50049195e`.

### Findings

1. **Medium (Avalonia accessibility). The counter announces by the live setting of the state before.** `shared/Editor/FindReplace/FindBar.Common.cs:505`
   sets `SummaryPart.Text` before `PublishSummaryToAutomation(announce)` at `:511` sets the live setting
   (`Avalonia/FindReplace/FindBar.cs:119`). Avalonia raises `LiveRegionChanged` from the peer's `Name` change
   (`Avalonia.Win32.Automation.AutomationNode.OnPeerPropertyChanged`: the name changed and `GetLiveSetting() != Off`), which happens
   synchronously inside the `Text` setter, so the event reads the setting of the previous state. The probe logged, for the queries `foo`,
   `absent`, empty and `foo`: `? of 3` live=Off, `1 of 3` live=Off, `No results` live=Polite, `? of 3` live=Off, `1 of 3` live=Off. So a
   result that follows an unknown position (`1 of 3`, or the count that ends a background search) is never announced, and a `?` or an
   empty-query `No results` that follows an announced result is announced: the reverse of what finding 12 asked for. WPF is right (it raises
   the event itself after the setting). `Counter_AnnouncesOnlyTheResultsOfTheQuery` counts the `announce` flag, so it cannot see the order.
   Fix: set the live setting before the text in `ShowSummary`, and pin it with a test that records the live setting at each `Name` change
   of the peer.
2. **Medium. The hand-over of a later instance does not verify its server.** `SingleInstanceGate.SendAsync`
   (`src/Toolkit/Nickelony.Toolkit.SingleInstance/SingleInstanceGate.cs:251-255`) connects and writes the command line without
   `UserPipe.VerifyServer`. A low-integrity process that serves the gate's pipe name while the application is closed makes `TryAcquire`
   fail (the first instance cannot be created), and the next start then hands its command line (file paths) to the squatter, which
   acknowledges it, so the start ends as `Delivered` and no window opens. With the check it would end as `HeldByAnotherOwner` and start
   without the gate. The batch names the relay and the closer; the README and the method doc say a client calls it after every connect, and
   the third client of the library does not. Fix: call it after the connect in `SendAsync` (the existing `UnauthorizedAccessException`
   catch already maps to `HeldByAnotherOwner`) and add a squatter test there.
3. **Low. A label that cannot be read escapes both callers as `InvalidOperationException`.** `PipeIntegrityReader.ReadLabel` throws it
   (`PipeIntegrityReader.cs:55`), and so does `OfCurrentProcess` (`:104`). The probe shows a concrete case: after the server calls
   `DisconnectNamedPipe`, the client still reports `IsConnected` and `GetSecurityInfo` returns 233 (`ERROR_PIPE_NOT_CONNECTED`). The relay
   catches only cancellation, timeout and `UnauthorizedAccessException` around the connect (`CommandMcpRelay.cs:67-87`), so the agent's
   process ends with an unhandled exception instead of exit code 1 and a sentence, which its doc promises; the catch of the closer at
   `SingleInstanceCloser.cs:115` lacks it too, so `RequestAsync` faults although it "never faults for an I/O failure of a pipe". A server
   of the library never disconnects (no `Disconnect()` in `src`), so the path needs a foreign server. Fix: map a failed read to
   `UnauthorizedAccessException` in `VerifyWindowsServer` (fail closed) and document it, or catch it in both callers.
4. **Low. No test pins the call in the closer.** No test of `Nickelony.Toolkit.SingleInstance.Tests` serves a low-labeled close pipe
   (searched for the label helpers and `VerifyServer`), so deleting `UserPipe.VerifyServer(client)` at `SingleInstanceCloser.cs:85` passes.
   Fix: a closer test with the low-labeled squatter of the relay test, expecting `Failed` and no request written.
5. **Low (WPF visuals). The segment style loses the content alignment of the theme.** `OverridesDefaultStyle=True`
   (`LanguageFeatures.Wpf/Themes/BreadcrumbBar.xaml:37`) drops every setter of the platform `Button` style, not only its foreground:
   `HorizontalContentAlignment` and `VerticalContentAlignment` fall back to `Left` and `Top` from `Control`. The segments stretch to the
   height of the horizontal panel, so a segment whose content is shorter than the tallest one (a name without an icon beside one with an
   icon) now sits at the top instead of the middle. Found by reading; not measured in a window. Fix: add `Center` setters for both
   alignments to the segment style.
6. **Nit (doc). An explicit label at creation needs no privilege.** The probe created pipes with `CreateNamedPipe` and the descriptors
   `D:(A;;GA;;;OW)S:(ML;;NW;;;ME)` and `...;;;LW)` from an unprivileged medium process, and both carried the label. The privilege error
   that the batch saw comes from the managed `PipeSecurity` path, not from the kernel. `UserPipe.cs:26` and the preview.72 record state it
   as a general rule. The default is still the right choice (a creator at medium or above gets no label, which reads as medium), so only
   the sentence is wrong.
7. **Nit (doc). The separator of the refusal key can occur in a client name.** `CommandMcpRefusalTracker.cs:57` says the cleaned name never
   holds the control character `\u0001`, but `SanitizeClientName` only collapses white space (`char.IsWhiteSpace('\u0001')` is `false`).
   No real collision follows, because the other half would have to be a command id holding `\u0001`; reword the comment, or strip control
   characters in the cleaning, which would also keep them out of the approval dialog.
8. **Nit. The hold table only shrinks on a lookup.** An expired entry leaves `_refusedAt` only when the same client asks for the same
   command again (`CommandMcpRefusalTracker.cs:30`, `:50`), and the table now lives as long as the server instead of a session. Growth is
   bounded by the refusals a user clicks, so it is harmless; pruning expired entries in `Record` would bound it by the cooldown.
9. **Nit (tests).** `CreateServer_OnWindows_GivesThePipeALabelThatDeniesWritesFromBelow` (`UserPipeTests.cs:129`) reads the fallback of
   the reader for a pipe with no label, `(Medium, NoWriteUp)`, so it passes whatever the pipe denies; the probe confirmed the denial itself
   (a low thread can neither add an instance to, nor open for write, a medium pipe). The relay test keeps a debugging message
   (`CommandMcpRelayTests.cs:210`) and an unused `accepted` task.
10. **Nit. A blank line was added while one was removed.** `DiagnosticsControllerFactory.cs:110-111` now has two blank lines after
    `IDisposable? overlay = null;`.
11. **Nit (handles).** `VerifyServer` passes `SafePipeHandle.DangerousGetHandle()` (`UserPipe.cs:163`) without `DangerousAddRef`, so a
    dispose on another thread during the check could reuse the handle value; `OfCurrentProcess` reads `WindowsIdentity.GetCurrent()`
    (`PipeIntegrityReader.cs:93`), which is the thread token while a thread impersonates. Neither is reachable from the callers today.

### Checked and sound

- **D, the label check.** The ACL and ACE offsets (count at 4, ACEs at 8, mask at 4 and SID at 8 of the ACE) and the read of the last
  sub-authority are right; no SACL or no label ACE reads as medium; the descriptor is freed, and nothing leaks on the error path. The probe
  confirmed the premises on this machine: a pipe that a low-integrity token creates carries the low label; that token can neither raise the
  label to medium nor remove it (both `SetSecurityInfo` calls failed, and the label stayed low); a low squatter passes the owner check of
  `CurrentUserOnly`; a low token can neither add an instance to a medium pipe nor open it for write; an out-only client can read the label.
  The comparison: a medium client accepts a medium server, a high client accepts a medium server (an unelevated squatter is still refused
  by the owner check), a low client accepts low or above, and `System` passes. The closer refuses a legitimate instance only when that
  instance itself runs at low integrity, which is the intent. The relay test fails without the call (exit code 0 after the squatter reads
  the input).
- **E, the hold.** One tracker per tool set, shared by every session; `Record` and `GetRemaining` lock; the clock is the monotonic
  timestamp of `TimeProvider`; zero turns it off; the cooldown check and the record use the same cleaned name. A spoofed name can only hold
  back the questions of the client it names, which fails closed (the command does not run); a new name escapes a hold, which a reconnect
  already did before, so the hold guards against floods of dialogs and is not a security boundary. Clients without a name share one key.
- **B, toolbar order.** A stable `OrderBy` per toolbar after the walk of the catalog, so equal orders keep the catalog order and the menus
  are untouched; the separator travels with its command, and a leading one is dropped; the API files list the new signature and `Order`.
  The new parameter of `WithToolbarPlacement` is a binary break for code compiled against preview.71, acceptable in a preview.
- **C, input style.** WPF resolves the key once at construction and again on each `Loaded`, and sets the style only when it resolves (no
  local value otherwise, so an implicit style of the host still applies); its `Loaded` handler runs before the one of the hint, so the
  hint reads the new padding. Avalonia adds the class, which reaches the field because its style key is `TextBox`.
- **A, breadcrumb.** The test fails with the old binding setters (the foreground is then not `Inherited`); `Focusable=false` makes the
  lost focus visual moot.
- **Fixes 1 to 16 of preview.71.** The Avalonia focus goes through `Focus(NavigationMethod.Tab)`; the removal of the popup filter is backed
  by a test that routes a press from the content and counts none at the text area; the press and scroll guards and the caret version are
  pinned; `_isButtonDown` follows each move; the attach of the factory is idempotent, and `HasAssignedLayer` is the opt-out; Enter is left to
  a focused button, and both `Button` and `ToggleButton` take Enter in WPF (`KeyboardNavigation.AcceptsReturn` is `true` for `ButtonBase`);
  the steps keep their state while a search runs; the names are distinct; the WPF placeholder is public and is the help text in WPF and in Avalonia.
- **The dismissal table.** `docs/EditorLanguageFeaturesPopupDismissalGuide.md` matches the code: the hover alone reacts to the pointer
  leaving (at once, or after the grace of 300 ms with `KeepOpenOverPopup` unless the pointer is over the popup); the signature help is
  created with `PointerPress` only, and the completion session reads no leave, so both stay; the code-action menu stays. The flags of the
  hover are `TextChange | CaretMove | Scroll | PointerPress` (`HoverPresenter.cs:155`), as the table says. No mismatch found.
- **Test runs on this tree.** UserPipes 30, Commands.Mcp 291, SingleInstance 58 (3 skipped), Commands.Surface 38, Commands 456,
  Commands.Surface WPF 24 and Avalonia 36; filtered find bar and renderer classes WPF 161 and Avalonia 159; filtered popup, hover,
  completion, diagnostics, breadcrumb and parity classes WPF 653 and Avalonia 638; MessageBox WPF 188 and Avalonia 183; all passed.
- Not checked: a real low-integrity process (the probe impersonates a low token on a thread, which the kernel treats the same way for
  creation and access checks), a screen reader run, and the breadcrumb layout in a window.

## 2026-11-24 (preview.73 batch): 3b6164e1d..HEAD

The fixes of the Opus verification of preview.72. One commit for a finding or a small group, and the version `1.0.0-preview.73` follows them. A mutation of the source,
reverted after the run, shows that each new test fails without its fix, and the mutated file is touched after the revert so that the next build does not keep the mutated binary.

- **Finding 1, fixed in `e8cfb967a`.** `ShowSummary` sets the live setting before the text, so Avalonia, which raises the live region event from the change of the name of the peer, reads the setting
  of the new state. In WPF the event stays after the text, in its own step, because a client reads the name once it gets the event. A test of the Avalonia project listens to the
  `PropertyChanged` event of the peer of the counter and records the live setting at each name change: a count after a search is announced, and the question mark of a running search and the empty-query
  `No results` are not. Moving the setting after the text fails it.
- **Finding 2, fixed in `573a0e614`.** `SingleInstanceGate.SendAsync` calls `UserPipe.VerifyServer` after it connects, so a server of low integrity ends the hand-over as `HeldByAnotherOwner` and reads nothing
  of the arguments. The squatter that the relay test used moved to the shared test support and is linked into the three test projects. Deleting the call fails the test.
- **Findings 3, 4 and 11, fixed in `35260282c`.** A label that cannot be read, for example after the server called `DisconnectNamedPipe` (error 233), ends `VerifyServer` as `UnauthorizedAccessException`
  with the failed read as its inner exception, and the callers keep their contracts: the relay ends with the exit code 1 and a sentence, the closer answers `Failed`, and the hand-over answers `Failed`.
  The race of a server that hangs up at once ends inside the connect (`InvalidOperationException` of the owner check) or inside the check, so the three callers handle both, and their tests run the race
  of 100 or more rounds, which fails without the handling of the callers; the deterministic test of the mapping is the one of `VerifyServer` after an explicit `Disconnect`. A closer test serves the close pipe
  with the low label and expects `Failed` with the refusal and no byte of the request; deleting the `VerifyServer` call of the closer fails it. The check references the handle for as long as it reads the label,
  and the level of the client is read from the token of the process, not from the one of the thread, which a test pins with a thread that impersonates a token of low integrity.
- **Finding 5, fixed in `02c736b96`.** The WPF segment style has `Center` setters for both content alignments, which the platform button style had set and `OverridesDefaultStyle` dropped. A test
  puts a segment without an icon beside one with a tall icon and measures the middle of the name against the middle of the segment. Removing the setter moves the name to the top.
- **Findings 7 and 8, fixed in `7943e0875`.** The key of the refusal hold is the pair of the name and the command, with no separator that a name can hold. Recording a hold drops the ones that are over, so
  the table is bounded by the cooldown.
- **Finding 9, fixed in `351e533f8` and `35260282c`.** The test of the label of the server end reads the access check of the system: a thread that impersonates a token of low integrity can neither open the pipe to write nor add an
  instance to it, and the process can connect. The relay test lost its debugging message and its unused task.
- **Finding 10, fixed in `86c119641`.** The doubled blank line is gone.
- **Finding 6 (the claim about the label).** A label that is set at creation needs no privilege, as the review showed with `CreateNamedPipe`; the failure of preview.72 came from the managed pipe security path. The
  sentence in `UserPipe` and the record of preview.72 are corrected, and the default label stays: a creator of medium integrity or above gets none, which reads as medium, and a creator of low integrity gets the low one.
- **A guard failure of the full run, fixed in `c11619a0e`.** The helper type of the tests that impersonates a token of low integrity sat outside a TestSupport folder under a name with no word of the test vocabulary, which two
  guards of `Nickelony.Repository.Tests` reported. It moved to the `TestSupport` folder of the UserPipes tests as `LowIntegrityTestHelpers`.
- **Test count.** The full run of the solution, built with `--no-incremental`, reported 29,169 passed, 110 skipped and 2 failed tests in 102 test projects, and no run was aborted. The two failures were the guards above; after the move
  `Nickelony.Repository.Tests` passes with 293 tests, and the UserPipes (32), Commands.Mcp (294) and SingleInstance (62, 3 skipped) projects pass, so the tree has 29,171 passed and no failed test.
- **Pack.** `dotnet pack Nickelony.slnx -c Release` into the feed of the sibling checkout wrote 98 packages of `1.0.0-preview.73` (98 `.nupkg` and 98 `.snupkg`), and the pack log has no error.

## Verification of preview.73 (Opus)

Independent review of `3b6164e1d..6639744c8` (9 code commits and the record). Read the full diff, ran the touched test projects, and ran
throwaway mutations of the source and of one test (each reverted with `git checkout` or a copy, the file touched after the revert, and the
projects run again clean). No code change is committed. Line numbers are those of `6639744c8`.

### Verdicts on the findings of preview.72

1. **Fixed.** `ShowSummary` publishes the live setting before the text (`FindBar.Common.cs:506`), the template path does the same
   (`:360`), and WPF raises its event after the text in `RaiseSummaryChanged`. Moving the setting back after the text fails
   `Counter_EachNameIsAnnouncedByItsOwnState_ResultsOfTheQueryOnly`; the WPF find bar classes pass either way, as they should.
2. **Fixed.** `SendAsync` calls `VerifyServer` after the connect (`SingleInstanceGate.cs:260`). Deleting the call fails the squatter
   test (by its 30 s timeout, since the squatter never acknowledges; see new finding 4).
3. **Fixed for the relay and the closer; the hand-over keeps a gap (new finding 1).** `VerifyWindowsServer` maps a failed read to
   `UnauthorizedAccessException` with the read as the inner exception (`UserPipe.cs:223`); a failed read of the client level maps there
   too, which fails closed. Disabling the mapping fails `VerifyServer_ALabelThatCannotBeRead_IsRefusedAsUnverifiable` (error 233). The
   relay and the closer keep their contracts (exit 1 with a sentence; `Failed`). The new `InvalidOperationException` catches are needed:
   with them disabled, the runtime's owner check inside `ConnectAsync` (`NamedPipeClientStream.ValidateRemotePipeUser` through
   `NativeObjectSecurity.CreateInternal`) escapes as "The pipe has been disconnected." when the server hangs up first. They swallow
   nothing they should not: no codec of the single-instance library throws the type, the relay's catch covers only the connect and the
   check, and the one subclass that could also land there, `ObjectDisposedException`, needs a dispose of the local client, which nothing
   does.
4. **Fixed.** Deleting `UserPipe.VerifyServer(client)` in the closer fails
   `RequestAsync_WhenAProcessOfLowIntegrityServesTheClosePipe_FailsAndNeverWritesTheRequest`, at its 1 minute timeout rather than by an
   assertion, because the squatter never answers (new finding 4).
5. **Fixed.** Both content alignments are `Center` (`BreadcrumbBar.xaml:39-40`). Removing the vertical setter fails
   `Segment_WithoutAnIconBesideOneWithATallIcon_KeepsItsNameInTheMiddle` in WPF; the shared test passes in Avalonia, whose segments keep the
   alignment of the theme.
6. **Fixed.** The remark of `UserPipe` now says what the kernel does; the remark of the fake squatter says why it labels after creation.
7. **Fixed.** The key is a value tuple with ordinal string equality, so no separator exists to collide. By reading, the old joined key
   would fail the first assertion of `RefusalHold_NeverMixesTheTwoNames_WhateverCharactersTheyHold` (both pairs join to `a\u0001b\u0001c`);
   that mutation was not run.
8. **Fixed.** `Record` removes the expired holds under the lock before it adds one, with the same `<= 0` test as `GetRemaining`; removing
   the prune fails `RefusalHold_DropsTheHoldsThatAreOverWhenItRecordsAnother_ForTheLifeOfTheServer`. The lock covers `Record`,
   `GetRemaining` and `Count`; the clock is the monotonic timestamp of the `TimeProvider`, and the tool set and its sessions share the one
   tracker on `TimeProvider.System`, so no session mixes clocks.
9. **Fixed.** The access-check test is a real check: the DACL of the server end grants the user `FullControl`, so the denial of both the
   write open and the new instance on the low thread comes from the label, and the same client connects at the level of the process. The
   relay test lost the debugging message and the unused task.
10. **Fixed.** One blank line is left.
11. **Fixed.** `DangerousAddRef` sits inside the `try` with `isReferenced` checked in the `finally` (`UserPipe.cs:167-179`), the canonical
    pairing: a closed handle throws `ObjectDisposedException` (an `InvalidOperationException`, which every caller handles) with nothing to
    release, and every later path (the read, the mapping, the refusal) releases once. `OfCurrentProcess` opens the process token with
    `TOKEN_QUERY` and closes it in a `finally`. With the old `WindowsIdentity.GetCurrent()` restored,
    `OfCurrentProcess_OnAThreadOfLowIntegrity_ReportsTheLevelOfTheProcess` fails, so the test pins the token of the process.

### New findings

1. **Low. A server of this user that disconnects at once ends the hand-over as `HeldByAnotherOwner`, not `Failed`.** The read that fails
   after `DisconnectNamedPipe` becomes an `UnauthorizedAccessException`, which `SendAsync` maps to `HeldByAnotherOwner`
   (`SingleInstanceGate.cs:280`), the outcome after which "the instance can start without the gate". Narrowing the assertion of
   `AServerThatHangsUpAtOnce_EndsTheHandOverAsFailed_InsteadOfFaulting_EverySingleTime` (`SingleInstanceGateTests.cs:248`) to `Failed`
   alone failed in round 0 with `HeldByAnotherOwner`. So the record ("the hand-over answers `Failed`") and the test name are wrong, and the
   test accepts both outcomes, so it pins only that the hand-over does not fault. The owner of the library never disconnects: with `Dispose`
   in place of `Disconnect`, all 400 rounds ended as `Failed`. The case therefore needs a foreign server of the same user at medium
   integrity, which is trusted anyway, and its impact is a second window instead of a hand-over. Related doc gap: the doc of the outcome
   (`SingleInstanceSendOutcome.cs:24`) and the table of `docs/SingleInstanceGuide.md` still say only "another user or an elevated process",
   and neither names the low-integrity squatter that the remark of `SendAsync` now names. Fix: in `SendAsync`, map an
   `UnauthorizedAccessException` whose inner exception is the failed read to `Failed` (or have `VerifyServer` throw a distinguishable
   type for an unverifiable server), make the test expect `Failed` alone, and add the squatter to the enum doc and the guide table.
2. **Low (tests). The relay race test does not pin its catch in a run of the whole project.** With the relay's `InvalidOperationException`
   catch disabled (`CommandMcpRelay.cs:89`), `AServerThatHangsUpAtOnce_EndsTheRelayWithOneAndASentence_EverySingleTime`
   (`CommandMcpRelayTests.cs:220`) failed in each of five filtered runs, but the whole project passed three times (294 passed): under the
   load of the other tests every round of the relay loses the race on the label read and none on the owner check. The closer and gate race
   tests did fail in a run of their whole project. Fix: run the relay race apart (`[DoNotParallelize]`) and with more rounds, or give it a
   deterministic hook, and say in the record that it pins the catch only when it runs alone.
3. **Nit. The relay names the wrong cause for a hang-up seen by the label check.** A server that hangs up after the owner check reaches the
   `UnauthorizedAccessException` catch (`CommandMcpRelay.cs:81`), whose sentence says the pipe "is not open to the current user or is
   served by a process of lower integrity"; only the earlier hang-up gets "closed the connection at once". The exit code is right. Fix:
   use the hang-up sentence when `exception.InnerException is InvalidOperationException`.
4. **Nit (tests). The squatter tests of the gate and the closer fail by timeout, not by assertion.** Without the check, the gate test waits
   out its 30 s timeout and the closer test its 1 minute timeout. Fix: a short bounded read on the squatter, or a small answer timeout in
   the closer test, so the failure says what the squatter received.
5. **Nit.** The Avalonia `RaiseSummaryChanged(bool announce) { }` (`Avalonia/FindReplace/FindBar.cs:124`) keeps an unused parameter so the
   shared call compiles; a `partial void` pair would state that intent.

### Checked and sound

- The level of the client comes from `OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY)`, which the low-integrity thread of the test may
  open because the DACL of the token names the same user and a read passes the label. A thread that impersonated another user could be
  denied, which then fails closed; no caller does that.
- The closer keeps `TimeoutException` and cancellation ahead of the widened catch, so their outcomes are unchanged.
- The live-region fix also sets the `AccessibilityView` before the name, so the Avalonia peer joins the content view before it announces.
- **Test runs on this tree (all clean after the reverts):** UserPipes 32, Commands.Mcp 294, SingleInstance 62 (3 skipped); find bar classes
  WPF 89 and Avalonia 89; breadcrumb classes WPF 34 and Avalonia 32; `Nickelony.Repository.Tests` after this record; all passed.
- Not checked: a real low-integrity process, a screen reader run, and the breadcrumb in a window.

## 2026-11-24 (preview.74 batch): 953844ac1..HEAD

The leftovers of the Opus verification of preview.73 (its new findings 1 to 5) and five items of the hosts: the content factory of a toolbar, the literal lines of the save pass, the case of the
`.editorconfig` globs, the cost of the tree list and the cost of the tabs. One commit for an item or a small group, and the version `1.0.0-preview.74` follows them. A mutation of the source, reverted after the
run, shows that each new test fails without its fix, and the mutated file is touched after the revert so that the next build does not keep the mutated binary.

- **New finding 1, fixed in `f5c8922ef`.** `SendAsync` ends a hand-over to a server whose label cannot be read as `Failed`: an `UnauthorizedAccessException` that carries the failed read as its inner exception is the
  mark of an unverifiable server, and the one of a refused server has none. The outcome doc, the remark of `SendAsync`, the remark of `VerifyServer` and the table of `docs/SingleInstanceGuide.md` say so, and name the
  squatter of low integrity as the case of `HeldByAnotherOwner`. The hang-up test expects `Failed` alone in every one of its 400 rounds; with the catch of the inner exception removed, a round ends as `HeldByAnotherOwner`.
- **New finding 4, fixed in `f5c8922ef`.** The squatter tests of the gate and the closer start `FakeLowIntegrityServer.CountWhatTheClientWritesAsync`, which accepts, reads for at most a second and hangs up, so
  a missing `VerifyServer` call ends the test at once with "The squatter read bytes of the arguments" (33 to 40 ms) and not at a timeout of 30 or 60 seconds.
- **New finding 5, fixed in `e81e8febf`.** `RaiseSummaryChanged` is a `partial void` of the shared find bar, declared in the shared file and implemented in WPF only, so Avalonia has no stub and no unused parameter.
- **New findings 2 and 3, fixed in `57593ab26`.** The relay has an internal overload with the connect as a parameter. Two tests end that connect where a server that hangs up fails it: after the connect, at the
  read of the label of a server that disconnected (a deterministic `UnauthorizedAccessException` with the failed read as its inner exception), and with the `InvalidOperationException` of the owner check of the
  runtime. Both pin the sentence "closed the connection at once", which the label path now gets too, and not the sentence about the lower integrity. Removing the `InvalidOperationException` catch fails the second test
  in any run, alone or in the whole project, so the real race of 100 rounds is only the end-to-end run of the same code.
- **Item 2, fixed in `0f3013049`.** `CommandSurfaceEmitter.CreateToolbar` takes `createContent`, a `Func<SurfaceCommand, object?>` after `createIcon`, which keeps every existing call compiling. A
  `SurfaceCommand` has a `Placement`, the `CommandPlacement` that put it on its menu or toolbar (`null` in a context menu), so a host keys a label by `CommandId` and `Placement.Container` and not by the icon key.
  A button takes what `createContent` returns, else the icon of `createIcon`, else the title.
- **Item 3, fixed in `4ead06330`.** `SavePassOptions.LiteralLines` (lines whose trailing whitespace is part of a literal, such as a multi-line string) and `SavePassOptions.ExtraCaretLines` (the carets of the other views of
  the document) are sets of 1-based line numbers of the text before the pass. The planner spares them beside the lines of the carets, and `ApplySavePass` passes them through its options. Removing either union fails a
  planner or an editor test in WPF and in Avalonia.
- **Item 4, fixed in `a1a4e858d`.** The reader finds out per folder whether the file system ignores case, by looking for the `.editorconfig` file under the upper case spelling of its name, and parses the globs of that
  file with `RegexOptions.IgnoreCase`; elsewhere the match stays case-sensitive. On Windows a `[SRC/*.CS]` section applies to `src/a.cs`. Tests cover the matcher with and without the option on any platform, the
  reader on Windows, and the reader on any platform against what its folder reports.
- **Item 5, fixed in `253417a9c`.** The profile showed that the cost was not in the rows but in how often the view read them. A `Reset` that reloads and expands 500 folders reported a change of the rows 501 times, and
  the view bound its rows 501 times; the controller now publishes once at the end of a change of the source, with the filter marked stale at once so that a read in between sees the new tree. A filter text that extends the
  one before it in the same mode over an unchanged tree reads the labels of the rows that matched before and no others (`FilteredRowList.Narrow`); a shorter text, another mode, a change of the tree or a closed filter walks the
  tree again. The equivalence of the two paths is tested for both modes over typed and pasted texts.

  | Workload (500 roots with 11 files each, expanded, 6,000 rows) | Before | After |
  | --- | --- | --- |
  | `Reset` of the source, WPF `TreeListView` | 280, 350 and 445 ms, 501 publishes | 18, 5 and 5 ms, 1 publish |
  | The same `Reset`, controller alone | 0 to 10 ms, 501 publishes | 0 to 8 ms, 1 publish |
  | `DescribeItem` reads for the texts `r`, `r1`, `r12`, `r123`, `r123-`, `r123-c1` | 6,000 for each | 6,000, 6,000, 1,221, 121, 11, 11 |
  | `SetFilterText` of five texts, WPF view with a cheap `DescribeItem` | 21, 10, 6, 2 and 18 ms | 24, 7, 4, 1 and 16 ms |

  The filter of 0.4 to 0.5 s over 5,053 rows did not reproduce with a descriptor that costs nothing: the library part of a text, one walk and one publish, is a few milliseconds, so the cost the host saw is most likely the
  cost of its own `DescribeItem` for every node, once per keystroke. Narrowing cuts those calls to the rows that matched, and the first text of a filter still reads each label once. The tests count the notifications and the label
  reads, and two `Performance` tests bound the reload and the typing of seven characters over 6,000 rows at 120 ms (a reload took 280 ms or more before the fix, and takes a few milliseconds after it). With the batching removed,
  the count test fails in WPF and in Avalonia and the budget test of the reload fails in WPF.
- **Item 6, no change to the templates; test added in `b1d1dc25d`.** Opening a tab at thirty open tabs takes about 5 to 7 ms to reconcile and 13 to 20 ms to lay out (median 17 ms), against about 5 ms to lay out at three
  to seven tabs, so the cost of a new tab grows with the tabs that are open. Four experiments on the adapter left that time where it was, each over four runs of the tabs 21 to 30: a tab template with only a content
  presenter (15 to 19 ms), the tab template without its accent border and its triggers (14 to 21 ms), the stock `DocumentPaneTabPanel` in place of the strip of the adapter (13 to 18 ms) and the stock header template
  in place of the one of the adapter (16 to 23 ms). Before a layout pass only the new tab and the tab that was selected before it have an invalid measure, and a tab holds 20 elements. The remaining growth is inside AvalonDock
  (Dirkster), so nothing was changed there or in the adapter, and `docs/DockingGuide.md` records the finding. `AvalonDockTabLayoutTests` pin the elements of a tab at 30 or fewer, the tabs that a new tab invalidates at two
  or fewer (a title that changes on every reconcile fails it) and the time of opening thirty tabs at 8 seconds (about 1.1 s with the settles).
- **Test count.** `dotnet build Nickelony.slnx --no-incremental` ended with 0 errors, and `dotnet test Nickelony.slnx --no-build` reported 29,224 passed, 110 skipped and 0 failed tests in 102 test projects, with no run aborted; the
  `Nickelony.Repository.Tests` guards passed in it and run again after this record. `dotnet test` takes no `--no-incremental`, so the full rebuild is the build step before it.
- **Pack.** `dotnet pack Nickelony.slnx -c Release` into the feed of the sibling checkout wrote 98 packages of `1.0.0-preview.74` (98 `.nupkg` and 98 `.snupkg`), and the pack log has no error.

## Verification of preview.74 (Opus)

Independent review of `953844ac1..deb0ffef0` (9 code commits and the record). Read the full diff and the code around it, ran the touched test
projects, and ran throwaway mutations of the source and throwaway probe tests (each reverted from a copy, the file touched after the revert,
and the project run again clean). No code change is committed. Line numbers are those of `deb0ffef0`.

### Verdicts on the findings of preview.73

1. **Fixed.** `SendAsync` returns `Failed` for an `UnauthorizedAccessException` that carries an inner exception
   (`SingleInstanceGate.cs:267`). Only `VerifyWindowsServer` builds one (`UserPipe.cs:227`). The denials that mean another owner carry none
   and still end as `HeldByAnotherOwner`: the refusal of the label (`:231`), the owner check of the runtime inside `ConnectAsync`, and an
   access-denied open. The hang-up test expects `Failed` alone in 400 rounds and passed.
2. **Fixed.** The connect is a parameter of an internal overload (`CommandMcpRelay.cs:49-58`). The public `RunAsync` is unchanged and
   `ConnectAndVerifyAsync` is private, so the hook is test-only. The second test throws the type of the runtime by hand, so it pins the
   catch and not the runtime. The squatter test still pins that the production connect calls `VerifyServer`.
3. **Fixed.** The refusal sentence takes only an exception without an inner one (`CommandMcpRelay.cs:91`). The label path of a hang-up gets
   the hang-up sentence (`:99`).
4. **Fixed.** `CountWhatTheClientWritesAsync` reads for at most a second and hangs up, so a missing check ends by the assertion.
5. **Fixed.** `partial void RaiseSummaryChanged` (`FindBar.Common.cs:522`). The argument of the call has no side effect, so dropping the call
   in Avalonia changes nothing.

### New findings

1. **Medium. Narrowing is wrong in `Fuzzy` mode when the earlier text has no piece or ends in a quoted piece.** `Rebuild` narrows whenever
   the new text starts with the built text in the same mode (`TreeListFilterTracker.cs:163-164`). `FuzzyMatcher` drops `*`, the ellipsis,
   `"` and whitespace (`FuzzyMatcher.cs:278`). A text made only of those has no piece and matches no label, so the list built for it is
   empty and every longer text narrows that empty list. A part in quotes needs a contiguous run (`:239`), and an unquoted continuation
   loosens it to a subsequence. Three probe rows added to `TypingATextOneCharacterAtATime_ShowsWhatTheWholeTextShowsAtOnce` failed:
   `*` then `*r`, a space then ` r` (typed shows no row, pasted shows the matches), and `"r1"` then `"r1"2` (typed misses `root12`,
   `src12` and others). Scenario: a user types `*.cs`, or a leading space, into a fuzzy filter and sees an empty list until the text is
   deleted back to the start. The guide sentence "matches a subset of its rows" (`docs/TreeListGuide.md:104`) is false for these texts.
   `Substring` mode is sound, because an ordinal ignore-case `IndexOf` of a longer text implies the one of its prefix. Fix: in `Fuzzy` mode
   narrow only when the built text has at least one piece and holds no `"`. Under those two conditions each earlier piece stays, its last
   one only grows, and new pieces only add constraints. Add the three rows to the equivalence test.
2. **Low. A walk that throws leaves a partial list that the next keystroke narrows.** `Build` and `Narrow` clear the list first, and
   `Rebuild` records `_builtText` only after a walk that returns (`TreeListFilterTracker.cs:158-181`). When `DescribeItem` throws mid-walk,
   the list holds part of the rows, `_isStale` stays `true`, and `_builtText` still names the last good text with no tree change. The next
   read then narrows the partial list, so the rows the walk did not reach stay hidden until the text is shortened or the tree changes.
   Before this batch the next read walked the tree again. Not run. Fix: clear `_builtText` before the walk and set it after it returns.
3. **Low (tests). Two load-bearing parts of the narrowing are not pinned.** (a) Removing `_builtText = null` for an empty text
   (`TreeListFilterTracker.cs:79-80`) passed all 321 tests of `Nickelony.Toolkit.TreeList.Tests`. A probe failed under that mutation and
   passed without it: `SetFilterText("r1")`, `SetFilterText("")`, `SetFilterText("r12")` against a fresh controller, where the new empty
   list is narrowed to nothing. (b) Removing `matched[index] &&` (`FilteredRowList.cs:171`) also passed all tests; it makes a narrow read
   the labels of the kept ancestors too. `AnExtendedText_ReadsOnlyTheLabelsOfTheRowsThatMatchedBefore` bounds the reads by `kept`, the
   count of all kept rows with the ancestors (`TreeListControllerFilterNarrowingTests.cs:87`). So it does not pin "the rows that matched
   before and no others" that its name and the record state. Fix: add the empty-text probe, and bound the reads by the matches of the
   earlier text. The mode check and the tree-changed check are pinned: removing them failed 2 and 8 tests.
4. **Low (doc). "Once" holds for a source whose children are in memory.** `ApplySourceChange` (`TreeListController.cs:1192`) batches what
   happens synchronously inside the change. A folder that the change expands through `GetChildrenAsync` loads later, outside the batch,
   and publishes on its own as before. That includes every folder of `FileTreeSource`, whose `TryGetChildren` is `false` for a directory.
   A `Reset` of a `FileTreeSource` keeps the nodes of the surviving folders without a reload, so the common case does not regress. A host
   whose slow reload comes from asynchronous folder loads gains nothing, though, and the guide (`docs/TreeListGuide.md:63-64`) promises one
   change for a `Reset` that reloads and expands hundreds of folders. Fix: say "of a source that holds the children in memory", or
   coalesce the publishes of load completions per dispatcher turn.
5. **Nit. The case probe of `.editorconfig` misreads a case-sensitive folder that holds both spellings.** Ran against a folder with
   `fsutil file setCaseSensitiveInfo ... enable`: `[*.CS]` does not apply to `a.cs` there, which is right. Add an unrelated
   `.EDITORCONFIG` beside the file and the section applies (`EditorConfigReader.cs:117`). The probe also judges only the folder of the
   file, while a glob can match below it in a subfolder of other case sensitivity, such as a WSL folder inside a Windows tree. Both cases
   are rare. Fix if wanted: count the entries named `.editorconfig` in any case (`MatchCasing.CaseInsensitive`). Two entries mean a
   case-sensitive folder.
6. **Nit (compatibility). `CreateToolbar` changed its signature instead of gaining an overload** (`CommandSurfaceEmitter.cs:109`). Calls
   still compile. An assembly built against preview.73 that calls the three-parameter method gets `MissingMethodException` against
   preview.74, though, and a method-group conversion to the old delegate shape no longer compiles. That is acceptable for an unshipped
   preview API, and the record says only "compiling". Keep a forwarding three-parameter overload if prebuilt host plugins must load across
   previews.
7. **Nit (doc).** (a) The new guide paragraph says that `SendAsync` "writes only to a server at medium integrity or above"
   (`docs/SingleInstanceGuide.md:78`). `Accepts` also takes a server at the level of the client (`PipeIntegrityReader.cs:41`), so an
   instance of low integrity hands over to an owner of low integrity. (b) The doc of `Failed` (`SingleInstanceSendOutcome.cs:18`, guide
   `:72`) names a hang-up only. Any failed read maps there, including a failed read of the client's own token. (c) The comment of the timing
   test says that a tab takes "about forty milliseconds" at thirty tabs (`AvalonDockTabLayoutTests.cs:114`). The record measures 5 to 7 ms
   to reconcile and 13 to 20 ms to lay out.

### Checked and sound

- **Publish once.** `Publish` cancels an edit whose row is gone, bumps `Version`, records `_lastFocusIndex` and raises `StateChanged`.
  Selection, expand state and keys live in the trackers, not in handlers, and a view reads the rows once at the end. `HandleNodesRemoved`
  inside a batch picks the next focus from the index before the change, not from an intermediate one, which is the row the user saw.
  Nested changes keep a depth, and a change that throws still publishes in the `finally`.
- **Narrowing against the tree.** The kept list does not depend on the expand state. Expand and collapse call `_changed`, which forces a
  full walk. An item that changes in place reaches `_changed` through `ApplyChildren` (which sets `existing.Item`), `Replaced` and
  `Invalidated`, so a change that the source reports walks again. A label that changes with host state that no source change reports is
  now read again only for the rows that matched. That is outside the contract (the host reports each change through
  `RaiseItemsChanged`), but the guide could say so beside the narrowing rule.
- **Save pass.** Both sets are 1-based numbers of the snapshot that the planner walks once, so "before the pass" is what the code uses. An
  overlap with a caret line, a zero or a number past the end is harmless. A literal line still converts its terminator, as documented.
  `SavePassOptions` now compares the two sets by reference in its record equality, and nothing compares options.
- **`.editorconfig` probe cost.** It adds one `File.Exists` for each folder that holds an `.editorconfig`, and none for the others. It
  runs once per `Read`, because the reader caches nothing (documented). A folder that does not exist fails the first `File.Exists`, so it
  is not probed. A case-sensitive NTFS folder matches case-sensitively (run). A UNC path was not run, because the admin share was not open
  to this session.
- **Toolbar content.** The precedence matches the guide: content, then the icon, then the title. `Placement` is `null` for a context menu
  (the context path constructs without it, `CommandSurface.cs:212`), and a checkable button uses the same content.
- **Tab layout test.** `Invoke` at `Normal` drains the reconcile and leaves the layout pass of `Render` priority queued, so the count of
  invalid measures is taken between the two.
- **Test runs on this tree (all clean after the reverts):** TreeList 321, TreeList WPF 140 and Avalonia 161, TextFiles 238, SingleInstance
  62 (3 skipped), UserPipes 32, Commands.Mcp 296, Commands.Surface 39, its WPF 26 and Avalonia 38 emitters, CodeKit.Editor 1,829, Editor
  WPF 1,378 and Avalonia 1,367, AvalonDock WPF 93; `Nickelony.Repository.Tests` after this record. All passed.
- Not checked: the claim that the remaining growth of a new tab is inside AvalonDock (no profile was run), a UNC path, and a real
  process of low integrity.

## 2026-11-24 (preview.75 batch): 973205f7a..HEAD

The fixes of the Opus verification of preview.74. One commit for a finding or a small group, and the version `1.0.0-preview.75` follows them. A mutation of the source, reverted after the run, shows
that each new test fails without its fix, and the mutated file is touched after the revert so that the next build does not keep the mutated binary.

- **New finding 1, fixed in `45b610162`.** `TreeListFilterMatcher.IsExtensionNarrower` says whether a text that starts with a built text may narrow its list: always for a substring text, and for a fuzzy text only when it has a piece
  (a character other than whitespace, `*` and the ellipsis) and holds no quote. The tracker asks it before it narrows. The probe rows of the review (`*` then `*r`, a space then ` r`, `"r1"` then `"r1"2`), a key-by-key `*.cs`, a
  quote typed alone and the same texts in substring mode are rows of `TypingATextOneCharacterAtATime_ShowsWhatTheWholeTextShowsAtOnce`, for both modes. Removing the call fails 5 of the tests. The guide sentence says when a text narrows.
- **New finding 2, fixed in `45b610162`.** `Rebuild` clears the built text before the walk and sets it after, so a walk that throws leaves nothing to narrow. Finding the failure also showed that a list left half built had sizes
  of zero, which a narrow of it would have looped on, so `Build` and `Narrow` clear their list when the walk throws. `AWalkThatThrows_LeavesNothingToNarrow_SoTheNextReadWalksTheTreeAgain` throws from `DescribeItem` on a label that
  the narrowing of the second text reads, and compares the rows with a fresh controller, in both modes. With the clearing of the built text removed it fails by assertion.
- **New finding 3, fixed in `45b610162`.** `AnEmptyText_ForgetsTheTextBeforeIt_SoTheNextTextWalksTheTree` is the `r1`, empty, `r12` probe; removing `_builtText = null` for an empty text fails it in both modes. The test of the label reads now
  counts the rows that matched (`MatchRanges`) and expects exactly that many reads for the next text, so removing `matched[index] &&` fails it, where the old bound by all kept rows passed.
- **New finding 4, fixed in `95fb5944d`.** Folders that load through `GetChildrenAsync` publish together. The tracker counts the loads that are out (`PendingLoads`) and says when it applies an answer (`IsCompletingLoad`). The controller
  holds the publish of an answer while other loads are out, and publishes when the last one answers, or when 50 milliseconds have passed since the first held answer, whichever comes first, and a lone load still publishes as it answers.
  A read of the rows between two publishes sees every answer, because only the notification waits. The load that answers last without changing a row (a superseded one) flushes the held publish.

  | `FileTreeSource`, 500 folders with 11 files each, every folder expanded, the workspace emptied and filled again, `Refresh` | Before | After |
  | --- | --- | --- |
  | `StateChanged` until 6,000 rows show (three rounds) | 501, 501 and 501 | 3, 2 and 3 |
  | Time until 6,000 rows show, controller alone | 78, 46 and 55 ms | 83, 45 and 74 ms |

  The time of the controller alone does not change, since the reads of the folders dominate it, and the saving is the 500 times that a view binds its rows, about 0.5 ms each in the WPF view of the earlier batch. The tests are five
  controller tests over a gated source with a fake clock (together, lone, slow, trailing superseded, failed) and the 500-folder test over `FileTreeSource` with a bound of 20 publishes. Removing the deferral fails four of the five and the
  500-folder test, removing the call of `_loadsSettled` fails the trailing test, and removing the publish of the delay fails the slow test.
- **New finding 5, fixed in `ead717032`.** On Windows `FolderCaseProbe` reads the case-sensitivity flag of the folder (`GetFileInformationByHandleEx` with `FileCaseSensitiveInfo`), which no names in the folder can fool. Where the flag
  cannot be read, and on other systems, the probe counts the entries named `.editorconfig` in any case (two mean a case-sensitive folder) and then looks for the file under its upper case spelling. The tests switch a temporary
  folder to case-sensitive names with `fsutil file setCaseSensitiveInfo`, which this machine allowed without elevation (the tests report themselves inconclusive where it does not), and cover the precedence of the flag, the fall back and the read
  of the flag through a seam. The review's second case, a case-sensitive subfolder inside a case-insensitive tree, still reads the folder of the file only.
- **New finding 6, no change.** `CreateToolbar` keeps the signature with `createContent` added to it, since no preview of it has shipped.
- **New finding 7, fixed in `7464dc55a`.** The guide says that a server at the level of the client's own process is accepted too, the doc of `Failed` and its row of the guide name any unreadable label, and the comment of the tab timing test
  quotes the measured times.
- **A guard failure of the full run, fixed in `863861283`.** Two guards of `Nickelony.Repository.Tests` reported the type `FolderCaseSensitivity` (its last word is no word of the vocabulary) and the member `TryReadFlag` (a Try member that returns
  `bool?`). The type is `FolderCaseProbe` and the member is `ReadFlag`.
- **Test count.** `dotnet build Nickelony.slnx --no-incremental` ended with 0 errors, and `dotnet test Nickelony.slnx --no-build` reported 29,247 passed, 110 skipped and 2 failed tests in 102 test projects, with no run aborted. The two failures were
  the guards above. After the rename `Nickelony.Repository.Tests` passes with 293 tests and `Nickelony.Toolkit.TextFiles.Tests` with 246, so the tree has 29,249 passed and no failed test.
- **Pack.** `dotnet pack Nickelony.slnx -c Release` into the feed of the sibling checkout wrote 98 packages of `1.0.0-preview.75` (98 `.nupkg` and 98 `.snupkg`), and the pack log has no error.

## Verification of preview.75 (Opus)

Independent review of `973205f7a..7ac4de8ae` (6 code commits and the record). Read the full diff and the code around it, ran the touched test
projects, and ran throwaway mutations of the source and throwaway probe tests (each reverted, the file touched after the revert, and the
projects run again clean). No code change is committed. Line numbers are those of `7ac4de8ae`.

### Verdicts on the findings of preview.74

1. **Fixed.** `IsExtensionNarrower` (`TreeListFilterMatcher.cs:56-65`) is sound for every way the fuzzy matcher reads a text. With no `"` in
   the built text, no part of it is quoted, and the part that the new text may extend starts with a character of the built text, so it stays
   unquoted. The split (`char.IsWhiteSpace`) and the dropped characters match `FuzzyMatcher.IsDropped`. The pieces before the last stay the
   same, the last one only grows, and new pieces, quoted or not, only add constraints. A longer piece holds a shorter one as a subsequence,
   and the cell cap (`MaxCellCount`) only rejects longer pieces. Case is folded one character at a time on both sides. Fifteen probe rows
   were added to the equivalence test for a run and passed: a trailing `*` piece (`r1 *c3`), a quote typed after a piece, the ellipsis
   before, after and inside a piece, a no-break space, upper case, a new quoted piece after a space, a quote that joins the last piece
   (`r"1"`), a tab, `*r*1*2`, four pieces, `\t...*md`, and the same kinds in substring mode. Mutation: dropping the quote check fails the two
   quote rows. The check is conservative: a quote anywhere stops narrowing, while only a quoted last part that the text extends needs it.
2. **Fixed.** `Rebuild` clears `_builtText` before the walk (`TreeListFilterTracker.cs:164-166`). Removing that line fails the new throw
   test in both modes by assertion. The claimed loop is real. With the clearing of the built text and the `Clear` of the catch in `Narrow`
   both removed, the throw test hung (blame hang dump after 30 s). A half-built list has sizes of `0`, and `index += sizes[index]` never
   moves. So preview.74 could hang the UI thread after a throwing `DescribeItem`, which is worse than finding 2 stated. A cleared list after
   a throw is correct. It is a valid empty list, `_isStale` stays `true`, and the next read walks the tree.
3. **Fixed.** The empty-text probe is a test. The label-read test now expects exactly the count of the earlier matches.
4. **Fixed, with the new findings 1 to 3 below.**
   - **Threading.** The timer is `IUiDispatcher.Schedule`. In `SynchronizationContextDispatcher` it fires on a pool thread and posts the
     callback to the context, so `HandleLoadPublishDelay` runs on the UI thread. `PendingLoads` is raised in `LoadAsync` before its first
     await, on the caller's thread, and is lowered after a `ConfigureAwait(true)` await. A disposed handle cancels the post even when the
     timer already fired.
   - **Unanswered and failed loads.** Every path of `LoadAsync` lowers the count exactly once through `isAnswered`. That covers an answer,
     a fault, a synchronous throw of `GetChildrenAsync`, an `OperationCanceledException` and a superseded answer. When the count reaches
     `0`, the `finally` flushes. A probe that fails the last load with `OperationCanceledException` publishes once. Mutation: removing the
     `_loadsSettled` call fails it and the trailing test.
   - **Dispose.** A probe disposed the controller with a held publish, then advanced the fake clock: nothing was published and nothing
     threw.
   - **A source change while answers are held.** The batch publishes at its end, and `Publish` disposes the timer. A probe with a held
     answer, a `Reset` and later answers ends with the rows of a fresh tree. Stale answers are still dropped by `LoadVersion`.
   - **Expand and collapse.** A collapse publishes at once and flushes the held answers (probe). A user expand publishes its loading row
     at once.
   - **Clock.** The fake clock is the existing public `TimeProvider` parameter of `SynchronizationContextDispatcher`, which defaults to
     `TimeProvider.System`. The controller has no new seam.
   - **Runs.** The 500-folder test passed five runs in a row, about 0.46 s each.
5. **Partly fixed. See new finding 4.** On Windows the flag read is right. The tests pass, and a probe read `false` for `C:\` and for a path
   with `..`.
   - **P/Invoke.** `CreateFileW` matches the native signature. `FileShare` 7 and `FileMode.Open` 3 equal `FILE_SHARE_READ | WRITE | DELETE`
     and `OPEN_EXISTING`. `0x80` is `FILE_READ_ATTRIBUTES`, the least access that the query needs, and `0x02000000` is
     `FILE_FLAG_BACKUP_SEMANTICS`, which a directory needs.
   - **The struct.** `FileCaseSensitiveInfo` is 23 in `FILE_INFO_BY_HANDLE_CLASS`. `FILE_CASE_SENSITIVE_INFO` is one `ULONG`, read as
     `out uint` with a length of 4, and `FILE_CS_FLAG_CASE_SENSITIVE_DIR` is `0x1`.
   - **The handle.** The `SafeFileHandle` is disposed by `using`, including when it is invalid.
   - **Cost.** About 18 us for each folder that holds an `.editorconfig`, against 21 us for the old `File.Exists` (10,000 calls).
   - **Fallback.** A system without the class (before Windows 10 1803), a FAT volume or a share fails the call, gets `null` and falls back.
     The fallback enumerates the whole folder, because .NET matches the pattern in managed code: about 1 ms for 4,980 entries.
   - **Not run.** A share and a `\\wsl$` path; WSL is not installed here.
6. **Accepted, no change.**
7. **Fixed.** The guide, the doc of `Failed` and the comment of the timing test now say what the code and the record do.

### New findings

1. **Low. A view shows stale rows for up to 50 ms while a click hits the live ones.** While a publish is held, `GetRows` and `RowCount`
   already return the new rows. The view's hit test maps the pointer to a row index through the live `Controller.RowCount` and `GetRows`
   (`shared/TreeList/TreeListView.Common.cs:677`, `:740`, `:774`, `:946`). It still draws the rows of the last `Refresh`. Scenario: answers
   above the pointer insert rows during a reload, the user clicks or double-clicks inside the hold, and the action lands on a row they do
   not see there. Before this batch the window was one render frame; now it is up to 50 ms plus a frame. Not run in a view. Fix if wanted:
   have the view read through a row snapshot taken at `StateChanged`, or accept the risk and say so in the guide beside "A read of the rows
   between two publishes already sees every answer".
2. **Low. A load that never answers delays every later answer by 50 ms.** `PendingLoads` counts a load until its task ends. A collapse or a
   reload (`LoadVersion++`) does not stop counting it. Only dispose cancels the token. With one hung `GetChildrenAsync`, a later reload or
   first expand of any folder is held until the timer fires (probe: an `Invalidated` reload of another folder published 0 times until the
   clock moved 50 ms, then once). Its loading row still shows at once. The guide's "A lone load is published as soon as it answers"
   (`docs/TreeListGuide.md:67`) does not hold then. Fix: say "when no other load is out" in the guide, or stop counting a load whose node
   moved on (`node.LoadVersion != version` at the time of a newer `StartLoad`).
3. **Nit. `IsCompletingLoad` is a flag, not a depth.** `ApplyChildren` starts loads of the remembered expanded children
   (`TreeListNodeTracker.cs:303`). A source whose `GetChildrenAsync` completes synchronously, such as from a cache, runs the inner
   `LoadAsync` and its `Apply` inside the outer one. The inner `finally` resets the flag (`:391`), so the outer `_changed()` publishes at
   once instead of being held. The rows are right and only the coalescing is lost. For the same reason the inner `finally` can call
   `_loadsSettled` (`:368`) inside an `ApplySourceChange` batch. That publishes there only when a held publish is pending, which needs
   another load that answers inline during the batch. Fix: count the depth, and skip the flush in `HandleLoadsSettled`
   (`TreeListController.cs:1318`) while `_batchDepth > 0`. Also, the two early `Answer()` calls (`:336`, `:347`) are not load-bearing: with
   both removed, all 357 tests passed, and the publish happens in the `finally` in the same turn.
4. **Low. Off Windows the fallback count never sees `.editorconfig`.** `ProbeSpellings` uses `new EnumerationOptions { MatchCasing = ... }`
   (`FolderCaseProbe.cs:41`). Its default `AttributesToSkip` is `Hidden | System`, and on Unix .NET reports every name that starts with `.`
   as `Hidden`. So the enumeration returns nothing, `Skip(1).Any()` is always `false`, and the answer is the old upper-case lookup. A Linux
   folder that holds `.editorconfig` and an unrelated `.EDITORCONFIG` still reads as case-insensitive, which is preview.74's finding 5. The
   doc of the reader (`EditorConfigReader.cs:25`) and the record say that elsewhere the reader tells from the entries. On Windows the same
   happens in the fallback for files with the `Hidden` attribute. A probe on a case-sensitive folder showed it: `ProbeSpellings` was
   `false` for two visible spellings and `true` once both were hidden. No test runs the count off Windows. Fix: set `AttributesToSkip = 0`
   (and keep `IgnoreInaccessible`), and add a hidden-files row to `TheNamesOfAFolder_TellASecondSpellingFromACaseInsensitiveFolder`.
5. **Nit. A folder path of 260 characters or more skips the flag.** `CreateFileW` gets the plain path (`FolderCaseProbe.cs:54`). Without
   `LongPathsEnabled`, that fails for a long path. A probe at 332 characters got `null` and fell back to the names. Fix: pass
   `\\?\` plus the full path (`\\?\UNC\` for a share).
6. **Nit (test).** The comment of `TheFlagOfTheFolder_DecidesBeforeTheNamesInIt` says "Two spellings of the name"
   (`FolderCaseProbeTests.cs:96`), but the test writes one file. The 500-folder test's bound of 20 publishes (`MaximumPublishes`) allows
   about a second of loading at 50 ms each. That is more than ten times the measured time, but it could still fail on a starved pool in a
   full parallel run.

### Checked and sound

- **The rest of the throw safety.** `Build` and `Narrow` clear and rethrow, so the next read never sees a list with sizes of `0`. The
  reader's `TryParse` catches the `IOException` and `UnauthorizedAccessException` that the new enumeration can throw. A file that the
  enumeration cannot read now counts as absent, where `File.Exists` returned `false` before. That only happens in a race.
- **Docs and comments.** The single-instance guide matches `PipeIntegrityReader.Accepts`. The doc of `Failed` names any unreadable label.
  The tab timing comment quotes the record.
- **Test runs on this tree (all clean after the reverts):** TreeList 337, TreeList WPF 140, Avalonia 161, TreeList.Files 166 and
  TextFiles 246. `Nickelony.Repository.Tests` passed 293 after this record.
- **Not checked:** the view-side click race in a running view, a UNC or `\\wsl$` path, and a run on Linux or macOS. The Unix claim of
  finding 4 rests on the documented .NET defaults (`EnumerationOptions.AttributesToSkip`, and dot files reported as `Hidden`).

## 2026-11-24 (preview.76 batch): 847d26dc7..HEAD

The fixes of the Opus verification of preview.75. One commit for a finding or a small group, and the version `1.0.0-preview.76` follows them. A mutation of the source, reverted after the run, shows that
each new test fails without its fix, and the mutated file is touched after the revert so that the next build does not keep the mutated binary.

- **New finding 1, fixed in `566c01a74`.** The view keeps the rows it drew and finds the row under a point there, then asks the controller for the live index of its key (`ITreeListController.FindRowIndex(object)`, a new member of
  the interface; the generic controller implements it explicitly over `FindRowIndex(TKey)`). A drawn row that is no item, which carries the key of its parent, counts only where the live row at that index is the same. The press and the press
  for a context menu also find the row before the list takes the focus, because in Avalonia the focus redraws the list from the live rows, and the first version of the test failed there for that reason. `TreeListViewHeldRowsTests`
  hold a publish with a gated source (A answers while B is out) and click the drawn row of B, the drawn row of C, and the drawn row after the publish landed, in WPF and Avalonia. Reading the live row count in `RowAt` fails the first two in both.
  The keyboard needs no change, because a key moves the focus by the key of its row and not by an index the view drew.
- **New finding 2, fixed in `2361bc55a`.** A node counts as one load that others wait for from its `StartLoad` until its answer, its collapse, its drop or its forget (`RowNode.IsLoadCounted`), and an older load that a newer one superseded
  leaves the count to the newer. A load that never answers therefore holds nothing back once its folder is collapsed, dropped by a source change or reloaded, and a lone answer is published as it answers (`PendingLoads > 1` is the
  test for a held answer, which also spares the timer for the lone load). The guide says so. Tests: a hung load of a collapsed folder, of a dropped folder, a load that is still out (which still holds for the delay), and a superseded answer that must not
  end the count of the newer load. Removing the uncount in `Collapse` or in `Drop`, or its check of the version, fails one test each.
- **New finding 3, fixed in `2361bc55a`.** `IsCompletingLoad` is a depth, so an answer that starts an inline load of its own stays held when the inner one ends; the test expands a folder inside the answer that a cache answers at once, with a third
  load out, and fails when the depth is reset to zero. `HandleLoadsSettled` publishes nothing inside a source change and leaves it to the publish at the end of the change; the test settles the last load inside a `Reset` and expects one publish, and
  fails without the check. The two early `Answer()` calls are gone, because the count now falls in the `finally` and nothing needed them.
- **New finding 4, fixed in `feb6d6f05`.** The enumeration of the case probe sets `AttributesToSkip = 0`, so a name that starts with a dot on Unix and a file with the Hidden attribute on Windows are counted. Two tests: two hidden spellings in a folder of
  case-sensitive names on Windows, and two spellings on any file system that keeps them apart (inconclusive where it does not). Removing the setting fails the first. The earlier record said that the count covered Unix; it does now.
- **New finding 5, fixed in `feb6d6f05`.** `ReadFlag` opens the folder by its extended path (`\\?\`, and `\\?\UNC\` for a share), so a path of 260 characters or more gets the flag. The test reads a folder at 300 characters and fails without the prefix.
- **New finding 6, fixed in `2361bc55a` and `0940e329f`.** The comment of the flag test says that it writes one file. The 500-folder test bounds the reads of the rows by three plus one for each 50 milliseconds that the reload took, so a starved pool lengthens
  the bound with the run, and a read for each of the 500 folders would need a 25 second reload to pass; without the deferral it fails.
- **A guard failure of the full run, fixed in `0940e329f`.** `MemberModifierGuardTests` reported the null guard of the explicit `FindRowIndex`; an object that is not of the key type, which includes `null`, answers `-1`, so the member needs no guard.
- **A failure of the full run that did not reproduce.** `Nickelony.Toolkit.TreeList.Avalonia.Tests` reported one failed test in the full parallel run (7 seconds against 4) and passed in 11 runs alone, with and without other projects running beside it. The log of a quiet run names no test.
  The one test of that project that the load could change is the click while a publish is held, whose 50 millisecond timer ran on the system clock; the view tests now hold the publish on a fake clock that never advances, so no timer decides the moment of a click.
- **Test count.** `dotnet build Nickelony.slnx --no-incremental` ended with 0 errors, and `dotnet test Nickelony.slnx --no-build` reported 29,261 passed, 111 skipped and 2 failed tests in 102 test projects, with no run aborted: the guard and the Avalonia test above.
  After the fixes `Nickelony.Repository.Tests` passes with 293 tests, the tree list projects with 343 (controller), 166 (files), 143 (WPF) and 164 (Avalonia), and the text files project with 248 (1 skipped).
- **Pack.** `dotnet pack Nickelony.slnx -c Release` into the feed of the sibling checkout wrote 98 packages of `1.0.0-preview.76` (98 `.nupkg` and 98 `.snupkg`), and the pack log has no error.

## Verification of preview.76 (Opus)

Independent review of `847d26dc7..d0bf1c845` (4 code commits, the version and the record). Read the full diff and the code around it, ran the
touched test projects, ran throwaway mutations of the source and throwaway probe tests (each reverted, the file touched after the revert, and
the projects run again clean). No code change is committed. Line numbers are those of `d0bf1c845`.

### Verdicts on the findings of preview.75

1. **Fixed for a click on a drawn row, with the new findings 1 to 3 below.**
   - **The drawn rows.** `Refresh` keeps the rows it read and their first index (`TreeListView.Common.cs:465-466`). Every redraw updates
     the pair: a publish, a scroll, the wheel, the auto-scroll tick, a focus change and the end of a drag all go through `Refresh`. A scroll
     while a publish is held redraws from the live rows. The pointer then maps onto what is drawn again, so a scroll offset that moves
     during a hold is sound (probe: a wheel step inside the hold, then a click on the third row, selected `a2`, the row drawn there).
   - **The hit test.** `RowAt` maps a drawn item to its live index by key through the new `ITreeListController.FindRowIndex(object)`.
     The explicit implementation answers `-1` for a key of another type or `null`, and the view never passes `null`. `TreeListController`
     is the only implementer in the repository.
   - **Probes in WPF and Avalonia, with the same results.** Press on a drawn row selects that item. A context-menu press selects it (`B`). A
     double-click activates the drawn item (`C`), and a drag starts from the selection that the press made by key. `HitAt` finds the
     element of the row by key, so the segment of a drop is that of the row drawn.
   - **Shift+click.** The anchor is a key and the target is the live index of the drawn item, so the range runs over the live rows. A probe
     (click `A`, hold, Shift+click the drawn `C`) selected `A, a1, a2, B, C`, including `a1` and `a2`, which were not drawn yet. That is
     consistent, because the live tree is what the selection keeps, and the publish shows them selected.
   - **A key that left the live rows.** `FindRowIndex` answers `-1` and the press clears the selection, as a press on empty space does.
   - **The focus order.** Moving `FocusList` back before `RowAt` fails the first two held tests in Avalonia only, as the record says. WPF
     passes, because its focus does not redraw the list.
   - **Mutation.** Making `RowAt` always use the live index fails the first two held tests in WPF and in Avalonia.
2. **Fixed for the folder itself, with the new finding 4 below.**
   - **The flag.** `PendingLoads` equals the number of nodes with `IsLoadCounted`. `CountLoad` and `UncountLoad` move the count only when
     the flag flips, so it cannot go negative.
   - **Leaks.** A count ends in the `finally` of the load that owns the version, or in `Collapse`, `Forget` or `Drop`. Every other change of
     `LoadVersion` is a new `StartLoad`, which keeps the count for the newer load.
   - **Fuzz.** A probe ran 300 seeded runs of 60 random steps on a three-level tree: expand, collapse, `Invalidated`, a root removed and put
     back, and answers released, canceled or failed in random order. After each step the count was `>= 0` and never above the loads
     really out, and it ended at `0` once all were released.
   - **Mutations.** Dropping the version check of the `finally` fails the superseded test. Dropping the uncount of `Forget` fails no test,
     see new finding 5.
   - **The test for a held answer.** Changing `PendingLoads > 1` back to `> 0` fails nothing, because the `finally` then settles in the
     same turn. The change only spares the timer, as the record says.
3. **Fixed.** `IsCompletingLoad` is a depth. Resetting it to `1` on each entry fails the nested-answer test. `HandleLoadsSettled` leaves the
   publish to the batch while `_batchDepth > 0`, and removing that check fails the source-change test. The timer cannot fire inside a batch,
   because it posts to the UI thread that runs the batch. No publish happens inside a source change.
4. **Fixed on Windows.** `AttributesToSkip = 0` keeps `IgnoreInaccessible` (the default of `EnumerationOptions`). Removing the setting fails
   the hidden-files test. The any-system test is inconclusive on NTFS, so the Unix dot-file case is still not run here.
5. **Fixed.** Removing the prefix fails the 300-character test, so this machine has no long path setting. Probes of `ToExtendedPath` and
   of `CreateFileW` on the result:
   - A relative path resolves against the current folder. Forward slashes, `..` and an already prefixed `\\?\` path all open the folder
     and read `false`.
   - `\\localhost\C$\...`, `//localhost/C$/...` and an already prefixed `\\?\UNC\...` path all become `\\?\UNC\localhost\C$\...` and
     open. The flag query then fails on SMB and falls back to the names, as before.
   - A `\\.\` device path is mangled, see new finding 6.
6. **Fixed.** The comment matches the test. The bound `3 + elapsed / 50 ms` is sound:
   - One publish ends the batch of the `Refresh` and one comes with the last answer.
   - Each timer publish needs 50 ms after the publish before it, so at most `elapsed / 50` of them fit into the run. The margin is one
     publish.
   - A regression to a publish per folder needs a reload of 25 s, which `TestPolling.DefaultTimeout` (15 s) would fail first.
   - Mutation: replacing `DeferLoadPublish()` with `Publish()` fails it (501 publishes against a bound of 4.8 in 91 ms).
   - Three runs in a row passed, about 0.5 s each.
- **The guard fix.** The explicit `FindRowIndex` has no guard and answers `-1` for `null`.
- **The unreproduced Avalonia failure.** The hypothesis is unlikely.
  - **Why the held test could not race.** It is synchronous and runs as one job of the headless session. The timer of
    `SynchronizationContextDispatcher` posts its callback to the Avalonia context of that thread and never runs it inline, and nothing in
    the test pumps the dispatcher after the hold starts. `ShowInHostWindow` pumps it in the constructor, before the hold. So a real 50 ms
    timer could not fire between `Release` and `Press`. The fake clock is still a good change.
  - **What still depends on time.** `TreeListViewPerformanceTests` (category `Performance`, which no default run filter excludes), with a
    wall-clock budget of 120 ms best of 5 for a reload and for the filter typing, and a frame-scaling ratio. A run of 102 projects in
    parallel that took 7 s against 4 s fits those better. `TreeListRowElementTests` (`:256`, `:281`) depend on the GC and not on time. No
    other test of that project or of the shared view tests sleeps, polls, waits for a timer or pumps the dispatcher. The drag tick is a
    real 50 ms timer, but the drop-overlay tests never pump. Not proven, because the failing test was not named.

### New findings

1. **Low. A click on the empty space below a short drawn list hits a live row.**
   - **Where.** `TreeListView.Common.cs:685-686`.
   - **Scenario.** `RowAt` falls back to the live index for any row outside the drawn rows. That includes the rows of the viewport below
     the last drawn row when the list was shorter than the viewport. Probe in WPF and Avalonia: five rows drawn, A answered and held, the
     live list six rows long. A press on the sixth row, which is empty on screen, selected `C` where a press on empty space clears the
     selection. The same holds for `HitAt` during a drag.
   - **Fix.** Keep the number of rows that `Refresh` asked for, and answer `-1` for a row inside that window but past the drawn ones. Keep
     the live fallback only for a point outside the viewport.
2. **Low. The automation peers of the rows act on the drawn index.**
   - **Where.** WPF `TreeListRowAutomationPeer.cs:50, 57, 64, 71, 78` and Avalonia `:42, 49, 56, 63, 70`.
   - **Scenario.** `Select`, `AddToSelection`, `RemoveFromSelection`, `Expand` and `Collapse` pass `row.Index` of the bound row, which is
     the index that `Refresh` drew. Inside a hold, a probe in WPF and in Avalonia called `Select` on the peer of the drawn `C` (drawn index 4).
     Live index 4 is the loading row of `B`, so nothing was selected. Above a held insert, the action lands on another item.
   - **Fix.** Use `Element.View.Controller.FindRowIndex(row.Key)` and skip the action when it answers `-1`, as `RowAt` does.
3. **Nit. A press on a drawn row that is no item clears the selection when the row moved.**
   - **Where.** `TreeListView.Common.cs:693-696`.
   - **Scenario.** A loading, error or placeholder row matches only at its drawn index, so inside a hold it answers `-1` and the press
     clears the selection. Before this batch a press on a loading row left the selection alone, because `BeginPress` finds no item there.
   - **Fix.** Find the parent by key, and take the next row when it has the same kind and key, because the synthetic row is the first
     child. Or accept the risk and say so.
4. **Low. A load of a folder below a collapsed one still holds every answer.**
   - **Where.** `TreeListNodeTracker.cs:123-133`.
   - **Scenario.** `Collapse` uncounts only the node that it collapses. Probe: expand `dir0`, expand `dir0/sub` and leave its load out,
     collapse `dir0`, expand `dir1` and answer it. The answer of `dir1` was held (0 publishes) with `PendingLoads` at 1, until the timer.
     Nobody can see the hung load. This is the case of preview.75's finding 2 one level down, and the new sentence of the guide ("a load
     whose folder was collapsed ... no longer holds the others back") reads as if it covered it.
   - **Fix.** Uncount the loading descendants in `Collapse` (walk the loaded subtree, which is small), or say "whose own folder" in the
     guide.
5. **Nit (test). The uncount in `Forget` is not pinned.**
   - **Where.** `TreeListNodeTracker.cs:433`.
   - **Scenario.** Removing it passes all 343 controller tests and the fuzz. Only a counted load of a collapsed folder reaches it: a load
     that the filter started through `LoadChildrenAsync`, followed by an `Invalidated` of that folder.
   - **Fix.** Add a test with a filter load of a collapsed folder that never answers, an `Invalidated` of it, and an answer of another
     folder that must publish at once.
6. **Nit. A `\\.\` device path gets the UNC prefix.**
   - **Where.** `FolderCaseProbe.cs:84`.
   - **Scenario.** `\\.\C:\x` becomes `\\?\UNC\.\C:\x`, which fails (error 53), so the flag falls back to the names where the plain path
     would open. The reader passes full paths of files, so this only matters for a caller that gives such a path.
   - **Fix.** Return a path that starts with `\\.\` unchanged too.
7. **Nit, older than this batch. A deferred press completes on the index of the press.**
   - **Where.** `CompletePress` (`TreeListController.cs:515-527`).
   - **Scenario.** It reapplies the selection to `ItemNodeAt(rowIndex)`, the index that the view took at the press. When an answer inserts
     rows above between press and release, the release of a press on one of several selected rows selects another item. The hold does
     not change this.
   - **Fix.** Keep the key in `BeginPress` and find it again in `CompletePress`.

### Checked and sound

- `FindRowIndex(object)` is in `PublicAPI.Unshipped.txt`.
- The guide's new sentences match the code, except for the reach of finding 4.
- `HitAt` now finds the element by kind and key, so the segment hit uses the drawn element.
- The view tests hold the publish on a `FakeTimeProvider` that never advances.
- The `> 1` test keeps a lone answer at one publish, and a collapsed-then-reexpanded folder only loses coalescing.
- **Test runs on this tree (all clean after the reverts):** TreeList 343, TreeList.Files 166, TreeList WPF 143, Avalonia 164 and TextFiles
  248 (1 skipped). `Nickelony.Repository.Tests` passed after this record with 293 tests.
- **Not checked:** a run on Linux or macOS (the dot-file count), a real share with case-sensitive folders, a screen reader against a live
  hold, and the full parallel run.

## 2026-11-24 (preview.77 batch): 5c60ed2d3..HEAD

The fixes of the Opus verification of preview.76, the wall-clock tests of the default run, and the three performance items of the TombIDE host. One commit for a finding or a small group, and the version
`1.0.0-preview.77` is in the last commit before this record. A mutation of the source, reverted after the run, shows that each new test fails without its fix, and the mutated file is touched after the revert.

- **New findings 1, 2, 3 (nit) and 7, fixed in `4d38ea70e`.** The view keeps the number of rows that its last draw asked for beside the rows it got, so a point in that window past the drawn rows is empty space (`-1`) and
  only a point outside the viewport falls back to the live index. The row peers of WPF and Avalonia find the live index of their row by key (`FindRowIndex`) and do nothing when it is gone. A press on a loading, error or placeholder
  row finds its parent by key and takes the next row when that has the same kind and key, and a row that cannot be found answers a distinct value that a press leaves alone, so it no longer clears the selection. `BeginPress` keeps the key
  of a deferred press and `CompletePress` finds the row by it. Tests in both toolkits: a click below the drawn rows with a sixth live row, a press on the loading row of a folder that moved, a press on a loading row that left, the peer `Select`
  inside the hold (WPF reads the peers without pumping the dispatcher, because a layout pass of the pump draws from the live rows), and the controller test of the deferred press with a row inserted above. Each fails by its mutation.
- **New finding 4 and the nits 5 and 6, fixed in `82aef8f4e`.** `Collapse` uncounts the whole loaded subtree, so a hung load of a folder below a collapsed one holds nothing back; the guide says "or a folder above it". A filter load of a
  collapsed folder that never answers, followed by an `Invalidated` of that folder, pins the uncount of `Forget` (removing it fails the test). A `\\.\` device path and an already prefixed path go to `CreateFileW` unchanged; the extended-path
  test covers a drive path, a share, both prefixes and a device.
- **Test stability, fixed in `95fd1e13f`.** `tests/Directory.Build.props` sets `VSTestTestCaseFilter` to `TestCategory!=Performance` for every test project, so the default run leaves the category out; a filter on the command line replaces it
  (`dotnet test --filter TestCategory=Performance`, which I ran), and a runsettings filter would have been combined with it and could not bring the tests back, so the property is the mechanism. The two `LanguageFeatures` projects that set the
  same property by hand lost it. `tests/TestSupport/README.md` says so. The wall-clock tests outside the category were `ConvertLineTerminators_OfThousandsOfLines` and `ConvertIndentationToTabs_OfThousandsOfLines` (scaling ratios) and
  `AFilter_OverATenThousandRowTree_AnswersWithinAFrame` (16 ms), which now carry it; the other budget tests already did. The bounds of seconds that only guard a hang (the snippet scanner at 5 s, the bookmark tracker at 5 s, the line differ at 15 and 20 s,
  the key binding codec at 5 s, the Lua and MCP limits and the subprocess drain graces) stay in the default run, because they fail on a hang and not on a slow machine.
- **Item A, command surface, fixed in `43fbe7dad`.** `CommandRunner.PostToHandlerThread(Action)` queues a callback behind the turn that runs on the dispatcher thread, or runs it at once without a dispatcher. The surface queues its rebuild
  once and the queued rebuild reads the catalog as it is by then, so 30 registrations of one turn are one rebuild (30 before). `CommandSurface.BeginUpdate()` returns a scope that holds the rebuilds back and rebuilds once when the outermost scope ends,
  for a host with no dispatcher or one that registers across turns. Tests: a busy dispatcher thread with 30 registrations (1 rebuild and 30 menus), a scope with 10 registrations, nested scopes, an empty scope, and the two modes of
  `PostToHandlerThread`; removing the queued flag fails the first, and ignoring the scope fails two.
- **Item B, decoration publishes, fixed in `c5fdefdd2`.** A change of the decorations invalidates the propagated kinds at once, so a read sees it, and the publish is queued once for the changes of one turn. Another publish that comes first
  tells the view and clears the pending one. A burst of 20 changes was 20 publishes (6 ms in the harness) and is 1; the test that asserted one publish at once now yields to the dispatcher first.
- **Item C, the explorer filter, no library cause found.** `FileTreeFilterTypingTests` (WPF, `InteractiveWindow`) builds the setup of the host: a `FileTreeSource` over 5,000 files in 100 folders, all expanded (5,100 rows), badges on every fifth file of every seventh folder that propagate to
  their folders, the `TreeListView` shown in a window, and a filter typed key by key. The call of `SetFilterText` measured 1 to 8 ms for each key after the first and 44 to 50 ms for the first (the first run of the code), in
  substring and in fuzzy mode; the operations of the dispatcher in the 600 ms after each key were Render passes of 4 to 17 ms and nothing else above 4 ms, with 1 publish for each key. A tree with every folder collapsed, where the search loads
  the folders above the matches, gave the same. With the key typed after a clear, the whole round (clear to 5,100 rows, key, layout) took best 17 to 47 ms in the Performance test, with a budget of 250 ms. The 662 to 774 ms of the host is therefore not in the
  rebuild of the rows, the publish, the layout or the realization of the rows, the search of the source or the decoration tracker, at that size. What the harness does not have is the host's own `DescribeItem` and icon factory, which run for every
  visible row on each publish and for every row on each rebuild, its decoration source (each `GetDecoration` of a visible row and, after a change, of every propagating key), its theme and its other handlers of `StateChanged`
  or of the filter box. A host that measures with `Stopwatch` around those, or a `dotnet-trace` of its UI thread during the key, names the cost; the library tests above bound its share. The tests: the count of publishes for each key (default run) and the
  budget for each key (Performance).
- **Test count.** `dotnet build Nickelony.slnx --no-incremental` ended with 0 errors, and `dotnet test Nickelony.slnx --no-build --logger "trx;LogFilePrefix=p77"` reported 29,249 passed, 111 skipped and 0 failed tests in 102 test projects, with no run aborted
  and no failed outcome in any TRX file. The default run leaves out the Performance tests now, and the ones that I ran apart with a filter of the category passed: the TreeList WPF view tests (6) and the explorer typing budgets.
  `Nickelony.Repository.Tests` passes with 293 tests.
- **Pack.** `dotnet pack Nickelony.slnx -c Release` into the feed of the sibling checkout wrote 98 packages of `1.0.0-preview.77` (98 `.nupkg` and 98 `.snupkg`), and the pack log has no error.

## Verification of preview.77 (Opus)

Independent review of `5c60ed2d3..0d1f3e2ed` (5 code commits, the version and the record). Read the full diff and the code around it, checked
the consumers in this repository and in the TombIDE host (`tomb-gate4`, already on `1.0.0-preview.77`), ran the touched test projects, ran
throwaway mutations of the source and throwaway probe tests (each reverted, the file touched after the revert, and the projects run again
clean). No code change is committed. Line numbers are those of `0d1f3e2ed`.

### Verdicts

1. **The findings of the preview.76 verification: fixed, with new finding 4 (a test gap).**
   - **Empty space.** `RowAt` answers `-1` for a row inside the window that `Refresh` asked for but past the rows it got
     (`TreeListView.Common.cs:690-692`), and keeps the live fallback only outside that window. Outside a hold the drawn rows are the live
     rows, so the check changes nothing there. `HitAt` maps `-1` and `MovedRow` to `DropHit.None`, so a drag over that space targets nothing.
   - **Row peers.** WPF and Avalonia map the five actions through `FindRowIndex(row.Key)` and do nothing on `-1`. `Item` is only a row of kind
     `Item`, so a loading or error row exposes no pattern and can never map to its parent's key.
   - **Synthetic rows.** `FindSyntheticRow` looks for the first row below the parent. That is where the tracker puts a loading, error or
     placeholder row (`InsertPlaceholder` inserts at child 0). A root-level row with a `null` key looks at row 0. `MovedRow` (`-2`) returns
     before `ClearSelection`. `SelectForContextMenu` and `HitAt` test `>= 0`, so both ignore it.
   - **Deferred press.** `CompletePress` finds the node by `_deferredPressKey` and its live index. The parameter doc says so.
   - **Collapse and Forget.** `UncountLoads` walks the loaded subtree. The Forget test pins the uncount.
   - **Device paths.** `\\.\` and `\\?\` paths are returned unchanged.
   - **Keyboard selection** moves over the live rows from the focus key and publishes, so it never acts on a drawn index.
   - **Mutations, each killed:**
     - Making `CompletePress` use `rowIndex` again fails the deferred-press test.
     - Using `UncountLoad` in `Collapse` fails the subtree test.
     - Dropping the uncount of `Forget` fails the filter-load test.
     - Dropping the `\\.\` check fails the device row of the extended-path test.
     - Dropping the empty-window check fails the empty-space test in WPF and in Avalonia.
     - Dropping the `MovedRow` early return fails the "left the list" test in both toolkits.
     - Making the peer `Select` use `row.Index` fails the peer test in both toolkits.
   - **Survived:** making `FindSyntheticRow` always answer `MovedRow`, see new finding 4.
2. **Test stability: sound as a mechanism, with new finding 3.**
   - **The property.** `dotnet msbuild -getProperty:VSTestTestCaseFilter` gives `TestCategory!=Performance` for both `LanguageFeatures`
     projects and for `Commands.Tests`, and a `-p:` override replaces it.
   - **The command line replaces it, it does not combine.** Probe on TreeList WPF:
     - The default run gives 144 tests.
     - `--filter TestCategory=Performance` gives 8.
     - `--filter FullyQualifiedName~Performance` gives the 6 tests of `TreeListViewPerformanceTests`, so a user filter on anything else
       brings the category back.
     - The README says "replaces", which is correct.
   - **CI.** `.github/workflows/build.yml` already passes `TestCategory!=Performance` in every filter. No workflow, script or doc in the
     repository runs the category by default or relies on it running, so CI coverage does not change.
   - **The two `LanguageFeatures` projects** inherit the same value, so they are filtered exactly as before.
   - **Test Explorer.** Visual Studio does not read this MSBuild property (expected, not checked here), so Performance tests still run
     from there.
3. **Decoration coalescing: sound.**
   - **The read.** `Invalidate()` runs at once, so a read in the same turn sees the change (pinned by the updated test).
   - **One publish per turn.** `_isDecorationPublishQueued` posts one callback per turn, and `_isDecorationPublishPending` is cleared by
     any `Publish`.
   - **A load publish in the same turn**, a batch end, a selection or the 50 ms load timer, tells the view with the new decorations already
     in the rows, and the queued callback then does nothing. A decoration change after that publish but in the same turn sets pending again,
     and the already queued callback publishes it. No path clears pending without a publish, so no change is dropped.
   - **A held load answer.** When a load answer is held (`PendingLoads > 1`), the decoration publish releases it early. That matches
     preview.76, where the decoration publish was immediate.
   - **Batches.** The posted callback cannot run inside a batch, because the batch is synchronous on the same thread.
   - **Dispose while queued.** `Publish` returns on `_isDisposed`.
   - **No dispatcher.** The controller requires a single-threaded context (`CreateDispatcher`), so there is no inline path.
   - **Mutations, each killed:**
     - An immediate `Publish` fails the burst test in TreeList and the WPF badge-burst harness test.
     - Dropping the pending reset in `Publish` fails "already told".
   - **The host.** `ExplorerProblemBadges` in the host reads the source in its tests, not the controller, so nothing there assumed a
     synchronous publish.
4. **Command surface: sound for the emitters, with new findings 1 and 2.**
   - **The behavior change is real.** Probe: a registration made on the dispatcher thread, followed by `surface.Menus.Count` in the same
     callback, read 0, and 1 after the turn. Before, `InvokeOnHandlerThreadAsync` ran the rebuild inline on that thread.
   - **Who reads the surface right after a registration:**
     - The WPF and Avalonia emitters follow `Rebuilt` through `SurfaceSubscription`, so emitted menus and toolbars catch up one turn later.
       That includes a toolbar created for a name that does not exist yet, which starts empty and fills on `Rebuilt`.
     - `CreateContextMenu` reads the catalog, not `Menus`.
     - In the host, no production code reads `Surface.Menus` or `Toolbars`. Its emitter wraps `CommandSurfaceEmitter`. Its surface tests run
       with no runner dispatcher or with `InlineUiDispatcher`, so they still see the rebuild at once.
     - The guide says the rebuild "waits for the turn that is running" but does not say that a reader in that turn sees the old lists, see
       new finding 2.
   - **No dispatcher.** `PostToHandlerThread` runs the callback inline, so each change rebuilds at once, as before, and `BeginUpdate` is
     the way to coalesce.
   - **Dispose.** A rebuild queued before `Dispose` checks `_isDisposed` and does nothing (existing test). So does a scope that ends after
     the surface was disposed (probe: 0 extra rebuilds).
   - **Exceptions.** A `using` scope whose body throws still ends the hold and rebuilds once (probe). A scope that is never disposed holds
     the rebuilds forever, which follows from the contract.
   - **Nesting.** Nested scopes rebuild once when the outermost ends. A second `Dispose` of a scope is a no-op (`Interlocked`).
   - **Thread affinity.** `PostToHandlerThread` posts to the dispatcher thread even from that thread, and runs inline on the caller
     without a dispatcher, as documented. A scope ended off the UI thread with a dispatcher still rebuilds on the UI thread.
   - **Mutation, killed:** dropping the queued-flag check fails the one-turn test.
5. **The filter-typing harness: sound.** With the 300 ms pump cut to zero, the count test still sees one publish per key, so its count does
   not depend on that wall-clock window. The budget test carries `Performance`.

### New findings

1. **Low. A rebuild still pending after a scope is not cleared, so a later empty scope rebuilds again.**
   - **Where.** `CommandSurface.cs:268`.
   - **Scenario.** With a dispatcher, a registration outside a scope queues a rebuild. A scope opens, a registration inside it sets
     `_isRebuildPending`, and the scope ends while the rebuild is still queued. `EndUpdate` returns on `_isRebuildQueued` and leaves
     `_isRebuildPending` set. The queued rebuild then runs and sees both registrations. A later `BeginUpdate().Dispose()` with no change
     rebuilds once more. Probe: 1 rebuild, then 2 after the empty scope. No change is lost, only a rebuild is wasted.
   - **Related.** A rebuild queued before a scope opened also runs inside the scope (probe), which the summary "holds back the rebuilds"
     does not cover.
   - **Fix.** Clear `_isRebuildPending` in the queued callback, or in `EndUpdate` when a rebuild is already queued. Say in the remarks that
     a scope holds back the changes made inside it.
2. **Nit (doc). The guide does not say that a reader in the same turn sees the old menus.**
   - **Where.** `docs/CommandsSurfacesGuide.md:199-202` and the `BeginUpdate` remarks.
   - **Scenario.** A host with a dispatcher that registers a command and then reads `Menus` or `Toolbars` in the same handler, for example
     to show or count them, reads the lists from before the registration. Before this batch it read the new ones. No consumer here or in the
     host does this today.
   - **Fix.** One sentence: the lists change after the turn, and a host that must read them at once calls `Rebuild()`. The callback
     exceptions also differ between the two modes of `PostToHandlerThread`: they reach the dispatcher's unhandled path with a dispatcher,
     and the caller without one. The docs could say so, and the threads section of `CommandsGuide.md` could list `PostToHandlerThread`.
3. **Low (test coverage). The default exclusion also drops tests that assert no budget.**
   - **Where.** `tests/Directory.Build.props:14`, and `tests/TestSupport/README.md:27`, which claims that "the deterministic functional
     coverage ... stays selected".
   - **Scenario.** Before this batch only the `LanguageFeatures` projects left `Performance` out of a local default run. CI left it out
     everywhere already. Now no default run, local or CI, runs these tests, which assert behavior and not a budget:
     - `Run_CaptureUnavailable_DoesNotReportTruncation` (`ProcessRunnerTests.cs:810`) asserts no time at all.
     - `Typing_OverALongList_RealizesOnlyTheVisibleRows` (`QuickPickPresenterPerformanceTests.cs:28`) asserts a count of realized rows.
     - `AReloadOfAnExpandedWorkspace_RefreshesTheViewOnce` (`TreeListViewPerformanceTests.cs:77`) is a count test that inherits the
       category from the class (`:22`). The controller has a default-run equivalent in `TreeListControllerBatchingTests`.
     - The new count halves of `ConvertLineTerminators_` and `ConvertIndentationToTabs_OfThousandsOfLines` ("RaisesOneChange") went out
       together with their scaling ratios.
   - **Fix.**
     - Move the class-level category of `TreeListViewPerformanceTests` onto the budget methods.
     - Split the count or behavior assertions of the others into untagged tests.
     - Or soften the README sentence.
4. **Nit (test). "Follows the parent" for a synthetic row is not pinned.**
   - **Where.** `TreeListView.Common.cs:718` and `TreeListViewHeldRowsTests.cs:83`.
   - **Scenario.** Making `FindSyntheticRow` always answer `MovedRow` passes all 162 Avalonia and 144 WPF tests. The "moved with its folder"
     test asserts that the selection is left alone, which `MovedRow` also gives. The controller ignores a press on a synthetic row either
     way. The path is still observable in two places, which nothing checks:
     - `HitAt` gives the loading row as a drop target, where `MovedRow` gives `DropHit.None`. Outside a hold this is every loading row.
     - The view captures the pointer and calls `HandlePress`.
   - **Fix.** Assert the `DropHit` (or `FindSyntheticRow` through `RowAt`) for a loading row that moved inside a hold and for one outside a
     hold.

### Test runs on this tree (all clean after the reverts)

| Project | Passed | Skipped |
|---|---|---|
| TreeList | 347 | 0 |
| TreeList.Files | 166 | 0 |
| TreeList WPF | 144 | 0 |
| TreeList Avalonia | 162 | 0 |
| Commands | 458 | 0 |
| Commands.Surface | 43 | 0 |
| Commands.Surface WPF | 26 | 0 |
| Commands.Surface Avalonia | 38 | 0 |
| TextFiles | 253 | 1 |

- **The Performance category of TreeList WPF:** 8 passed with the filter.
- **`Nickelony.Repository.Tests`:** 293 passed after this record.

### Not checked

- The full parallel run.
- The host's own test suites against `preview.77`.
- A screen reader against a live hold.
- Visual Studio Test Explorer's handling of the property.

## 2026-11-24 (preview.78 batch): af3231b34..HEAD

The fixes of the Opus verification of preview.77. One commit for a finding or a small group, and the version `1.0.0-preview.78` is in the last commit before this record. A mutation of the source, reverted after the run,
shows that each new test fails without its fix, and the mutated file is touched after the revert.

- **New finding 1, fixed in `82750f7fd`.** The queued rebuild of the command surface clears the pending flag, because the rebuild it runs covers every change so far, so a scope that ends while a rebuild is queued leaves nothing
  for a later empty scope. A rebuild queued before a scope opened does not run inside the scope: it records the change as pending and returns, and the end of the scope rebuilds once for it and for the changes made inside.
  The remarks of `BeginUpdate` say what a scope holds back. Two tests: the scope that ends while a rebuild is queued (1 rebuild, and an empty scope afterwards adds none; removing the clearing fails it) and the rebuild queued before
  the scope (0 inside, 1 at its end; removing the deferral fails it).
- **New finding 2, fixed in `82750f7fd`.** `docs/CommandsSurfacesGuide.md` says that a host that reads `Menus` or `Toolbars` in the turn of a registration reads the lists from before it, that `Rebuild()` brings the new ones at once, and what a
  scope does, and that the surface contains the fault of a rebuild whether it runs at once or queued. The doc of `PostToHandlerThread` and the threads section of `docs/CommandsGuide.md` say where an exception of the callback goes: to
  the unhandled-exception path of the dispatcher with one, and to the caller without one.
- **New finding 3, fixed in `c502f4480`.** The deterministic assertions left the `Performance` category and run by default again.
  - `Run_CaptureUnavailable_DoesNotReportTruncation`, `Typing_OverALongList_RealizesOnlyTheVisibleRows` and `Apply_WithStructStyle_DoesNotAllocatePerCall` asserted no time, so they lost the tag.
  - The two override tests of `ProcessRunnerTests` (a bound of 10 s against a period of 30 s) guard a ceiling and lost it too, while the three drain and cancel tests that compare the elapsed time with a grace period keep it.
  - `AReloadOfAnExpandedWorkspace_RefreshesTheViewOnce` is the one test of `TreeListViewPerformanceTests` that the default run keeps, because the category moved from the class to its five timing methods.
  - Each of these now has an untagged half and a tagged half: the line terminator and indentation conversions ("RaisesOneChange" and "ScalesWithTheLineCount"), the 30,000 blank lines toggle, the long quote run and the masked large document of the comment
    operations, the hunk edits of the two diff shapes ("ReproducesTheNewText"), the line metadata of a large snapshot, the allocation bounds of the semantic tokens, and the elements and templates of the transcript stream.
  - `tests/TestSupport/README.md` says that only a wall-clock budget or a scaling ratio carries the category and nothing else, so its sentence about the deterministic coverage is true. Every test that still carries it asserts a time or a ratio, which
    I checked one by one; the ones that run apart passed with a filter of the category.
- **New finding 4, fixed in `dccd5a251`.** `HitAt` is internal, and three tests read it: a drop on the loading row of a folder that moved inside a hold answers the live index (4), a drop on a loading row that left answers `DropHit.None`, and a drop on a loading row
  outside a hold is the row itself. Making `FindSyntheticRow` always answer "moved" fails the first and the third in WPF and in Avalonia.
- **Test count.** `dotnet build Nickelony.slnx --no-incremental` ended with 0 errors, and `dotnet test Nickelony.slnx --no-build --logger "trx;LogFilePrefix=p78"` reported 29,280 passed, 111 skipped and 0 failed tests in 102 test projects, with no run aborted and no failed
  outcome in a TRX file, which is 31 tests more than the run of preview.77 because the halves above run by default.
- **Pack.** `dotnet pack Nickelony.slnx -c Release` into the feed of the sibling checkout wrote 98 packages of `1.0.0-preview.78` (98 `.nupkg` and 98 `.snupkg`), and the pack log has no error.

## Verification of preview.78 (Opus)

Independent review of `af3231b34..8f485a215` (3 code commits, the version and the record). Read the full diff and the code around it,
compared each split test with its pre-split form (`git show af3231b34:<path>`), swept every test that still carries `Performance`, ran
throwaway probe tests and mutations of the source (each reverted, the file touched after the revert, and the projects run again clean).
No code change is committed. Line numbers are those of `8f485a215`.

### Verdicts

1. **The pending flag and the scope semantics of `CommandSurface`: fixed, no new bug.**
   - **The fix.** The queued callback clears `_isRebuildQueued` and, at depth 0, `_isRebuildPending` under `_updateGate`, then rebuilds
     (`CommandSurface.cs:285-304`). At a depth above 0 it marks the change pending and returns, so the end of the outermost scope rebuilds
     once. `_isRebuildPending` is only set at a depth above 0, so a pending flag that the callback clears at depth 0 always belongs to a
     scope that ended while the rebuild was queued, and the rebuild that runs reads the catalog after every such change. No change is lost.
   - **Probes, each passed:**
     - Nested scopes with a rebuild queued before them: 0 rebuilds inside, none after the inner end, 1 after the outer end with both
       menus, and an empty scope afterwards adds none. Each scope disposed twice changed nothing (`Interlocked`).
     - A scope opened on the test thread and disposed twice from a pool thread: 1 rebuild, on the dispatcher thread.
     - The surface disposed while a scope is open and a rebuild is queued: the callback inside the scope defers, the end of the scope queues
       one, and it does nothing because `_isDisposed` is set. 0 rebuilds.
     - No dispatcher: a registration rebuilds at once, a scope rebuilds once at its end, and an empty scope rebuilds nothing.
     - 200 parallel scopes, each with one registration: 200 menus after the dispatcher drained, and an empty scope afterwards rebuilt
       nothing, so no pending flag was left behind.
   - **Races.** A change that comes while the callback rebuilds outside the lock sees `_isRebuildQueued` already false, so it queues a new
     rebuild. A scope ended on another thread while the callback runs either ends before the callback takes the lock (the callback rebuilds
     for it) or after (its own end queues one). Both are covered.
   - **Behavior change, documented.** A queued rebuild that reaches the dispatcher while any scope is open, including a scope of another
     thread or one that is never disposed, now waits for that scope. The remarks and the guide say so.
   - **Mutations, each killed:**
     - Dropping the pending clear in the callback fails the "ends while a rebuild is queued" test.
     - Dropping the depth deferral fails the "queued before the scope opened" test (and the nested probe).
   - See new finding 2 for the wording of "a scope that sees no change".
2. **The docs: fixed.**
   - `docs/CommandsSurfacesGuide.md:199-207` says that a reader in the turn of a registration sees the old lists, that `Rebuild()` brings
     the new ones at once, and that the surface contains a rebuild fault in both modes, which matches `RebuildContained`.
   - The `PostToHandlerThread` remarks (`CommandRunner.cs:73-78`) and the threads section of `docs/CommandsGuide.md:465-468` match the code
     (`dispatcher.Post` with a dispatcher, an inline call without one) and the `IUiDispatcher.Post` contract, whose exception goes to the
     unhandled-exception path of the dispatcher.
3. **Deterministic assertions out of `Performance`: fixed, with new finding 1.**
   - **Each split pair against its pre-split test.** The untagged half keeps every non-time assertion of the original, with the same input:
     - The 30,000 blank lines toggle, the long quote run (`IsNull`, same text), and the masked large document (length, line count, no comment).
     - The semantic tokens allocation bounds (both budgets, `ApplyTokens` and `ClearTokens`).
     - The transcript elements and templates.
     - The line terminator and indentation counts.
     - The hunk edits of both diff shapes (`ReproducesTheNewText`).
     - The line metadata of the large snapshot.
     - The tagged halves keep only the measurement. None was dropped or weakened. The one assertion that stayed on the tagged side is the
       length of the larger masked text (`CommentOperationsInvariantTests.cs:133`), which was in a `Performance` test before too, so
       nothing left the default run.
   - **Untagged whole tests.** `Run_CaptureUnavailable_DoesNotReportTruncation`, `Typing_OverALongList_RealizesOnlyTheVisibleRows` and
     `Apply_WithStructStyle_DoesNotAllocatePerCall` assert no time. The allocation probes read `GC.GetAllocatedBytesForCurrentThread`, so a
     parallel run does not inflate them. The two override tests bound 50 ms against 10 s, which is a hang guard.
   - **`TreeListViewPerformanceTests`.** The class lost the category, and the five timing methods carry it. The count test asserts only the
     row count and the version.
   - **They run by default.** The normal-verbosity logs of the default runs list each new untagged half as passed: the shared halves in the
     WPF and the Avalonia projects, and the others once. The `Performance` filter of `CodeKit.Text.Tests`, `CodeKit.Editor.Tests` and
     `Subprocess.Tests` runs 3 tests each, and all 3 passed in each.
   - **The sweep.** All 25 `Performance` tags were checked one by one. Each tagged test asserts a time or a ratio. Some also assert a
     precondition (`ApplyTokens` at `SemanticTokensColorizerTests.Smoke.cs:108`, the row count at `TreeListControllerFilterTests.cs:374`,
     the first line at `IndentationGuideRendererTestsBase.cs:400`), which is acceptable. Three `ProcessRunnerTests` assert more than that,
     see new finding 1.
4. **The "follows the parent" test via an internal `HitAt`: fixed.**
   - **Visibility.** `HitAt` went from private to internal (`TreeListView.Common.cs:982`). The WPF and Avalonia assemblies grant
     `InternalsVisibleTo` only to `Nickelony.Toolkit.TreeList.Wpf.Tests` and `Nickelony.Toolkit.TreeList.Avalonia.Tests`
     respectively, and no production code calls `HitAt` from outside the view.
   - **Mutations, each killed in WPF and in Avalonia:**
     - `FindSyntheticRow` always answering `MovedRow` fails "follows the folder to its live index" and "outside a hold is the row itself".
     - `FindSyntheticRow` always answering the candidate fails "a loading row that left the list is no row" and the existing "press on a
       loading row that left the list" test.

### New findings

1. **Low (test coverage, doc). Three tests in `Performance` still assert behavior that no default run checks.**
   - **Where.** `ProcessRunnerTests.cs:390`, `:492` and `:677`, and `tests/TestSupport/README.md:29-32`, which says that a test with the
     category "asserts nothing else".
   - **Scenario.** These tests assert the outcome, the exit code, the null captures, the read calls, `KillEntireProcessTreeCalls == 0` and
     `Disposed`, besides the elapsed time.
     - `Run_OutputDrainStaysPending_` and `Run_BothStreamsHeld_` are mostly covered by the untagged drain override test (Exited, no output).
     - `RunAsync_TokenCanceledDuringOutputDrain_OutcomeStaysExited` is the only test of a token canceled during the drain: the outcome
       stays `Exited`, the tree is not killed, and the handle is disposed. Its only time assertion is a lower bound (at least 300 ms against
       a 400 ms drain), which load cannot fail. So this behavior runs in no default run, local or CI, and the README sentence is false
       for these three.
   - **Fix.**
     - Untag `RunAsync_TokenCanceledDuringOutputDrain_OutcomeStaysExited`, because a lower bound is no budget.
     - Or split the outcome assertions of the three into untagged tests.
     - Or soften the README to "asserts nothing that a default-run test does not also check".
2. **Nit (doc). "A scope that sees no change rebuilds nothing" has an exception.**
   - **Where.** `CommandSurface.cs:233` and `docs/CommandsSurfacesGuide.md:204-205`.
   - **Scenario.** When a rebuild queued before the scope reaches the dispatcher while the scope is open, the scope rebuilds once at its
     end even though no change was made inside it. The new test `BeginUpdate_ARebuildQueuedBeforeTheScopeOpened_RunsOnceAtTheEndOfTheScope`
     pins exactly that, with an empty scope. The behavior is right, and only the sentence overstates it.
   - **Fix.** "A scope that sees no change and holds back no queued rebuild rebuilds nothing."

### Test runs on this tree (all clean after the reverts)

| Project | Passed | Skipped |
|---|---|---|
| Commands | 458 | 0 |
| Commands.Surface | 45 | 0 |
| Commands.Surface WPF | 26 | 0 |
| Commands.Surface Avalonia | 38 | 0 |
| TreeList WPF | 148 | 0 |
| TreeList Avalonia | 166 | 0 |
| CodeKit.Editor | 1,829 | 0 |
| CodeKit.Editor WPF | 1,377 | 0 |
| CodeKit.Editor Avalonia | 1,366 | 0 |
| LanguageFeatures WPF | 1,134 | 0 |
| LanguageFeatures Avalonia | 1,123 | 0 |
| Markdown WPF | 262 | 13 |
| Markdown Avalonia | 255 | 0 |
| CodeKit.Text | 560 | 0 |
| QuickPick WPF | 83 | 0 |
| QuickPick Avalonia | 93 | 0 |
| Subprocess | 275 | 0 |

- **The first LanguageFeatures WPF run aborted** after 576 tests, with the test host crashing on `UCEERR_RENDERTHREADFAILURE` in the WPF
  render thread (`HwndTarget.UpdateWindowSettings`). That is a failure of the desktop's render thread and not of a test of this batch. The
  rerun passed all 1,134 tests.
- **`Nickelony.Repository.Tests`:** 293 passed after this record.

### Not checked

- The full solution run and the pack.
- The host's own test suites against `preview.78`.
- The `Performance` category of the WPF and Avalonia projects.

## 2026-11-24 (preview.79 batch): 5215a2f9f..HEAD

The two items of the Opus verification of preview.78, and a test that failed in the full run. The version `1.0.0-preview.79` is in the commit before the last test fix, and no source of a package changed after it.

- **New finding 1, fixed in the first commit.** The three `ProcessRunnerTests` drain tests that carried `Performance` while they also asserted behavior are split. `Run_OutputDrainStaysPending_ReportsOutputUnavailable`,
  `Run_BothStreamsHeld_ReportsBothCapturesUnavailable` and `RunAsync_TokenCanceledDuringOutputDrain_OutcomeStaysExited` assert the outcome, the exit code, the null captures, the read count, the kill calls and the disposal, and run by default; the
  timing halves (`...EndsWithinTheGracePeriod`, `...BoundsTheCaptureByASingleDrainPeriod`, `...KeepsTheDrainGracePeriodOfItsOwn`) keep the category and assert only elapsed time, and they pass with a filter of the category. The default run holds three
  tests more in that project (265 passed, 13 skipped). Making the runner report no exit code fails 28 tests of the project, among them the behavior halves, so they guard the behavior without the clock. The rule of `tests/TestSupport/README.md` holds.
- **New finding 2, fixed in the same commit.** The remarks of `BeginUpdate` and the guide say that a scope that sees no change and holds back no queued rebuild rebuilds nothing.
- **A failure of the full run, fixed in the last commit.** `LinesChanged_AfterATokenizerPass_NamesTheLinesItReached` of the TextMate suite (Avalonia, shared with WPF) failed once in the first full run and passed in three runs alone and in the second full run.
  It read the list of events as soon as the model had tokens for the line, and the session raises its event a moment after the model has them, so it now waits for the event (up to 30 seconds) and says so when none comes. The test is not part of this
  batch otherwise, and I did not prove the race by a mutation; the cause is the order of the two steps in the test.
- **Test count.** `dotnet build Nickelony.slnx --no-incremental` ended with 0 errors, and `dotnet test Nickelony.slnx --no-build --logger "trx;LogFilePrefix=p79b"` reported 29,283 passed, 111 skipped and 0 failed tests in 102 test projects, with no run aborted and no
  failed outcome in a TRX file; the first run of the batch had that one failure above.
- **Pack.** `dotnet pack Nickelony.slnx -c Release` into the feed of the sibling checkout wrote 98 packages of `1.0.0-preview.79` (98 `.nupkg` and 98 `.snupkg`), and the pack log has no error.

- **Follow-up of the Opus verification of preview.79 (tests and a comment only, no version bump, no pack; `preview.79` stays the packed version).**
  - `RunAsync_TokenCanceledDuringOutputDrain_KeepsTheOutputThatArrivesAfterTheCancellation` runs by default: the fake releases the held standard output 100 ms after the cancellation (new `FakeProcessHandle.ReleaseStandardOutput`), the drain grace period is 30 s, and the result must be `Exited` with the output `late output`. Making the standard-output drain at `ProcessRunner.cs:135` honor the token of the caller as well fails it; the timing half keeps the category.
  - `LinesChanged_AfterATokenizerPass_NamesTheLinesItReached` now waits for the pass that `Start` begins before it subscribes, waits for an event of the insert, and asserts that one range covers the inserted line and that no range reaches past the last line. A new test, `LinesChanged_ANotificationWithoutRangesOrWithAZeroBasedOne_CoversTheWholeDocument`, pins the whole-document fallback and the one-based range. In WPF and Avalonia the wrong-lines mutation `(999, 999)` fails both tests, and a wrong fallback end (`lastLineIndex = 5`) fails the fallback test.
  - The remarks of `CommandSurface.BeginUpdate` are rewrapped to the width of the other doc comments.
  - Test runs after the change: Subprocess 266 passed and 13 skipped, TextMate WPF and Avalonia 123 passed each, and the Repository tests are rerun below.

## Verification of preview.79 (Opus)

Independent review of `5215a2f9f..9c0c36276` (2 code commits, the version and the record). Read the full diff, compared each split
test with its pre-split form (`git show 5215a2f9f:<path>`), read the session and colorizer code behind the TextMate fix, and ran
mutations of the source (each reverted with `git checkout`, the file touched after the revert, and the projects run again clean). No
code change is committed. Line numbers are those of `9c0c36276`.

### Verdicts

1. **The three `ProcessRunnerTests` splits: done right, with new finding 1.**
   - **Inputs.** Each pair shares one private helper whose body is the pre-split arrange and act, unchanged: the 50 ms drain
     (`RunWithADrainThatStaysPending`), the 1 s drain of both streams (`RunWithBothStreamsHeld`, the period now a static field at
     `ProcessRunnerTests.cs:521` with the same value), and the 400 ms drain with the token canceled 100 ms after the exit wait
     (`RunCanceledDuringTheDrainAsync`).
   - **Untagged halves keep every non-time assertion.**
     - `:390` keeps `Exited`, exit code 0, null output and one read call.
     - `:500` keeps `Exited` and both null captures.
     - `:695` keeps `Exited`, exit code 0, null output, no kill call and `Disposed`.
   - **Tagged halves assert only time** (`:402`, `:511`, `:708`), with the same bounds as before.
   - **They run by default.** The normal-verbosity log of the default run lists the three untagged halves as passed and none of the
     tagged ones: 278 tests, 265 passed, 13 skipped. The 13 skips are platform tests (Unix shells, the POSIX watchdog). The filter
     `TestCategory=Performance` runs exactly the three tagged halves, and all passed.
2. **The `CommandSurface` sentence: matches the code.**
   - A change inside a scope sets `_isRebuildPending` (`CommandSurface.cs:252-256`). A queued callback that runs at a depth above 0 sets
     it too (`:293-297`). `EndUpdate` queues a rebuild only when the flag is set and none is queued (`:271`). So an outermost scope
     rebuilds at its end exactly when it saw a change or held back a queued rebuild. When the scope ends before the queued callback
     runs, the callback rebuilds by itself at depth 0, which the sentence does not claim for the scope. Both the remarks (`:233`) and
     the guide (`docs/CommandsSurfacesGuide.md:204-205`) say that. See new finding 3 for the line width.
3. **The TextMate test fix `c0d50ddd0`: no product ordering bug hidden, and it still fails when no event comes, but see new finding 2.**
   - **The order in the product.** The session raises `LineColorsChanged` synchronously inside its `ModelTokensChanged` listener, on
     the tokenizer thread, after `LineList.RevalidateAcrossChanges` (`TextMateHighlightingSession.cs:357-383`). Nothing is queued or
     posted. TextMateSharp stores the tokens of a batch before it notifies its listeners, and the colorizer listener, registered
     first, only widens a pending range and posts a redraw. So a subscriber always gets the event after the colors are readable,
     which is the order a caller can rely on. No contract promises the reverse (event before the tokens are visible), and the test
     relied on that reverse order. The 30 s bound is a hang guard. A probe that printed each raise saw all three events on the
     tokenizer thread within the same millisecond, and the test passed in 6 ms by default.
   - **Mutation: no event.** Replacing the raise with `_ = handler;` fails the test in WPF and Avalonia after 30 s with "The session
     raised no change of line colors after the tokenizer pass." Killed.
   - **Mutation: wrong lines.** Raising `(999, 999)` for every tokenizer pass leaves all 122 tests of each project green. Survived.
   - **Mutation: event delayed 300 ms.** The old and the new test both pass. A sleep on the tokenizer thread also stalls the next
     batch, so it cannot open the race. The race needs the line 2 batch to be the first one that reaches the subscriber, and I did not
     reproduce it. The explanation in the record fits the code.

### New findings

1. **Low (test coverage). The behavior "the drain keeps its own grace period" runs in no default run.**
   - **Where.** `ProcessRunnerTests.cs:695` and `:708`, and the drain at `ProcessRunner.cs:135` and `:263`.
   - **Scenario.** The point of `RunAsync_TokenCanceledDuringOutputDrain_*` is that a token canceled during the drain does not cut the
     drain short. The untagged half cannot see that: a drain that also honors the caller's token still ends with `Exited`, exit code
     0, a null output (the read is canceled, which reports unavailable output), no kill and a disposed handle.
     - Mutation: `ReadCapturedOutputAsync(ct => process.ReadStandardOutputAsync(CancellationTokenSource.CreateLinkedTokenSource(ct,
       cancellationToken).Token), drainGracePeriod)`.
     - The default run stayed green (265 passed). Only the tagged `KeepsTheDrainGracePeriodOfItsOwn` failed, in 112 ms.
     - Its only assertion is a lower bound of 300 ms, which load cannot break. So the category guards nothing machine-dependent here.
       It only takes the one assertion that pins the behavior out of the default run. That is the case the preview.78 finding named
       ("a lower bound is no budget").
   - **Fix.** Any one of:
     - Untag `RunAsync_TokenCanceledDuringOutputDrain_KeepsTheDrainGracePeriodOfItsOwn`. The README rule allows it, since a lower
       bound is no budget.
     - Or make the behavior visible without the clock. Let the fake complete the held output some time after the cancellation, with
       a drain much longer than that, and assert in the untagged half that `StandardOutput` is the text and not null.
2. **Low (test coverage). `LinesChanged_AfterATokenizerPass_NamesTheLinesItReached` names no lines.**
   - **Where.** `TextMateHighlightingSessionTests.cs:81-114`, and the range mapping at `TextMateHighlightingSession.cs:364-382`.
   - **Scenario.**
     - The test asserts only that some event came, as it did before this batch. The mapping from one-based `ModelRange` numbers to
       zero-based indexes and the whole-document fallback for an empty or zero-based range are pinned by no test of the TextMate
       suites. The mutation to `(999, 999)` survived in WPF and in Avalonia.
     - The probe also showed that the events of the initial pass of `Start` can still arrive after the test subscribes (`0..0` and
       `0..3` before `1..2`). So the event the test sees need not come from the insert at all.
   - **Fix.**
     - Wait for the initial pass before subscribing.
     - Then wait, under the same 30 s guard, for an event whose range covers line 0 (the inserted comment) or line 2, and assert that
       every collected range lies within the document's line count.
     - Or rename the test to what it checks.
3. **Nit (format). The new remarks line of `BeginUpdate` is 160 characters wide.**
   - **Where.** `CommandSurface.cs:233`.
   - **Scenario.** The sentence grew in place without a rewrap. The neighboring lines of the block are 117 to 131 characters, and the
     repository sets `stanza_max_line_length = 150` and `stanza_doc_max_line_length = 120`.
   - **Fix.** Rewrap the paragraph.

### Test runs on this tree (all clean after the reverts)

| Project | Passed | Skipped |
|---|---|---|
| Subprocess | 265 | 13 |
| Subprocess, `TestCategory=Performance` | 3 | 0 |
| Commands.Surface | 45 | 0 |
| TextMate WPF | 122 | 0 |
| TextMate Avalonia | 122 | 0 |

- **`Nickelony.Repository.Tests`:** 293 passed after this record.

### Not checked

- The full solution run and the pack.
- The race of the old TextMate test, which I explained from the code and did not reproduce.

### Verification of the preview.79 test follow-up (Opus)

Independent check of `695377b9a` (tests, a comment and the record; no version bump). Read the diff and the note it added, read
the drain at `ProcessRunner.cs:131-149` and `:263-282`, the fake handle, and the range mapping at
`TextMateHighlightingSession.cs:357-383`, and ran mutations of the source. Each mutation was reverted with `git checkout`, the file
touched, the project rebuilt, and the suite run again clean. No code change is committed.

**Verdict: the two test gaps are closed. Both new tests pin what they claim, and none of them flaked. Three nits remain, none
blocking.**

#### Verdicts

1. **The untagged drain test: closes new finding 1 of the preview.79 verification.**
   - **What it does.** `RunAsync_TokenCanceledDuringOutputDrain_KeepsTheOutputThatArrivesAfterTheCancellation`
     (`ProcessRunnerTests.cs:706-731`) has no category. A registration on the caller's token releases the held standard output
     100 ms after the cancellation through `FakeProcessHandle.ReleaseStandardOutput` (`FakeProcessHandle.cs:140`). The drain grace
     period is 30 s, so the release comes well before the period ends. The test asserts `Exited`, `"late output"` and no tree kill.
   - **Mutation: the drain honors the token.** I linked the caller's token into the standard-output read at `ProcessRunner.cs:135`,
     which is the mutation of the preview.79 finding. The default run failed 1 of 279 tests, and the failure was this test, on
     `Assert.AreEqual("late output", result.StandardOutput)`, in 109 ms. Under a name filter the tagged
     `KeepsTheDrainGracePeriodOfItsOwn` failed too, and `OutcomeStaysExited` stayed green, as expected. Killed.
   - **Bounds.** A drain that never ends is still bounded: the 30 s period returns null, and the test then fails on the output.
2. **The TextMate tests: close new finding 2 of the preview.79 verification.**
   - **Insert test.** `LinesChanged_AfterATokenizerPass_NamesTheLinesItReached` waits for the pass of `Start` before it subscribes,
     waits under the 30 s guard for an event, waits for the pass again, and then asserts two things. One range must cover line 0,
     and no range may end past `Document.LineCount`.
   - **Fallback test.** `LinesChanged_ANotificationWithoutRangesOrWithAZeroBasedOne_CoversTheWholeDocument` drives the listener
     directly with three notifications: no ranges, `Range(0, 1)` and `Range(2, 3)`. It asserts `0..int.MaxValue - 1` for the first
     two and `1..2` for the third.
   - **Mutations.** Each ran in WPF and in Avalonia, with the same result in both.

     | Mutation of `TextMateHighlightingSession.cs` | Insert test | Fallback test | Rest of the 123 |
     |---|---|---|---|
     | Raise `(999, 999)` for every notification | failed | failed | green |
     | Fallback end `lastLineIndex = 5` | passed | failed | green |
     | No `- 1` on either bound (off by one) | failed | failed | green |
     | No `- 1` on the first bound only (3 runs each) | failed every run | failed every run | green |
     | Zero-based range check removed | passed | failed | green |

   - **Stale events.** The first-bound mutation shows that a stale event of the initial pass does not meet the "covers line 0"
     assertion, which was the concern of the preview.79 probe. The insert test failed in all six runs of that mutation.
3. **The `BeginUpdate` rewrap: the text is unchanged.** With the comment markers and whitespace stripped, the old and the new
   remarks have the same MD5 hash. See new finding 1 for the layout.
4. **The record.** The counts in the note match my runs (Subprocess 266 passed and 13 skipped, TextMate 123 each), and so do the
   mutation claims. See new finding 3.

#### New findings

1. **Nit (format). The rewrapped remarks of `BeginUpdate` still fail the repository's doc layout rule.**
   - **Where.** `CommandSurface.cs:230-236`, reported at `:238`.
   - **Scenario.** The build of `Nickelony.Toolkit.Commands.Surface` still reports `ZA0901` ("Lay out the documentation comment of
     this member") for `BeginUpdate`, as it did before the rewrap. It is one of only two `ZA0901` warnings in the project; the
     other is at `SurfaceCommand.cs:46`.
     - Lines 230 and 232 are 121 characters with one tab, so they are 124 columns wide at `tab_width = 4`. That is over
       `stanza_doc_max_line_length = 120`.
     - Lines 230, 231 and 234 end on "so", "the" and "that", which are in `stanza_doc_weak_line_end_words`.
   - **Fix.** Rewrap the paragraph to 120 columns with no line that ends on a weak word, or apply the `ZA0901` code fix.
2. **Nit (format). The new using and one new assertion of `TextMateHighlightingSessionTests.cs` break the local rules.**
   - **Where.** `TextMateHighlightingSessionTests.cs:1` and `:123`.
   - **Scenario.**
     - `using TextMateSharp.Model;` was added above the `Nickelony.*` usings, so the block is not sorted. `dotnet csharpier check`
       reports the file as not formatted at line 1, and the product file `TextMateHighlightingSession.cs` lists `TextMateSharp.*`
       after `Nickelony.*`.
     - The build reports a new `ZA0001` ("Add a blank line before this multi-line construct") at `:123`. That line is the
       multi-line `Assert.IsTrue` that follows the one-line assertion.
     - The test spells `TextMateSharp.Model.Range` in full to avoid `System.Range`. The product uses the alias
       `ModelRange = TextMateSharp.Model.Range`, which would read better here too.
   - **Fix.** Move the using below `Nickelony.Toolkit.ColorSpaces`, add the blank line before `:123`, and consider the alias.
3. **Nit (record). The follow-up note promises a Repository run "below" that the record did not have, and it sits above the
   verification it answers.**
   - **Where.** `REVIEW_FINDINGS.md`, the last bullet of the follow-up in the preview.79 batch section.
   - **Scenario.** The note says that the Repository tests "are rerun below", but no later entry recorded that run before this one.
     The note also sits inside the preview.79 batch section, above "## Verification of preview.79 (Opus)", although it answers
     that verification.
   - **Fix.** None needed beyond this entry, which records the run. Later follow-ups can go after the verification they answer.

#### Flakiness

- **Loop.** I ran each new test 5 times in a row: the Subprocess test by name, and `Name~LinesChanged_` in both TextMate projects.
  All 15 runs passed. The Subprocess test took 218 to 241 ms per run.
- **Parallel.** I ran the projects of the table below at the same time, with `--no-build` after a sequential build so that
  builds could not race on shared outputs. Every project passed.
- **Timing.** The drain test keeps the 100 ms cancellation after the exit wait of the existing `RunCanceledDuringTheDrainAsync`.
  The release comes 100 ms after the cancellation, against a 30 s drain, so load would have to delay it by almost 30 s to turn
  the test red.

#### Test runs on this tree (all clean after the reverts)

| Project | Passed | Skipped |
|---|---|---|
| Subprocess | 266 | 13 |
| TextMate WPF | 123 | 0 |
| TextMate Avalonia | 123 | 0 |
| `Nickelony.Repository.Tests` (parallel run, before this entry) | 293 | 0 |

- **`Nickelony.Repository.Tests` after this entry:** 293 passed.

#### Not checked

- The full solution run and the pack. The commit does not change the version.
- `CA1822` on `RunCanceledDuringTheDrainAsync` (`ProcessRunnerTests.cs:744`) predates this commit; I only noted it.

## 2026-11-26: 08240ae2a..1e5fefdab

- **F1**, blocker. A window box with no default button focused its first button, so Enter answered it and broke the
  promise of `MessageBoxDefaultButton.None`; the overlay did the same through its fallback. Fixed in `e0ed62c30`:
  with no content target and no default button the focus rests on the root of the modal, the window or the overlay,
  which takes the focus without being a tab stop, and the shared suite pins it in each presentation and engine.
  The first-control fallback goes with it. `2812d66ba` rewords one banned word that the first commit left in a test
  helper doc.
- **F2**, blocker. Closing the owner under an overlay left the task of `ShowAsync` pending forever and kept the owner
  alive through the handlers. Fixed in `2812d66ba`: the overlay dismisses its session when the owner closes and drops
  its handlers, and a test closes the owner. A window dismisses its session on owner close in `2d6b379d1`.
- **F3**, blocker. A session that ended on another thread raised `Ended` there, so the close handlers threw
  `InvalidOperationException` to the caller and the overlay stayed. Fixed in `2812d66ba`: the presenters capture the
  dispatcher and hand the close to it, `ModalSession` runs every handler of `Ended` and reports the faults together
  after the session ended, and the shared suite completes a session from a worker in each presentation and engine.
- **F4**, should-fix. Out-of-order close of several overlays restored the focus to a detached element, an overlay on a
  background window captured the keyboard focus of another window, and the lower overlay stayed enabled. Fixed in
  `6c633781c`: `OverlayScope` keeps the overlays of an owner in order, disables the one below the top, hands what a
  lower overlay remembered to the one above it when it closes out of order, and restores only an element that is
  inside the owner and shown, in each engine.
- **F5**, should-fix. `IModalContent.OnAccepting` was promised before Enter but only the overlay called it. Fixed in
  `32b16cea5`: the window runs the same step, `ModalButtonBehavior.NotifyAccepting`, on Enter on its way down, and a
  shared test checks each presentation. The click stays with the `IsDefault` button of the window.
- **F6**, should-fix. The base for dialogs. (a) WPF `ShowAsync` blocked for a modal window. Fixed in `c574b81e0`: it
  returns a pending task, the dialog opens from the dispatcher, and `ModalPresenter.Show` is the blocking call that
  `MessageBoxWindow.Show` and `Prompt` use. (b) No resizing. Fixed in `2d6b379d1`: `CanResize`, `MinWidth` and
  `MinHeight`, with the fixed window as the default. (c) No close veto. Fixed in `2d6b379d1`: `CanClose`, asked only
  for a user close while the session is open. There is no Escape path that dismisses a session, because Escape clicks
  the cancel button and that button answers, so the veto covers the close button, Alt+F4 and the close that a cancel
  button of a WPF dialog does by itself. (d) A failure while showing left handlers, overlay and scope count behind. Fixed in `5c9140e0e`: the
  modal takes itself down, the session stays open, and a deferred dialog faults the returned task.
- **F7**, nit. Several docs were wrong. Fixed in `bbe8fa6e9`: the Tab and arrow claim of the overlay, the reason that an
  Avalonia dialog never blocks, the focus restore (also in `6c633781c`), the owner rule of an Avalonia window with
  `IsModal` and no owner, the shrink rule of an oversized Avalonia window and the `Prompt` exception for a window
  that is not modal. The blocking sentences follow the code in `c574b81e0`.
- **F8**, nit. The test options cleared `IsModal`, so the Avalonia dialog path never ran under test, and the focus
  search existed four times. Fixed in `c574b81e0` and `bbe8fa6e9`: the options take `IsModal`, a shared test drives a
  modal window from inside its loop in each engine without blocking the runner, and an Avalonia suite covers a
  dialog and a window with no owner. Not changed: the focus search. Each engine needs its own tree walk, and
  the Modal and MessageBox packages cannot share one body, because a package reads no other package's internals
  and a public helper would add surface that nothing else asks for; each engine of each package keeps its half.

## 2026-11-26: e146294da..06307381f

- **F1**, blocker. The quick-pick input read three new keys that the theme variants filled with fixed colors, so a host
  that maps only the keys of the box colored the frame and left the input with the stock colors. Fixed in `e5763bf0a`:
  the variants define none of `QuickPickBoxInputBackground`, `QuickPickBoxInputBorderBrush` and
  `QuickPickBoxInputForeground`, which stay as keys that a host may define, the default style still sets the input
  properties from them, and a null property gives the input the background, border and foreground of the box (a trigger
  of the WPF template, internal actual brushes in Avalonia). The Repository guard lists the three keys as keys that no
  theme defines, the guide and the key summaries say so, the consumer import map names the corner radius of the frame,
  which is `0`, and the shared suite pins a host that maps only the box keys and a property that is set and cleared.
- **F2**, blocker. A worker that set a property or ended a busy scope raised `PropertyChanged`, `ErrorsChanged` and
  `CanExecuteChanged` on its own thread, and a WPF button threw there. Fixed in `6a1cf6a0a`: the base remembers the
  thread and the `SynchronizationContext` of its creation and posts the three notifications there from another thread,
  so the remark of the dialog synchronizer holds. A test posts through a context without a UI, and the shared suite
  changes the view model and ends a busy scope from `Task.Run` in the WPF and the Avalonia run. The notification stays on the calling
  thread for a view model that no context served.
- **F3**, should-fix. Busy work kept running when the dialog ended from outside, and a derived `CanClose` that never
  called the base lost the cancel of the work. Fixed in `6a1cf6a0a`: `Cancel` and the veto of the service answer the
  busy state before they ask the overridable `CanClose`, and `OnClosed` of the base is an explicit member that cancels
  the busy token before the new `OnClosedCore` hook runs. Tests close through `Close` of the service and through the
  owner, and override `CanClose` without the base.
- **F4**, should-fix. A modal window that failed to open from the dispatcher faulted the task, and the view model was
  still told that its dialog closed. Fixed in `1512f7928`: the service tells the view model only when the dialog ended.
  The synchronous failure already left the service clean. A view factory that returns `null` now fails with
  `InvalidOperationException`. Tests cover a throwing `OnOpened` in an overlay and in a window, and a view that cannot
  show.
- **F5**, should-fix. The title never followed a change of `Title`. Fixed in `1512f7928`: `DialogSynchronizer`, which
  replaces the frame synchronizer, sets the window title or the overlay caption, for a framed and an unframed view,
  and leaves the title of the owner window alone. Tests pin the window and the overlay in the WPF and the Avalonia run.
- **F6**, should-fix. `FilePickerFilter.Parse` dropped a malformed filter without a word. Fixed in `2737a0df8`: `Parse`
  throws `ArgumentException` for an odd number of segments, a trailing separator, a blank name or a pair with no pattern,
  and the constructor refuses a name or a pattern that the native filter string cannot carry. The record keeps a copy of
  its patterns and is no longer positional.
- **F7**, should-fix. The in-house callers need four decisions. (a) A registered view that is a window. Fixed in
  `c2a2f2dcb`: the locator refuses it with a message that names the view model and the rule that a view is content.
  (b) A native owner for one dialog. Fixed in `e91548631`: `DialogOptions.OwnerHandle` reaches `ModalOptions.OwnerHandle`
  of the WPF modal, and the handle of the service applies when the call names none. Avalonia has no such owner and
  ignores it, as the documentation says. (c) A call site that cannot await. Fixed in `28261cae4`: the WPF
  `DialogService.ShowDialog` blocks through `ModalPresenter.Show`, shows a window only, and throws for the overlay; the
  documentation prefers `ShowDialogAsync`. (d) `Close` of a dialog that the service did not show. Not changed: it keeps
  returning `false`, which `c2a2f2dcb` documents on `Activate` and `Close`, and the callers migrate to the service.
- **F8**, nit. The dialog tests only clicked buttons, the real owner resolver stood in none, and the modal key suite
  lacked three cases. Fixed in `22d9ca0a4`: a shared suite presses Enter and Escape at the dialog in an overlay and
  in a window (WPF through the input manager, which reaches the buttons of a window), including `OnAccepting`, the
  veto, a validation error and a busy view model; the modal key suite adds Enter with a command, a command that
  cannot execute and a routed command; and the service tests use the real `DialogOwnerResolver` over an internal
  supplier of windows. Not changed: a test that lets the resolver search the windows of an application, because the
  test processes have no `Application` and one cannot be shut down and created again in a process.
- **S1**, suggestion. A default `DialogOptions` for the whole service. Done in `6066727f0`: `DialogServiceOptions.Dialog`
  is what a call that passes no options uses, and the options of a call replace it whole, because a record cannot tell
  a value left alone from one that equals the default.
- **S2**, suggestion. `CloseAll(owner)` for the teardown of a session. Done in `e9d3cbb6b`: it ends the dialogs of
  the owner, the dialogs that those opened and the tool windows of the owner, asks no veto, and the base cancels the busy
  work of each.
- **S3**, suggestion. The text of an editable combo box does not reach the view model when Enter accepts a WPF dialog,
  and a page of the dialogs is missing from the samples. Filed in `973373c18` as DIALOGS-1 and DIALOGS-2 in `BACKLOG.md`.

## 2026-11-27: fb4504c09..08240ae2a and e8e8b4d42..3d1a84136

The last records end at the verification of preview.79 (`fb4504c09`) and at the dialog review, whose fixes end at
`e8e8b4d42`. The record `08240ae2a..1e5fefdab` excludes `08240ae2a`, so the find widget batches of preview.80 and
preview.81 (`fb4504c09..08240ae2a`, 16 commits, `08240ae2a` included) had no review, and neither had the Toolkit batch
after the dialog fixes (`e8e8b4d42..3d1a84136`, 13 commits: the staged publish and `ExclusiveFileLock`, the window
placement and `WindowCloseGate`, the quick-pick row list, hover and recent store, `TypeNameSuffixes`,
`ImmediateProgress`, `KeyedTurnGate` and `CrossProcessGate`, `ShellRecycleBin`, `ArchiveExtractor`, KEYS-39 and the
NativeIcons writer). Read the full diff of each range, with parallel readers for the find widget and for the
windowing, quick-pick and localization packages, and checked each claim against the code before acting on it.

- **F1**, blocker. `ExclusiveFileLock` excluded nobody on Linux and macOS: .NET takes a shared advisory lock for every
  share mode but `None`, and shared locks do not exclude each other. Fixed in `411839c4e`: the lock opens without
  sharing outside Windows, the contender there reads no holder information, which the remarks and the guide say, and a
  test pins that a refused contender leaves the file to its holder. Not verified locally: this machine has no Linux;
  the Linux and macOS jobs run the test.
- **F2**, blocker. The NativeIcons writer moved or dropped the data behind the sections of an executable, such as the
  payload of an installer or a self-extractor, when it moved or grew the resource section. Fixed in `7976af03e`: any
  nonzero byte behind the last section that is no COFF symbol table, string table or debug data is an overlay, a group
  that fits the old raw size is written in place with that raw size kept, and every other strategy refuses the
  executable with `UnrewritableExecutableException`, whose message says the data behind its sections would move. Zeros
  there are padding that the rewrite may move. A mutation that skipped the check failed the 4 payload tests.
- **F3**, should-fix. A `CrossProcessGate` turn disposed on another thread released a named mutex that thread did not
  own, which throws, and the turn was marked released anyway. Fixed in `12d9c3563` and `32bfadd78`: the turn records
  its owner thread, a dispose on another thread throws `InvalidOperationException` and keeps the turn, and a
  Windows-only test takes the abandoned turn of a holder that ended without releasing.
- **F4**, should-fix. The find bar called the host again while a step, a Find All or a replacement past the document
  still ran (C16), and the input handlers discarded the task, so a fault of the host vanished. Fixed in `7f6b79534`:
  the bar runs one host call at a time, a call that would reach the host meanwhile returns `false`, zero or at once,
  and a key, a button or a menu item hands the fault to the dispatcher. `IFindHost` and the guide say so. A test holds
  a step of the host open and checks that each member returns at once without a call; with the guard removed it fails.
- **F5**, should-fix. A shared `FindHistory`, which a host keeps for its whole run, held every bar through its
  `Changed` subscription, so each closed editor stayed alive. Fixed in `25ea8e36a` and named by the vocabulary in
  `5836f49cc`: a forwarder holds the bar weakly and leaves the event once the bar is gone. The test pumps the
  dispatcher before it collects, because a new editor queues work that holds it; with a strong reference it fails.
- **F6**, should-fix. WPF closes its windows at the end of a session without honoring a canceled close, so the WPF
  close gate let a window with unsaved work close without its question and its stop, and its `SessionEnding` handler
  kept every closed window alive through the application. Fixed in `6b44fb2e5`: the adapter decides on
  `Application.SessionEnding`, letting the session end when nothing is unsaved and canceling it while the gate asks
  otherwise, and the window leaves the event once it is closed. The doc of `WindowCloseReason.SessionEnding` said a
  gate answers without a question, which holds only when nothing is unsaved. Tests drive the decision with a
  `CancelEventArgs`, because a test process has no `Application` to raise the event.
- **F7**, should-fix. A stream callback that threw an `IOException` with the code of an unmoved replacement, beside a
  free destination, matched the recovery of a failed replace, so its partial content was moved into place and the
  write reported as done. Fixed in `7880872b9`: the recovery applies to the publish only. The test fails without it.
- **F8**, should-fix. A type name dropped only the first listed suffix, once, so with `View`, `Window` and `ViewModel`
  listed `MainWindow` scoped as `Main` and `MainWindowViewModel` as `MainWindow`. Fixed in `4e7399efb`: a name drops a
  suffix again while another is left at its end and something of the name remains. The test that pinned the single
  drop pins the stacked one, and the options remarks, the scope docs, the guide and the readme say so.
- **F9**, should-fix. The recycle bin tests had no platform condition and failed on the Linux and macOS jobs. Fixed in
  `5da378edc`, which also pins that a file on a share, where the shell would delete it for good, is refused and kept.
- **F10**, nit. Docs that did not match the code. Fixed: the disabled controls, the `HandlesEditorKeys` members and the
  placeholder of the find bar (`e38ef0609`), the damaged entry of `ArchiveExtractor` (`aab3d8736`), the recent store
  of a quick pick, which a controller reads once (`aec601a63`), the order of `ImmediateProgress` across threads
  (`02afd0a68`), and a missing blank line in `AtomicWrite` (`88f718a62`). `FindBarLabels.PreviousTooltip` and
  `FindAllTooltip` named tooltips of buttons the bar does not have and are removed in `67f1a36d2`.
- **Not reproduced**, two suspected findings. Escape in an open Avalonia menu of the find bar was thought to reach the
  bar first; a raised Escape closes the menu and leaves the bar open in each engine, with or without a guard, so no
  code changed and `7072bfadb` pins it. The wheel over the WPF completion tooltip was thought to miss a
  `FlowDocumentScrollViewer`; the viewer scrolls the forwarded wheel itself, so `db1e23de1` pins it and the code stays.

### NativeIcons

The writer stays a managed PE rewriter on every platform, with no fallback to the resource update of Windows.

1. Overlay data: F2. Each strategy keeps the overlay at its offset or refuses the executable with the reason.
2. A smaller group: `Replace_TheIconsOfTheOldGroup_AreRemovedFromTheResources` and the options tests pin that the
   orphaned `RT_ICON` entries go and the other resources stay. The parity test checks it again on real executables.
3. PNG frames stay PNG: the writer stores the bytes of each frame as given, and the parity test asserts that the 256
   frame keeps its bytes. The TombIDE launcher grew from 39,936 to 282,112 bytes because of the icon it was given:
   `WindowsIconOperations.Prepare` keeps the 256 frame as PNG and makes bitmaps of the small frames (16: 1,128, 32:
   4,264, 48: 9,640 bytes). The growth is at most 242,176 bytes, and a 256 bitmap with the small frames would be
   285,408, so the 256 frame is a large PNG of content that deflate cannot shrink, not an expansion by the writer.
4. Parity with Windows: `c86347ab5` adds a Windows-only integration test that applies the same edit through
   `BeginUpdateResource`, `UpdateResource` and `EndUpdateResource` as an oracle on copies of real executables, compares
   the resources byte for byte in directory order, and checks that each copy loads. It compares `dotnet.exe`,
   `git-bash.exe` and `notepad.exe`; Windows refuses executables with an MUI part with `ERROR_NOT_SUPPORTED`, which
   the test skips with a note.
5. The split: `ce2735b28` moves the placement of the resource section into `ResourceSectionWriter`, a collaborator
   rather than a partial class by operation (C10), and leaves `PeImage` the reading of the image. The 504 tests
   passed before and after.

### Decisions

- A lock file on Linux and macOS gives no holder information, because an exclusive advisory lock also refuses the
  read.
- A NativeIcons write that would move an overlay is refused instead of rebasing it, because an overlay is read by
  offset and the writer cannot know who reads it.
- A dispose of a cross-process turn on another thread throws and keeps the turn, because the mutex belongs to its
  thread.
- The find bar drops a call that would reach a running host call instead of queueing it, so a repeating key does not
  replay.
- The WPF close gate cancels the end of the session while it asks; the user ends the session again, which is what
  Windows offers an application that holds work.
- Stacked type name suffixes all drop, so a view and its view model share one scope.

### Filed

`ca1feaf63` files FILES-2 (a link in the target folder of an extraction and a bound on its size), EDITOR-294 (a sample
host of the find bar), WINDOW-4 (a gate that agreed without a stop, and `IsStopped` at the end of a session),
QUICKPICK-4 (a high-contrast hover pair and the row list parity), EDITOR-295 (one scope route and one step check),
WINDOW-5 (the threads of the gate options and the delays of its tests), LOC-2 (one meaning of a missing suffix list)
and FILES-3 (the recycle bin tests and the bin of the user). Not filed: the line widths of KEYS-39, which match the
rest of the backlog, and the guard rows that landed a commit after their types, which the tree holds.

### Runs

`dotnet build .\Nickelony.slnx` ends with 0 errors. Passed, with skips in parentheses: AtomicFiles 124 (16), FileOperations
369, AsyncCoordination 259, NativeIcons 510 (5), Windowing 66, Windowing.Wpf 20, Windowing.Avalonia 14, Localization 146,
Localization.Wpf 6, Localization.Avalonia 6, QuickPick 353, CodeKit.Editor 1,849, Editor.Wpf 1,429, Editor.Avalonia 1,418,
LanguageFeatures.Wpf 1,142 and the Repository guards 293. Formatting was not run, as AGENTS.md asks.
