# Overhaul plan: three families, the package split and the command API

Temporary handoff file at the repository root, written on the owner's request on 2026-10-31. It is not
committed, and the owner deletes it when every box is ticked. Nothing in it may leak into code, comments,
guides, READMEs or BACKLOG.md: no phase number, no item number, no decision id, no "plan" wording.

## 1. Purpose

Most of what ships carries the `IDEKit` name, and that name misdescribes much of it: file watching and process
running have nothing to do with an IDE, and a language-server host appears to pull in a whole IDE. Nothing is
published yet, so this is the last time these changes are free. Before 1.0 this plan does four things:

1. Moves every package into one of three families: `Nickelony.CodeKit`, `Nickelony.Lsp` or
   `Nickelony.Toolkit`.
2. Splits `IDEKit.Core` by job, and takes the LSP message types out of the client, so a later server library
   can use them.
3. Renames every package that fails the naming test of O2.
4. Adds a command API, so keys, menus, the palette, scripts and AI agents run the same commands. The first
   target is a Tomb Editor that an AI agent can use completely.

Section 9 lists what stays out, because it is additive and ships in a minor release.

## 2. How to use this plan

This plan sets direction. It does not script each edit.

- **Binding:** section 4 (families, package names, reference rules), the decisions of section 5 and the
  command rules of section 6. An agent does not rename or re-split on taste, because the owner chose these and
  1.0 freezes them.
- **Open:** how an item is built, helper names, the files inside a package, and each API detail below the
  command rules. The shape in section 6 is a direction, not a contract.
- **Challenge:** when a build, a test or a measurement contradicts this plan, stop that item, write a
  `Status <date>:` line with the evidence and a proposal, and let the owner decide. Trust a build over this
  text: section 3 records three claims that a real build corrected.

Standing rules:

- `AGENTS.md` is binding. Never run `format.ps1`, `dotnet format` or CSharpier, and say in each report that
  formatting was not run.
- Never run `git checkout`, `git restore`, `git stash`, `git reset` on the working tree, `git clean` or
  `git push`, and never use `sed -i` on the tree. Move files with `git mv`.
- For this plan the owner allows edits to `AGENTS.md` and `.editorconfig`, only to keep them correct, in the
  change that makes them wrong. `format.ps1` stays untouched.
- A public change updates `PublicAPI.Unshipped.txt` and each doc it makes wrong in the same commit. Delete
  rather than obsolete.
- An item that adds a package or changes a reference updates, in the same commit, the rows of
  `ProjectReferenceGuardTests`, the package lists of `Directory.Build.targets`, the README dependency diagram
  and the import map of `docs/ConsumerIntegration.md`, because the guards read them, so each commit passes the
  gate. A new package also gets a test project, a README and baselines.
- Commit per checkbox: finish, verify, tick, commit. Keep failures that were already there apart from new
  ones, and end each commit message with the attribution line the session gives.
- Sonnet does the work, never Haiku. Reviews run on Sonnet at xhigh, except the API review, which runs on Opus
  because 1.0 freezes what it reads.
- Create a worktree from `develop` outside the repository, because the documentation guard reads anything
  under the root.
- The gate is `dotnet build`, `dotnet test` and the guards (`--filter TestCategory=Repository`), on
  `Nickelony.IDEKit.slnx` until item 5.1 and on `Nickelony.slnx` after it.
- tomb-gate4 is updated once, by item 8.3 of `FOLLOWUP_PLAN_4.md`. Each breaking item adds to
  `temp/overhaul/renames.tsv` and `temp/overhaul/behavior.md`.
- The machine has no Python, so use PowerShell or a file-based C# app. The Edit tool keeps CRLF and the Write
  tool writes LF.

## 3. Starting point and what is proven

`develop` is at `0f729b1d` with nothing pushed, and none of the 39 items of `FOLLOWUP_PLAN_4.md` is ticked.
The solution holds 31 library projects and 35 test projects. `Nickelony.IDEKit` appears about 14,500 times in
about 1,620 files, and `Nickelony.LanguageServer` about 3,600 times in about 700 files.

On 2026-10-31 the proposed graph was compiled from the real sources, by linking them into throwaway projects
outside the tree. 21 of the 37 target packages built with no errors on `net8.0`, and again on `net10.0` with
C# 14, with the three fixes below in scratch copies, and with `InternalsVisibleTo` standing in for the types
that go public. The other 16 are the new packages and the WPF and Avalonia adapters, which this did not cover,
and names were left as they are today, so the rename is unproven too. Item 0.4 covers both, and it starts from
those projects, kept in `temp/overhaul/graph/`.

That build corrected three claims that source scans had made:

- `Protocol` uses `ILogger`, through a `global using` a text search cannot see, so `Lsp.Protocol` references
  `Microsoft.Extensions.Logging.Abstractions` and needs those usings of its own.
- `DispatcherDebouncer` calls `NumericValidation.NonNegative`. That one call becomes a base-library check, so
  `AsyncCoordination` needs nothing from `CodeKit`.
- `QuickPickDispatcher` stands in for `IUiDispatcher` through an alias. It is internal, so it implements the
  interface with no public change.

Adding a `net10.0` target later needs C# 13 or later, because `RegexHighlightingRuleSet` reaches a
base-library API that uses ref struct interfaces.

## 4. Target design

A family answers one question, so a reader can place a package without reading it:

| Family | A package belongs here when |
| --- | --- |
| `Nickelony.CodeKit` | it only means something next to a code editor |
| `Nickelony.Lsp` | it speaks the Language Server Protocol |
| `Nickelony.Toolkit` | it is useful to an application with no code editor, such as a 3D map editor |

The tables give the main references inside this repository. A package also takes the `Toolkit` leaves it uses,
and `ProjectReferenceGuardTests` holds the exact table. That is 37 packages against 31 today.

