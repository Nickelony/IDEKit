# Review findings

The review findings of the changes made for TombIDE, and what became of each: fixed in a commit, or not
changed, with the reason. A section covers one review, named by its date and the range of commits it read.

## 2026-11-22: da20a7865..aca498c88

- **F1**, blocker. The format check of the find bar, change review, file operation and document file operation
  texts formatted every text with the largest argument count of its record, so a translation that named `{1}`
  for a text with one argument was accepted and threw a `FormatException` where the text is shown. Fixed in
  `951187943`: `CompositeFormatValidation.Require` checks each text against the argument count of its own
  call, and the tests refuse a wrong index at assignment and show that `FileNamePolicy.Validate` reports the
  issue.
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
  tests failed with that change.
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
  six texts of three records, and a function beside each format would double their members. Filed as LOC-1 in
  `BACKLOG.md` in `f0f3c904e`.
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
  need an Avalonia twin of `FocusTargetOf`.
- **Flaky tests.** Two tests failed once in a full solution run and passed alone, in a loop and in a rerun, so the
  race of neither is found. The refreshed code-action menu tests are filed as TEST-1 in `BACKLOG.md` in
  `f0f3c904e`, with the suspected cause, and the restart test of a canceled request in `Nickelony.Lsp.Provider.Tests`
  as TEST-2.
