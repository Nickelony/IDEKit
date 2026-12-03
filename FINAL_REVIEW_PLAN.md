# Final review before 1.0

This page runs one full review and bug hunt of the repository before release. The bar is 8.5 out of 10 for every
region and every category on the anchors of [`REVIEWING.md`](REVIEWING.md). A region below 8.5 gets fix lanes and
a second look at that region before the release.

## Order

1. **Round 1, names and placement.** The structure, names and public surface reviewers run first. Their accepted
   renames and moves land before round 2, because a regional finding written before a rename cites names that the rename
   replaces.
2. **Check of round 1.** A script greps the tree for every old name, and one Opus reviewer reads the rename and move
   diffs for half-done renames, collisions and merge losses.
3. **Round 2, regions.** The regional reviewers and the bug hunts of the table below run in parallel.
4. **Verification.** Each Medium or higher finding is confirmed in the code before it enters a fix lane. A finding
   that a bug hunt reproduced counts as confirmed: the probe is the evidence.
5. **Fix lanes.** One Sonnet lane per region or per group of findings, each in its own worktree.
6. **Spot-checks by risk.** An Opus check of the fix diffs per family. A Fable re-probe of every fix that touches
   concurrency, files or data, and of every region that had a High finding. Simple fixes get no separate check.
7. **Sample drive.** A Sonnet drive of every sample through UI Automation, then the owner's checks that need real
   input.
8. **Phase gate.** The full build and every test, then the scores against the bar.

## Regions and models

Fable runs the bug hunts of the stateful regions: it reproduces each defect with a probe. Opus reviews the other
regions. Sonnet sweeps a large region for candidates, and Opus verifies them.

| Id | Round | Scope | Model |
| --- | --- | --- | --- |
| S | 1 | Structure across the families: layering, project references, file placement, namespaces, directories | Opus |
| N | 1 | Names across the families: one word per concept, the engine halves, the vocabulary guard and `CONVENTIONS.md` | Opus |
| P-CK | 1 | Public surface of the CodeKit packages | Opus |
| P-LSP | 1 | Public surface of the Lsp packages | Opus |
| P-TK | 1 | Public surface of the Toolkit packages | Opus |
| F1 | 2 | Lsp client and protocol: connection lifecycle, requests and cancellation, partial results, registration, teardown | Fable |
| F2 | 2 | Lsp provider features: document synchronization, the composite provider and its routing, renames, watching | Fable |
| F2b | 2 | Lsp provider internals: lifecycle coordinator and restart budget, request pipeline, diagnostics pull, semantic tokens, Lua and Roslyn profiles | Fable |
| F3 | 2 | Document store: open, save, reload, rename, the replacing rename, directory operations, stamps and conflicts | Fable |
| F3b | 2 | Document views: coordinator and its collaborators, layout, history, workspace edits, synchronizer, autosave, drafts, review | Fable |
| F4 | 2 | Files: file watching, enumeration, file operations, tree list files, atomic files, text files, workspace state, local paths | Fable |
| O1 | 2 | Text model and editor logic, `Toolkit.FindPattern`, `Toolkit.TextDiff` | Opus |
| O2 | 2 | Editor bindings, with the diff and merge panels, folding, brackets, guides and character marks | Opus with Sonnet sweepers |
| O3 | 2 | Language feature contracts and controllers: completion, code lenses, inlay hints and the rest | Opus |
| O3b | 2 | Language feature bindings and generators (`shared/Editor.LanguageFeatures/`) | Opus with Sonnet sweepers |
| O4 | 2 | Markdown, TextMate, themes, theming, localization | Opus |
| O5 | 2 | Key bindings, commands and their surfaces, the MCP bridge, quick pick | Opus |
| O6 | 2 | Toolkit controls with accessibility: tree list, drag and drop, color picker, message box, windowing, panels, native icons | Opus |
| O7 | 2 | Toolkit services: undo, async coordination, operations, settings, subprocess, tasks, file search, fuzzy matching, single instance, user pipes, file association | Opus |
| O8 | 2 | Docking adapters, document view engine packages, samples, benchmarks, CI and the repository guards, with a sweep of tests that judge time | Opus |
| D | 7 | Sample drive through UI Automation, every section of `samples/README.md` in every sample head | Sonnet |

A region that a reviewer cannot read in full in one pass is split before it runs, and the report names what it did
not read. A gap in coverage is a finding of the review, not a pass.

## What every reviewer receives

- `REVIEWING.md`, `AGENTS.md`, `CONVENTIONS.md` and `docs/ArchitectureGuide.md`, read first.
- The region, the role (regional reviewer, bug hunt, structure, names or public surface) and the commit.
- The categories of `REVIEWING.md`, each with a verdict and a score, and a score for the region, judged against the
  best of its kind rather than by counting findings.
- A market comparison: each area against the products and libraries that lead it (Visual Studio Code, Rider and
  Visual Studio for the editor and language features, and the established library of each Toolkit area), rated
  below standard, standard or better.
- Per finding: severity, category, rule id or defect, file and line, how it was checked, and the fix. A structural
  finding also states its churn and passes the objectivity test of `REVIEWING.md`.
- A bug hunt reproduces each Medium or higher defect with a probe and says what it ran and what it saw.
- The report as text, in the form of `REVIEWING.md`, with suggestions ready for `BACKLOG.md`.

## Rules that keep the run safe

- Every agent that builds or tests works in its own worktree and builds against its own copy of the Stanza checkout.
  Create the worktree with `git -c core.longpaths=true worktree add`, because some test paths pass the Windows path
  limit under a long scratch folder.
- Never use `git stash`: the stash list is shared by every worktree of the repository, so one lane can pop another's
  changes, or the owner's saved work.
- Never build or test in the main checkout while a lane merges or a gate runs there, and merge nothing while a gate
  runs.
- After each merge, compare the commit subjects of the lane with the merged log and apply any commit the merge left
  out. Check that no cherry-pick sequence is left open (`.git/sequencer`).
- Run a full gate after each merge or small batch of merges, and record each failure as caused by the merge, a known
  flake, or new.
- While the owner is away, decide each open call with evidence, record it with the rejected alternative, and keep
  going; never wait on a question. Start every piece of work that does not depend on an answer before asking one.
- While the owner is at the machine, a sample drive uses UI Automation only and sends no real input. Checks that
  need real input go to the owner as a list with steps.
- Number a new `CONVENTIONS.md` rule when the lane starts, so parallel lanes never take the same number.
- A lane never runs `format.ps1`. The owner's format pass, or a scoped `stanza-format --since <commit>` run the owner
  allows, comes after the fix lanes and before the documentation pass.

## Output

- One folder of reports, one file per reviewer, and a decisions file per round that records each call and why.
- A list of open findings: each valid finding left open, with the report it came from and the reason.
- A table of every region's scores before and after the fixes, against the 8.5 bar.
- New backlog entries in the release group they belong to, and nothing about completed work.

## Expected size

About 21 reviewers (5 in round 1 and 16 in round 2), one verifier per round, one fix lane per region or group, the
spot-checks and re-probes by risk, and one drive. A run of this shape used about a quarter of a weekly allowance,
with Fable at about a tenth.