| `Toolkit` package | Comes from | References |
| --- | --- | --- |
| `Nickelony.Toolkit.LocalPaths` | `Core.Paths`, `shared/Infrastructure` | none |
| `Nickelony.Toolkit.AsyncCoordination` | `Core.Threading`, `Core.Requests`, `shared/Primitives` | none |
| `Nickelony.Toolkit.FuzzyMatching` | `Matching` | none |
| `Nickelony.Toolkit.Subprocess` | `IDEKit.Processes` | none |
| `Nickelony.Toolkit.FileWatching` | `IDEKit.FileWatching` | `LocalPaths` |
| `Nickelony.Toolkit.Commands` | new | `AsyncCoordination` |
| `Nickelony.Toolkit.Commands.Mcp` | new | `Commands` |
| `Nickelony.Toolkit.KeyBindings`, `.Wpf`, `.Avalonia` | `KeyBindings*` | none at the root |
| `Nickelony.Toolkit.QuickPick`, `.Wpf`, `.Avalonia` | `QuickPick*` | `FuzzyMatching`, `AsyncCoordination` |
| `Nickelony.Toolkit.QuickPick.Files` | `IDEKit.Workspace.QuickPick` | `QuickPick`, `FileWatching`, `LocalPaths` |
| `Nickelony.Toolkit.QuickPick.Commands` | new, from the sample's provider | `QuickPick`, `Commands` |

| `Lsp` package | Comes from | References |
| --- | --- | --- |
| `Nickelony.Lsp.Protocol` | the `Protocol` folder of the client | none |
| `Nickelony.Lsp.Client` | `LanguageServer.Client` | `Protocol`, `Toolkit.LocalPaths` |
| `Nickelony.Lsp.Provider.Abstractions` | `LanguageServer.Provider.Abstractions` | `CodeKit.LanguageFeatures` |
| `Nickelony.Lsp.Provider` | `LanguageServer.Provider` | `Provider.Abstractions`, `Client`, `CodeKit.Text`, `Toolkit.FileWatching` |
| `Nickelony.Lsp.Lua`, `.Roslyn` | `LanguageServer.Lua`, `.Roslyn` | `Provider` |

| `CodeKit` package | Comes from | References |
| --- | --- | --- |
| `Nickelony.CodeKit.Text` | `Core.Text`, `Editing`, `Diffing`, `Identifiers`, `Diagnostics`, `Validation` | none |
| `Nickelony.CodeKit.Editor` | the rest of `Core` | `Text` |
| `Nickelony.CodeKit.Editor.Wpf`, `.Avalonia` | `IDEKit.AvalonEdit`, `IDEKit.AvaloniaEdit` | `Editor`, the engine |
| `Nickelony.CodeKit.LanguageFeatures` | `IDEKit.LanguageFeatures` | `Text` |
| `Nickelony.CodeKit.LanguageFeatures.Controllers` | `IDEKit.LanguageFeatures.Controllers` | `Editor`, `LanguageFeatures`, `Toolkit.QuickPick` |
| `Nickelony.CodeKit.LanguageFeatures.Wpf`, `.Avalonia` | `IDEKit.<Engine>.LanguageFeatures` | `Controllers`, the base binding |
| `Nickelony.CodeKit.Markdown`, `.Wpf`, `.Avalonia` | `IDEKit.Markdown`, `IDEKit.<Engine>.Markdown` | `Editor`, Markdig |
| `Nickelony.CodeKit.TextMate`, `.Wpf`, `.Avalonia` | `IDEKit.TextMate`, `IDEKit.<Engine>.TextMate` | `Editor`, TextMateSharp in the adapters |
| `Nickelony.CodeKit.Documents` | `IDEKit.Workspace` | `Text`, `Toolkit.LocalPaths`, `Toolkit.AsyncCoordination` |
| `Nickelony.CodeKit.Documents.Views` | `IDEKit.Workspace.Views` | `Documents`, `LanguageFeatures` |

Reference rules, which the guards enforce:

- A `Toolkit` package references no `CodeKit` or `Lsp` package.
- A `CodeKit` package references no `Lsp` package.
- `Lsp.Protocol` and `Lsp.Client` reference no `CodeKit` package, so a host can take the LSP client alone.
- `Toolkit.Commands` and `Toolkit.KeyBindings` do not reference each other.
- No family has a meta-package at 1.0, because a host references the top package of a feature and NuGet
  brings the rest: `LanguageFeatures.Wpf` alone brings the editor stack. A meta-package is additive, so one
  can ship later if hosts ask.

Layout:

- Source sits in `src/CodeKit/`, `src/Lsp/` and `src/Toolkit/`. Engine bindings sit in `src/CodeKit/Wpf/` and
  `src/CodeKit/Avalonia/`.
- A `Toolkit` group of several packages has its own folder: `KeyBindings/`, `QuickPick/` and `Commands/`.
  Single-package leaves sit directly under `src/Toolkit/`.
- Solution folders mirror the disk, as they do today, and `tests/` mirrors `src/`.
- `shared/Primitives/` and `shared/Infrastructure/` go. The other `shared/` trees stay.
- `Core.Text` becomes `Nickelony.CodeKit.Text`, and the other Text-group namespaces become its slices.
  `Core.Paths` becomes `Nickelony.Toolkit.LocalPaths`. `Threading`, `Requests` and `Callbacks` become slices
  of `AsyncCoordination`. Each other `Core` namespace becomes a slice of `Nickelony.CodeKit.Editor`.

Name collisions to handle:

- `Workspace.Documents` would become `Documents.Documents`, so its types move to the root
  `Nickelony.CodeKit.Documents`.
- `using Lsp = ...Client.Protocol` (12 files) is shadowed by `Nickelony.Lsp`, so the alias goes and
  `Protocol.X` resolves through the parent namespace.
- A package nested under its contract, such as `LanguageFeatures.Wpf`, sees the parent's types without a
  `using`, so a name can rebind silently. Item 0.4 looks for these.
- `Nickelony.CodeKit.Editor.Avalonia` shadows the root `Avalonia` namespace, as
  `Nickelony.KeyBindings.Avalonia` does today, so a qualified `Avalonia.X` needs an import.

## 5. Decisions

Each decision has its reason here, so an item does not stop to ask. The owner can overturn one before its
phase starts.

Structure:

- **O1 - Three families.** Section 4 is the target.
- **O2 - The naming test.** `Nickelony` is the publisher, so the next word names a family or a specific
  product. A generic noun directly under it reads as a claim on that word, which rules out `Nickelony.Text`,
  `.Editor`, `.Primitives`, `.Processes`, `.Workspace` and a bare `.LanguageFeatures`. Inside a family the
  same word is fine, because the family gives it meaning.
- **O3 - `Core` splits along its own seams.** Text and Primitives reference nothing, and the Editor group
  references Text alone, which section 3 proves. `EscapeRunProbe`, `LineTerminators`, `TextLineEnumerator` and
  `WhitespaceScan` cross the line and become public.
- **O4 - Two named packages replace `Primitives`.** The group holds two unrelated jobs. Nobody shops for them,
  so plain exact names serve best. With a small package to reference, `shared/Primitives/`,
  `shared/Infrastructure/`, `QUICKPICKFAMILY` and the `Nickelony.Infrastructure` namespace all go.
  `Lsp.Client` and `QuickPick` stop referencing nothing in exchange. `LocalPaths` holds three files, which is
  the accepted cost of a host taking only what it uses. `NumericValidation` moves to `CodeKit.Text`.
- **O5 - `Protocol` leaves the client now.** A server needs the message types, and moving them after 1.0
  breaks every consumer of that namespace. The folder holds 115 files in one namespace and uses no other
  `Client` type. The JSON converters stay internal behind one public serializer entry point, and the build
  confirmed at least `InitializeParams`, `InitializeResponse`, `ServerCapabilities`, `WorkspaceFolder`,
  `WorkspaceConfigurationParams` and the capability registration types must go public. Item 0.4 finds the
  rest.
- **O6 - `IDEKit.JsonSchema` leaves the solution.** The code is generic, but it flattens a schema into one
  list of names with no idea where the caret is. A host that wants real schema completion runs a JSON language
  server through `Lsp`, which leaves the TRX gameflow service as its one real consumer. The source moves to
  `TombLib.Scripting.TRX`, with JSON-1. The samples lose schema completion on `settings.json` and no API
  demonstration.
- **O7 - `net8.0` stays the floor.** A floor is a minimum, not a ceiling: a `net8.0` package runs on a .NET 10
  host, and the end of .NET 8 support on 2026-11-10 is each host's concern. Avalonia, AvalonEdit, the MCP SDK
  and `System.Text.Json` all support `net8.0`, so moving up would shut out hosts on .NET 8 to save one package
  reference. Adding `net10.0` later is additive, and only dropping `net8.0` is breaking, so this floor keeps
  each option open. tomb-gate4 stays as it is, and Tomb Editor must rise from `net6.0-windows` either way.

Names:

- **O8 - `CodeKit` replaces `IDEKit`.** It does not suggest a whole IDE as a dependency, and it avoids an
  acronym that .NET naming guidelines would case as `IdeKit`.
- **O9 - `Lsp` names the protocol** that a client and a server share, so a later `Nickelony.Lsp.Server` fits.
  Types keep their names, such as `ILanguageServerClient`.
- **O10 - `Workspace` becomes `Documents`.** The package is a store of text documents, while a VS Code
  workspace is the opened folders. Types lose the prefix too, and `Workspace` stays only where it is the LSP
  term, such as `WorkspaceEdit`. A view is an open editor pane, so the view package becomes `Documents.Views`:
  each of its public types says `View`, none says `Editor`, it does not reference `CodeKit.Editor`, and
  `Documents.Editors` would sit one letter from that package. Item 6.3 defines the term.
- **O11 - The toolkit is the last segment.** `QuickPick.Wpf` already does this, a host chooses by UI
  framework, and it retires `AvalonEdit` and `AvaloniaEdit`, which differ by two letters. `<EditorEngine>` and
  the `AVALONIAEDIT` define do not change.
- **O12 - Plain names in `Toolkit`.** `FuzzyMatching` covers edit-distance measures such as Levenshtein and
  not exact or regular-expression matching. `Subprocess` is clearer than `Processes`, which can read as data
  processing, and no type has that name. `FileWatching` keeps its name, because it says what a searcher types.
- **O13 - Names around the packages.** The repository becomes `Nickelony/Toolkit`, by the owner's choice, and
  the root README and the docs site take the title "Nickelony Toolkit". That title covers every family while
  one family shares its word, so the README opens by naming every family and what each is for. The
  solution becomes `Nickelony.slnx`. The icons move to `CodeKit`, `Lsp` and `Toolkit` as placeholders until
  the owner draws new ones.

Commands:

- **O14 - The command API lands before 1.0, and 1.0 waits for its proof.** It changes the public shape of
  `KeyBindings`, and the need is close, so waiting means a 2.0 soon after 1.0. `Toolkit.Commands` alone would
  be additive, but item 8.2 is not: without it, `KeyBindings` freezes holding `CommandCatalog`,
  `CommandDescriptor`, `Title` and `Category`. No package publishes until item 13.6 passes, so nothing freezes
  before a real host has run it. A stall in Tomb Editor therefore holds 1.0, which this plan accepts.
- **O15 - `KeyBindings` takes string ids and stays independent of `Commands`.** Agents and scripts have no
  keyboard, and a host may run its own commands, so neither references the other. The delegates of
  `KeyBindingDispatcherHooks` connect them in one line of host code. `TCommandId` goes for a separate reason:
  it sits on 12 types and 69 of the package's 363 public API lines, it never replaced the string the override
  file needs, and an enum is a closed set while commands come from `CodeKit`, hosts and scripts. An enum host
  keeps its enum and converts at the boundary through an explicit table, because `ToString` would orphan saved
  bindings when a member is renamed. `FindUnknownCommands` covers the risk of a mistyped string.
- **O16 - The MCP bridge is its own package**, because `ModelContextProtocol.Core` brings
  `Microsoft.Extensions.AI.Abstractions` and needs `Microsoft.Extensions.Logging.Abstractions` 10.0.13 or
  later, while the other packages ask for 8.0.3. That cost stays on the hosts that want an agent. The
  repository's transitive pinning fails that project's restore with NU1109, so `Commands.Mcp` and each project
  that references it turn pinning off, which a test restore proved. Raising the shared pin also works, but it
  pushes logging 10 onto every host.
- **O17 - A small agent surface.** The bridge exposes `list_commands`, `describe_command` and `run_command`,
  because 329 tool definitions would fill an agent's context.

Order:

- **O18 - This plan runs before `FOLLOWUP_PLAN_4.md`.** Running that plan first would do its doc pass, guard
  work, adopter update and review against names that then change, and its last phase publishes. Stopping in
  its middle gains nothing, because the rename is table-driven. One piece goes first: a guard that reads a
  stale path finds nothing and passes, as `EngineParityGuardTests` does, and 18 guard files hold 119 path
  literals, so a rename could blind them with the gate still green.

Considered and rejected, so nobody needs to reopen these without new evidence:

- `TextPrimitives`, `Primitives` and `Foundation`: each says little about what it holds, and `Foundation` does
  not fit `KeyBindings` and `QuickPick`.
- `Workbench` and `DesktopKit`: a second brand nobody needs, and a headless LSP client depending on
  `DesktopKit.LocalPaths` repeats the complaint this plan fixes.
- `LanguageClient` and `LanguageServer` as the family: the first names one side, and `LanguageServer.Server`
  stutters.
- `CodeKit.Editing` for the editor package: `Core.Editing` becomes the `Editing` slice of `CodeKit.Text`, so
  the name would point at the wrong package.
- Dropping the `Core` split if a phase overruns: after 1.0 the same move breaks every host, and until then
  `Lsp.Provider` takes the whole editor package to reach text types.
- A `Toolkit` package from the `VirtualFileSystem` of NG_Scripter.NET: it is a read-only overlay of unsaved
  text with one consumer and compiler-specific disk reads, and `CompilationHost` already takes a plain
  dictionary, so a host needs no shared type. `IWorkspaceFileSystem` is a different thing, the store's port to
  the disk. WS-50 also reads unsaved text in place of the disk, so reopen this only if it needs this shape.
- Splitting the `FileSystem` folder out of `Documents`: the seam is clean, because it uses nothing from the
  store, but every host and package that takes it also takes the store, so a split adds a package and shrinks
  no closure. `Core` split because other packages need only its text group.
- `Matcha`, `Caret` and `Nickelony.TextEditor`: a lone playful name reads as an accident, `Caret` tells a
  stranger less, and `TextEditor` shadows the engine's type in 52 files.
- Keeping `TCommandId` with a non-generic facade: it keeps the cost and adds a surface.
- Separate versions per family: one version stays for 1.0, and splitting later breaks nothing.
- A .NET 10 floor: it gains one package reference and loses each host on .NET 8 (O7).
- Targeting `net8.0` and `net10.0` together at 1.0: a `net8.0` package already runs on .NET 10, so a second
  target doubles each build and test run for no gain to a host, and adding it later breaks nothing.
- Root packages such as `Nickelony.FileWatching` in place of the `Toolkit` family: the owner chose the family,
  it gives a reader one place to look, and `Toolkit` reads as a collection, as in `CommunityToolkit`.
- Running phase 8 before phase 7: items 8.2 and 8.3 need `CommandDescriptor`, and phases 0 to 6 finish before
  phase 7 starts, so a command surprise cannot stall the rename.
- `netstandard2.0` and `netstandard2.1`: .NET Framework is not a goal, by the owner's choice, and it does not
  implement 2.1 anyway. Avalonia has no such target either.

## 6. The command API

A command is a named operation with typed inputs and a typed answer, and every surface runs the same one.
These are not WPF or Avalonia commands. A UI command object can wrap one, but the operation lives in the
catalog.

```text
Key, menu, palette   rooms.rotateClockwise
Agent (MCP)          run_command("rooms.rotate", { "rooms": [12, 13], "quarterTurns": -1 })
Text                 rooms.rotate {"rooms":[12,13],"quarterTurns":-1}
Lua, later           rooms.rotate{ rooms = {12, 13}, quarterTurns = -1 }
```

Blender's split is the model: operators do the work, and keymaps and Python call them. Its weak spot is hidden
context: its guide says an operator call returns only whether it finished or was canceled, and a call can fail
with `poll() failed, context is incorrect`. An agent cannot work with either, so these rules bind each
command:

1. **A dialog collects the arguments and then runs the command; a command never opens a dialog.**
2. **Targets are parameters.** Selection is only the default that fills an omitted target.
3. **A command returns data**, such as the id of the room it created, not only success.
4. **Unavailable carries a reason** the caller can act on.
5. **Reads are commands too**, of kind `Query`, so an agent can see what it changed.
6. **One run is one undo step**, through a host hook.

The shape follows the vocabulary of `CONVENTIONS.md`, and phase 7 refines it:

```csharp
public sealed record RotateRoomsArguments(
    [property: Description("Quarter turns. A negative value turns clockwise.")] int QuarterTurns,
    [property: Description("Room ids. Omit to use the selected rooms.")] IReadOnlyList<int>? Rooms = null);

CommandDescriptor rotate = CommandDescriptor.Create<RotateRoomsArguments, RoomList>(
    "rooms.rotate",
    CommandKind.Action,
    (arguments, context, cancellationToken) => RotateAsync(arguments, cancellationToken));

// A preset gives a key, a menu or the palette a command with nothing left to ask.
CommandDescriptor clockwise = CommandDescriptor.Preset(
    "rooms.rotateClockwise", rotate, new RotateRoomsArguments(-1));

var runner = new CommandRunner(new CommandCatalog([rotate, clockwise]), options);
CommandRunResult result = await runner.RunAsync(request, cancellationToken);
```

- **Kinds:** `Query` reads, `Action` changes state with no person present, and `Interactive` needs a person.
  The bridge hides `Interactive` commands and presets.
- **Results:** `CommandRunResult` carries a `CommandRunOutcome` (`Completed`, `Canceled`, `Unavailable`,
  `NotFound`, `InvalidArguments`, `Failed`), a JSON value, any failure, and attachments, so a viewport capture
  can return an image.
- **Arguments:** JSON is the text format, because MCP requires it, Lua tables map onto it, and it logs as
  text. The parameter schema is generated from the record, so it cannot drift from the code. A target an agent
  may omit needs a default in the record, or the schema marks it required.
- **Threading:** with a dispatcher set, a handler runs on that thread, so a bridge can call from any thread.
  The runner does not queue.
- **Failures:** a handler that throws gives `Failed`, and it never reaches the key path, because `Run` starts
  the command and returns.
- **History:** a `Ran` event carries the request and the result, and a request prints to the text form and
  parses back. That is the log panel, the macro recorder and the agent's audit trail, from one event.
- **Presets:** keys, menus and the palette cannot ask for an argument, so they run commands that need none.
  This keeps arguments out of key bindings, so the override format does not change.
- **Later growth:** the sealed catalog is immutable, and a dynamic source, such as Lua scripts that register
  commands, implements `ICommandCatalog`.

What changes in `KeyBindings`:

- `TCommandId` goes from each type, and `SerializedId` and the generic id collapse into one string
  `CommandId`.
- `CommandCatalog<T>`, `CommandDescriptor<T>` and `CommandRemappingPolicy` become `KeyBindingCatalog`,
  `KeyBindingDescriptor` and `KeyBindingRemappingPolicy`, so `Commands` owns the word.
- `Title` and `Category` move to `CommandDescriptor`. A shortcut editor joins the catalogs by id.
- `KeyBindingCatalog.FindUnknownCommands(knownIds)` returns each bound id with no match, for a startup check
  or a test.
- The persisted format stays: the JSON field is still `id`, so saved bindings stay valid.
- Contexts stay, because a context decides which command a chord means, while availability decides whether it
  can run now.

## 7. Phases

### Phase 0 - Pre-flight and proof

- [x] **0.1 Baseline.** Record the gate in `temp/overhaul/baseline.md`. Done when the file exists.
- [x] **0.2 Guards that cannot go blind.** Make the shared path helpers, such as
      `RepositoryModel.SourcePathsUnder`, fail on a root that holds nothing, and add the found-at-least-one
      floors of item 5.4 of `FOLLOWUP_PLAN_4.md`. Done when each guard that holds a path literal fails on a
      planted rename of its root.
- [x] **0.3 Rename table and tool.** Write `temp/overhaul/renames.tsv` and a file-based C# app that applies it
      to tracked text files, longest match first, keeping line endings and BOM state, and moving paths with
      `git mv`. It also rewrites `https://github.com/Nickelony/LanguageServer` to the `Nickelony/Toolkit` URL
      with the path after it, so the URLs change once. The table needs rows of its own for about 480 `IDEKit`
      uses with no `Nickelony.` prefix, such as `IDEKit.Core` in the guard table. Done when a dry run writes
      nothing.
- [x] **0.4 Trial.** Starting from `temp/overhaul/graph/`, repeat the split with the editor bindings and
      adapters included, list the internal types that must go public, run the rename tool in a throwaway
      worktree, and build. Record each surprise in `temp/overhaul/trial.md`. Stop and report if a group is not
      closed. Done when the file exists and the worktree is removed.
      Status 2026-11-01: the file exists and no group failed. The worktree `C:\lsr` and branch `tmp-rename-trial` remain, because
      the session's safety check refused the removal, so the owner removes them.

### Phase 1 - The floor

- [x] **1.1 Stay on `net8.0`, proven on .NET 10.** Set `CheckEolTargetFramework` to `false` in
      `Directory.Build.props`, as Stanza does, so the build stays clean once the SDK marks .NET 8 out of
      support. `docs/ArchitectureGuide.md` promises that an application on a later .NET consumes the packages
      unchanged, so run the test suite once on the .NET 10 runtime, for example with
      `DOTNET_ROLL_FORWARD=LatestMajor`. Done when it passes there, or each difference is listed apart.

### Phase 2 - The `Toolkit` leaves

- [x] **2.1 `Toolkit.LocalPaths`.** Move `Core.Paths` and `LocalPathRules`, point the client and
      `FileWatching` at it, and reword its docs and messages, which speak of documents and workspaces. Done
      when `shared/Infrastructure/` is gone and `FileWatching` references no `Core`.
- [x] **2.2 `Toolkit.AsyncCoordination`.** Move `Core.Threading`, `Core.Requests` and `shared/Primitives/`
      into it, with `NumericValidation` going to `Core` until 3.1, and the debouncer using a base-library
      check. `Core` and `QuickPick` both compile `shared/Primitives/`, so this one commit also points
      `QuickPick` at the package, has `QuickPickDispatcher` implement `IUiDispatcher`, and deletes
      `QUICKPICKFAMILY`. Rewrite the "One home for a rule" section of `docs/ArchitectureGuide.md` and the
      matching text of `AGENTS.md`. Done when the moved tests pass in their new project and no file names the
      define.
- [x] **2.3 `IDEKit.JsonSchema` leaves.** Delete the package, its tests, `shared/Samples/Json/`, the sample
      wiring, the guard rows, the doc mentions and the BACKLOG section. Record the last commit that holds the
      source in `temp/overhaul/behavior.md`, with JSON-1. Done when the samples open `settings.json` as plain
      JSON.

### Phase 3 - Split `Core`

- [x] **3.1 `CodeKit.Text`.** Move the Text group and `NumericValidation`, make the types of O3 public with
      direct tests, and have `Core` reference it. Done when it builds.
- [x] **3.2 Type moves.** Move `OpenEditorDescriptor` and `LineColumnQuery` to `QuickPick`, and rename the
      first `OpenTabDescriptor`, because it describes one open tab and `QuickPick.Files` must read with no
      editor word. Apply the other moves of `FOLLOWUP_PLAN_4.md` D10 here. Done when `Workspace.QuickPick`
      references no `Core`.
      Status 2026-11-01: `LineTerminatorPlanner` stays in `Text.Editing`, against D10. It returns `TextIncrementalEdit` from
      `Editing`, which names root types, so moving it to the root fails `NoCycleBetweenNamespacesOfOnePackage`.
- [x] **3.3 Narrow the references.** Drop `Core` from `LanguageFeatures`, `Workspace`, `Workspace.Views` and
      the language-server packages. Done when the guard table says so.
- [x] **3.4 Split the tests**, including `EnumValueStabilityTests`, and give each new test project its
      `InternalsVisibleTo`. Done when the totals match the baseline plus any new tests.

### Phase 4 - `Lsp.Protocol`

- [x] **4.1 Split.** Move the `Protocol` folder to `Nickelony.Lsp.Protocol` with its logging reference and
      global usings, add the serializer entry point of O5, and make the crossing types public. Done when
      `Client` and `Provider` build over it and the converters stay internal.
- [ ] **4.2 [owner] Off-machine checkpoint.** `develop` holds commits that exist only on this machine, and
      item 5.1 rewrites most tracked files. Create a bundle with `git bundle create <path outside the
      repository> --all`, and copy it off the machine with both plan files and `temp/overhaul/`, which it does
      not hold. Done before item 5.1 starts.
      Status 2026-11-01: the owner wrote that the checkpoint is pushed and safe, so item 5.1 starts. The pushed branch
      `temp/pre-overhaul-checkpoint` holds the tree in one commit. The plan files and `temp/overhaul/` are not in git.

### Phase 5 - The bulk rename

- [x] **5.1 Packages, namespaces, folders and build.** Run the tool, handle the collisions of section 4, build
      the layout, recompute the relative paths the `Toolkit` groups change, and update the solution,
      `Directory.Build.props`, `Directory.Build.targets`, the workflow, `.vscode/settings.json`, the DocFX
      files, the `.editorconfig` globs, the icons and the guards, with the reference rules of section 4. Done
      when the gate passes on `Nickelony.slnx`.
- [x] **5.2 Pages.** Rewrite the tier section of `docs/ArchitectureGuide.md` around the families, and update
      `AGENTS.md` (keeping the sentences `DocumentationReportTests` matches), the root README, each package
      README, `docs/index.md`, `docs/ConsumerIntegration.md`, `CONVENTIONS.md`, `REVIEWING.md`, the BACKLOG
      headings and the guide names. With no meta-package, the guarded import map of `ConsumerIntegration.md`
      tells a host what to take, so it gains a row for each common host: an editor with language features, an
      LSP client alone, a palette with no code editor, and a document store. Done when the guards pass and a
      search of the tracked files for `IDEKit` finds nothing.
- [x] **5.3 Pack and measure.** Run `dotnet pack` and read the ids, icons and exact-range dependencies of a
      sample from each family. In `temp/overhaul/metrics.md`, compare the package closure of each host of
      item 5.2, the public API lines per package and the package count with `0f729b1d`. Done when the ids
      match section 4 and the file exists.

### Phase 6 - `Documents` naming

- [x] **6.1 Types.** Apply O10 to `Documents` and `Documents.Views`. Done when a public type there starts
      with `Workspace` only where it names the LSP term.
- [x] **6.2 `QuickPick.Files`.** Rename its public types and say "root folders". Done when its README has no
      editor word and a test runs it with no `CodeKit` assembly loaded.
- [x] **6.3 Guides.** Rename the workspace guides, and rewrite them to define a document store and an editor
      view first. Done when the guards pass.

### Phase 7 - `Toolkit.Commands`

- [x] **7.1 Schema.** Generate a record's parameter schema with `JsonSchemaExporter`. On `net8.0` it needs the
      `System.Text.Json` package, at 10.0.13 or later so it agrees with the MCP SDK, as a dependency of
      `Toolkit.Commands`. `temp/overhaul/commands-proof/` shows it working with `Description` attributes, and
      strict number handling stops `JsonSerializerDefaults.Web` from widening integers to strings. Done when
      `temp/overhaul/schema.md` records the approach and what the dependency does to the package graph.
- [x] **7.2 Contract and runner.** Add the package. Done when a test pins each `CommandRunOutcome`, the
      dispatcher path from a background thread, the undo scope on success and failure, and a throwing handler
      on the key path.
- [x] **7.3 Text form and `Ran`.** Done when a recorded run replays through its text form to the same result.
- [x] **7.4 Guide.** Write `docs/CommandsGuide.md` with the rules of section 6 as the host's contract, and add
      the vocabulary rows to `CONVENTIONS.md`. Done when the guards pass and each example compiles.

### Phase 8 - `KeyBindings`

- [x] **8.1 String ids.** Remove `TCommandId`, rebuild the hooks over `string`, and add `FindUnknownCommands`.
      Done when the persisted-format tests pass unchanged.
- [x] **8.2 Names and metadata.** Apply the renames of section 6. Done when no `KeyBindings` type starts with
      `Command`.
- [x] **8.3 Guides.** Show the connection to `Commands`, the startup check and an enum host's explicit table,
      and delete the sentence that the command types stay in this package for good. Done when the guards pass.

### Phase 9 - Palette and samples

- [x] **9.1 `Toolkit.QuickPick.Commands`.** Promote the sample's `CommandQuickPickProvider`. Take the shortcut
      text as a delegate, so it references no `KeyBindings`, and the shown title as a delegate, so a host can
      translate it and follow a language change. Done when the sample uses the package.
- [x] **9.2 Samples run on commands.** Route the sample commands through a `CommandCatalog` in each sample head.
      Done when a live drive of each sample head exercises keys, menus and the palette.
      Status 2026-11-01: the live drive passed all seven steps in each sample head; the evidence is in `temp/overhaul/drive/`.
- [x] **9.3 Query commands.** Add read-only commands for the open document, the selection and the diagnostics.
      Done when a test reads each as JSON.

### Phase 10 - The agent bridge

- [x] **10.1 Transport.** A running desktop application cannot be spawned over stdio, so something has to
      bridge. Compare a named pipe with `PipeOptions.CurrentUserOnly` and a small stdio relay against loopback
      HTTP with a token, as AGENT-3 proposes. The default is the pipe, because the system's per-user check
      replaces the token and an agent's configuration stays static. Done when a stock MCP client lists tools
      through it.
- [x] **10.2 `Toolkit.Commands.Mcp`.** Implement the tools of O17, with the pinning change of O16.
      `StreamServerTransport` compiles over the pipe in `temp/overhaul/commands-proof/`. A guard allows that
      pinning change only in `Commands.Mcp` and the projects that reference it, so it cannot spread. Done when
      a client test lists, describes and runs a command, reads each outcome, and is refused an `Interactive`
      command.
- [x] **10.3 Live drive.** Connect an MCP-capable agent CLI to a sample and have it edit a document through
      commands. Done when the drive is recorded, with each API gap filed as an item.

### Phase 11 - API review

- [x] **11.1 Review.** One Opus reviewer reads the public surface of `Commands`, `Commands.Mcp`, `KeyBindings`
      and `QuickPick.Commands` against sections 5 and 6 and what phases 9 and 10 found. Done when no finding
      of Medium or above is open.

### Phase 12 - Hand-off

This runs straight after phase 11, so `FOLLOWUP_PLAN_4.md` resumes on settled names.

- [x] **12.1 BACKLOG.** Delete KEYS-7 and KEYS-21, rewrite AGENT-3 as the `CodeKit` command set over the
      bridge, fix the mention in INTEL-34, and add an entry for each item of section 9. Done when the guards
      pass.
- [x] **12.2 Adopter table.** Finish `temp/overhaul/renames.tsv` and `temp/overhaul/behavior.md`, including
      the `CommandCatalog<UICommand>` uses in `TombIDE.ScriptingStudio` and the JSON Schema source. Done when
      a grep of tomb-gate4 finds no old name missing from the table.
- [x] **12.3 Rebase the next plan.** Apply section 8 to `FOLLOWUP_PLAN_4.md`. Done when a search of it finds
      no old name outside a "was" column.
- [x] **12.4 Follow-up review.** Two Sonnet xhigh reviewers read this plan's diff, one for behavior and one
      for structure and docs. Done when no finding of Medium or above is open.
- [ ] **12.5 [owner] Format pass**, then the gate once more.

### Phase 13 - Tomb Editor proof

This runs in `C:\Users\Nicke\source\repos\Tomb-Editor` on `Nickelony/NEW-WPF`, because `TombEditor/Command.cs`
is live there, and only on the owner's go. It runs alongside phases 2 to 7 of `FOLLOWUP_PLAN_4.md`, and an API
gap it finds lands as a small library item. Publication waits for item 13.6, as O14 says. That takes one
converted workflow: every other command is only wrapped, which `AddCommand` does in one place.

The size of the job: 329 commands take a `CommandArgs` that holds only `Editor`, `Window` and `KeyData`, 229
lines of `Command.cs` read selection state, and 55 of the 157 public `EditorActions` methods take a window.
The parameters often exist one level down: `RotateRoomsClockwise` is `TransformRooms` with a fixed
`QuadrantRotation`. An in-process server avoids a headless refactor, because `Editor` is a static singleton on
WPF threading, and the agent drives the real editor while the owner watches.

- [x] **13.1 Raise the target.** The main projects target `net6.0-windows`, which cannot reference `net8.0`
      packages. Move them to `net8.0-windows` or later, as the owner chooses, reviewing
      `System.Drawing.Common` 6.0.0. Done when the suite builds and its tests pass.
- [x] **13.2 Wrap everything.** Register each `AddCommand` as a descriptor with its existing name as the id,
      so saved `UI_Hotkeys` stay valid, and route `ExecuteHotkey` and the 14 files that call `GetCommand`
      through the runner. A command starts as `Interactive`. Done when Tomb Editor behaves as before.
- [x] **13.3 Open the bridge**, opt-in and local only. Done when an agent lists commands and runs a
      parameterless `Action`.
- [x] **13.4 Upgrade one workflow** to the rules of section 6, with the old names as presets: open a level,
      add a room, shape it, apply a texture, add a light, place an object, save. Done when each runs with
      explicit arguments and no window, as one undo step.
- [x] **13.5 Let the agent see.** Add `Query` commands for rooms, sectors and objects, and a viewport capture.
      Done when an agent reads back what it built.
- [x] **13.6 Acceptance.** An agent performs the workflow from an empty level using only the tools of O17, and
      the result opens, compiles and undoes step by step. Done when the run is recorded and each gap is fixed,
      or filed if its fix is additive.

The other command groups follow after 1.0 at the owner's pace, and each conversion changes one command and
breaks nothing.

### Phase 14 - Before the first push

- [ ] **14.1 [owner] Repository and icons.** Rename the GitHub repository to `Nickelony/Toolkit` and update
      the `origin` remote. Draw the `CodeKit`, `Lsp` and `Toolkit` icons, and reserve the `Nickelony.` id
      prefix on NuGet, because no published package under that account uses it yet. Done before item 8.5 of
      `FOLLOWUP_PLAN_4.md` pushes.

Size, roughly and unmeasured: phases 1 to 6 take a few working days, mostly scripted, and phases 7 to 11 take
about the same. Treat both as lower bounds until item 0.4 gives the first real measure. Phase 13 depends on
how many commands the owner converts before 1.0.

## 8. Order with `FOLLOWUP_PLAN_4.md`

1. Phases 0 to 12 here.
2. Phases 2 to 7 of that plan, on the final names, with phase 13 here running alongside.
3. Phase 8 of that plan, the close, which starts only after item 13.6 passes (O14), with phase 14 here done
   before its push.

Its work changes as follows:

- Its gate uses `Nickelony.slnx`, and its item 1.1 takes the baseline from the tree after phase 12.
- Its item 5.4 keeps only what item 0.2 here did not do.
- Its review ids and triage table cite old paths, and `temp/overhaul/renames.tsv` maps them.
- D10 and item 2.7 are done by item 3.2 here, so they drop out.
- JSON-1, its fixing item and the `JsonSchemaVocabularyPropertyDescriptor` rename leave with the package.
- D1 keeps its renames under the new names, and D4 applies to `DocumentOpenOptions`.
- D5 and D8 still apply to `KeyBindings` over string ids. KEYS-40, KEYS-43, KEYS-45 and KEYS-46 stand.
- Its item 8.1 reviews the diff after this plan.
- The allowance to edit `AGENTS.md` and `.editorconfig` covers this plan only, so that plan's rule stands.

## 9. Later work

Each item is additive, so it ships in a minor release after 1.0. Item 12.1 files these with the facts below.

- **`Toolkit.Localization`.** See section 10.
- **On-disk casing in `LocalPaths`.** `PathResolver` in NG_Scripter.NET finds a path's real casing, so a path
  written on Windows opens on a case-sensitive file system. The spelling named wins, then the ordinal-first
  match, a missing segment keeps its casing, and one resolver lists each folder once. It sits beside
  `LocalPath`, which stays free of disk access, and its tests move with it. `WorkspaceFileTracker` takes it
  up, because `ToSpellingOnDisk` returns the first match in listing order. `HaveSameFileName` and
  `EnumerateFilesInsensitive` stay behind, because the base library covers them.
- **Atomic file writes in `Toolkit`.** `AtomicFileWriter` in `Documents` flushes a staged file to the device
  and publishes it with a replace or a move, so the destination is always whole. TombLib's `Prj2Writer` and
  `Wad2Writer` delete the original and then move a `.tmp` file in, so a crash between the two leaves no file
  under that name. The writer is internal, so it can move out with no break, but it needs a result type free
  of `FileStamp`.
- **Typo-tolerant matcher in `FuzzyMatching`.** Tomb Editor's `Levenshtein.DistanceSubstring` finds the best
  approximate occurrence of a query inside a longer string: a start after whitespace costs 0, a start inside a
  word costs 1, and the end is free. A port keeps those costs, or thresholds like `< 2` shift. `FuzzyMatcher`
  needs each typed character in order, so this fills a real gap, and it replaces two copies in Tomb Editor.
- **`MiniFileAssociation` and `IconUtilities`.** They fit as `Toolkit.FileAssociation` and
  `Toolkit.ExecutableIcons`. Moving means new ids, a deprecation that points at them, and dropping consumers
  below the floor. Their sources are not on this machine.
- **Their non-Windows support.** `IconUtilities` depends on `System.Drawing.Common`, so its port returns bytes
  from managed code. `MiniFileAssociation` is a redesign: Linux works through `.desktop` files and `xdg-mime`,
  while macOS declares associations in the app bundle's `Info.plist`, so
  `SetAssociation(extension, openWith, description, iconPath)` cannot map onto it.
- **`Nickelony.Lsp.Server`.** It references `Lsp.Protocol` and not `Lsp.Client`. It could implement the same
  `CodeKit.LanguageFeatures` contracts an in-process provider does, so one provider serves a host's editor and
  VS Code. The converters were built for reading, and nothing tests their output.
- **Lua over the catalog.** Generate bindings, and add a `run_script` tool so an agent can batch edits. It
  changes no command. Tomb Editor has no Lua runtime in any project file today.
- **`CodeKit` command set.** Context, diagnostics, open at a range, symbols and propose a change, which
  AGENT-3 describes, as commands over the bridge.

## 10. `Toolkit.Localization`: what the port must fix

Tomb Editor's localization (`Localizer`, `LocalizeExtension`, `ILocalizationService` and `LocalizationService`
in `TombLib.WPF`, 570 lines) becomes `Nickelony.Toolkit.Localization` with `.Wpf` and `.Avalonia` adapters.
Only `LocalizeExtension` touches WPF. The owner asked that nothing be fixed in Tomb Editor yet, so these
findings wait for the port.

The design is sound and close to common practice: per-language folders with JSON files as namespaces match
i18next, keys scoped by type match `IStringLocalizer<T>`, and `{Localize Title}` is about as short as a key
gets. Keep those.

**A live defect, measured on 2026-10-31 against the real `Localizer.cs`.** 70 of the 1,064 lookups that can be
checked statically do not resolve, and the silent fallback hides it:

- 43 fail because `Localizer` trims `Window`, `View`, `Page` or `Dialog` from the second key segment, while
  nine JSON sections keep that suffix. `TombLib.GeometryIOSettingsWindow.SwapXYAxes` returns `SwapXYAxes` and
  not `Swap X / Y axes`. Those sections hold 260 strings that no key can reach, 158 of them in `MainWindow`.
- 18 name keys that do not exist, such as `~Generic.Browse` and `~Common.Close`. They read correctly in
  English only because the fallback shows the last key segment, so they would never be translated.
- 9 lack their file prefix: `~LevelSettings.ColumnFlipUV` should be `~TombEditor.LevelSettings.ColumnFlipUV`.
- The view-model tests mock the service, so they cannot see any of this.

The port must:

- Report a missing key and ship a key check that compares keys in use against the files. The throwaway check
  took about 60 lines and is in `temp/overhaul/localization-check/`.
- Use class names as written, trimming only `ViewModel`, and drop the suffix rule that caused the defect.
- Replace the 57 `WithKeysFor(this)` calls with scope from the type, as `IStringLocalizer<T>` does, and
  implement that interface. `WithKeysFor` changes its own instance today, which is safe only because the
  service is transient.
- Honor the `~` rule in `LocalizationService`, which its interface documents and its code ignores.
- Take from the host what `Localizer` hard-codes: the five preloaded file names, the folder beside the
  executing assembly, and the suffixes.
- Turn the singleton with a private constructor into an instance, with a default the markup extension reads.
- Flatten the JSON into a dictionary at load, which removes the lock and the file reads inside an indexer
  getter.
- Add a fallback language, with standard tags such as `pt-BR` falling back to `pt` and `en`, in place of `EN`.
- Report a broken file, which `LoadJsonFile` swallows.
- Add plurals by CLDR rules and named placeholders, because Polish has several plural forms and `{0} items`,
  `camera(s)` and paired single and multiple keys do not translate. A bad placeholder in a translated string
  must not throw at run time.
- Remove the one-binding `MultiBinding` and the commented-out hotkey code from `LocalizeExtension`.

English is the only language this system has loaded, and nothing switches language at run time, so a
pseudo-language test proves switching, fallback and layout before the API is called stable. TombIDE's older
XML system holds real Polish strings to test with. Tomb Editor takes 838 markup uses in 62 XAML files, mostly
by changing a namespace.
