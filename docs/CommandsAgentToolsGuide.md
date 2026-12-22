# Agent tools

This page owns the tools that an agent sees, how a command describes itself to an agent, the batch tool, the progress
of a call, the editor commands, the way a host adds a tool, and the Lua script tool. The [commands
guide](CommandsGuide.md) owns the rules of a command.

## What an agent sees

| Tool | What it does |
| --- | --- |
| `list_commands` | Lists `id \| kind \| title \| category \| description`, one command per line, 100 at a time. A dash means none, and a description is cut at 200 characters. `filter` keeps the commands in which every word appears in the id, kind, title, category, description or a search alias, and `offset` reads the next page. |
| `describe_command` | Returns the kind, the title, the category, the whole description, the JSON Schema of the arguments and, for a command that answers with data, the JSON Schema of the answer under `result`. `id` reads one command. `ids` reads up to 50 and answers a JSON array in the order asked, where an id that is unknown or refused has `error` and `message` members in place of the description. |
| `run_command` | Runs the command `id` with the JSON object `arguments` and returns the answer as JSON text. |
| `query_command` | Runs the command `id` the same way, but only when its kind is `Query`. The tool is annotated read-only, so a client can allow it without allowing `run_command`. An `Action` answers `Refused` and names `run_command`. |
| `run_batch` | Runs the commands of `commands`, each an `id` with optional `arguments`, in order as one undo step, and keeps none of them when one does not complete. `preview` runs them, answers and takes them back. Listed only when the runner [runs batches](CommandsGuide.md#batches-and-previews). |

An MCP client lists the tools at run time, so a later release can add a tool, as the
[growth routes](ArchitectureEvolutionGuide.md#growth-routes) say.

A call with a key that the schema of the tool does not list, such as `argument` for `arguments`, is an
`InvalidArguments` error that names the keys the tool takes, and it echoes at most the first five unknown keys. A call
with an `id` longer than `CommandDescriptor.MaxIdCharacters` is an `InvalidArguments` error that names that limit. Neither
call runs anything. The keys of a tool match case-sensitively, unlike the names of command arguments.

A cell of the list holds the text of the host on one line: line breaks and runs of whitespace become one space and a
`|` becomes `/`, so a title or a description cannot split a row or add a column.

A completed run returns its `Value` as text, or `Completed.` for a command that answers nothing, and then one content
block for each attachment: an image or audio block for an `image/` or `audio/` media type, and an embedded blob for
any other. An attachment goes out as base64, a third larger than its bytes, and a model service refuses an image above 5
MB of base64, so `CommandMcpServerOptions.MaxAttachmentBytes` bounds one attachment, below that limit by default (`null`
sets no bound).

A run with a larger attachment has already run, and the agent gets a `TooLarge` error that names the
limit and none of its attachments, so a command that captures an image takes a size argument and keeps below the bound
itself. The text of an answer has a bound too, `CommandMcpServerOptions.MaxTextBytes`, which counts the UTF-8 bytes of
the JSON and answers `TooLarge` the same way, so a command that can answer much takes a filter or a page argument.

Every other outcome is a tool error whose text starts with the outcome, so an agent tells a missing command
from an unavailable one and from arguments that do not bind:

```text
NotFound: No command has the id 'rooms.spin'. Use list_commands to find an id.
Unavailable: No rooms are selected. Pass 'rooms' or select a room.
```

A command that the current context [does not support](CommandsGuide.md#unsupported-commands-are-hidden) stays in
`list_commands`, because the listing reads no host state. A run of it with no arguments, or with `{}` when the command
takes no members, answers `Unavailable: 'Expand Selection' is not supported here.`, and a run with arguments skips the
check, as it skips the availability check.

An argument that the command lacks is named together with the arguments it takes, read from its `ParameterSchema`, and
the .NET type of the host stays out of the answer. The names match without regard to case, as binding does. The bridge
reads the top level only, so an unknown member of a nested record keeps the wording of the serializer, and so does the
`Message` of the runner's result:

```text
InvalidArguments: The command 'rooms.rotate' has no argument 'room'. It takes: quarterTurns, rooms. Use describe_command to read the schema of the arguments.
```

The text of an answer is written for an agent and may change in a minor release. The first word of an error is the
stable part: `NotFound`, `InvalidArguments`, `Unavailable`, `Canceled`, `Failed`, `Refused` or `TooLarge`.

The bridge refuses `Interactive` commands and presets even when the rule exposes them. `list_commands` omits
them, and `describe_command`, `run_command` and `query_command` answer `Refused` with the reason, without
starting the command. So does a run that the host's approval refuses ([Ask the user
first](CommandsAgentBridgeGuide.md#ask-the-user-first)).

An interactive command needs a user who is not there, and a preset hides arguments that the agent can pass to
the command itself. So the refusal of a preset names that command (`CommandDescriptor.PresetTargetId`) when
the agent can run it. A `Query` stays available, because an agent reads one to see what it changed.

A refusal and a missing id start no run, so `CommandRunCompleted` does not report them, and the logger records a refusal as a warning.
The rule comes first: a command it rejects is `NotFound` whatever its kind.

## Describe what a command does

`list_commands` shows an agent the id, the kind, the title, the category and the start of the description, and the agent
chooses from that. It reads no schema to choose, because the listing would generate every schema. A command an agent
can reach therefore carries a `WithDescription` text that says what it does and when to prefer it over a similar
command. A `[Description]` on the arguments record describes the arguments and appears only in the schema, so it is no
substitute, and a command created with `Create<TResult>`, with `CreateWithoutResult` or as a preset has no record to
carry one.

An agent chooses by what it reads and obeys it, so the description of a command whose misuse does harm says so. The
sample's `edit.replaceText` calls itself the safe way to edit, and `edit.replaceRange` points at it.

## Run a batch

`run_batch` serves an edit that takes several commands, such as a room that is added, named and lit. The runner keeps
it as one undo step, so the user takes it back at once, and an edit that fails halfway leaves nothing behind. The bridge
lists the tool, and adds a paragraph about it to the instructions of the server, only when the runner
`SupportsBatches`, which needs `CommandRunnerOptions.BeginBatchUndo` and `BeginUndoGroup`.

```json
{ "title": "Add the lit room", "commands": [
  { "id": "rooms.add", "arguments": { "name": "Hall" } },
  { "id": "rooms.light", "arguments": { "room": "Hall", "intensity": 0.8 } },
  { "id": "rooms.list" } ] }
```

- **Every command is found first.** An id that is unknown or that the rule rejects answers `NotFound`, and an
  interactive command or a preset answers `Refused`, with the position of the command (`Command 2 of 3: ...`) and
  `No command ran.`, before any question to the user.
- **Every command is approved next.** The bridge asks [the user](CommandsAgentBridgeGuide.md#ask-the-user-first)
  about each command that `run_command` would ask about, once for each command with the same arguments, before the
  first runs, and a refusal of any of them runs none.
- **Every command binds before the first runs.** Arguments that do not bind answer `InvalidArguments` with the position
  of the command and `no command ran`, as `run_command` answers them after its question, and an argument that the
  command lacks is named with the arguments it takes.
- **A batch runs alone.** It takes the turn of the actions once, so no other action runs between its commands, and a
  query in it reads the state the commands before it left.
- **A completed batch answers one JSON object.** `kept` says whether the changes stay, `preview` echoes the flag, and
  `runs` holds an entry for each command in order, with its `id` and, for a command that answers data, `answer`. The
  attachments of a run stay out, and the whole text counts against `MaxTextBytes`. A kept batch whose answers pass the
  bound leaves the answers out and adds a `note` that says so, because its changes stay and a second call would make
  them twice. A preview over the bound answers `TooLarge`, since it kept nothing.
- **A batch that does not complete is an error.** The error starts with the outcome of the command that ended it and
  names that command, and the commands before it were taken back:

  ```text
  Unavailable: Command 2 of 3, 'rooms.light', ended as Unavailable: The room 'Hall' has no light slot. The batch took back the commands before it, so nothing changed.
  ```

  When the undo history refused to take them back, such as when the user changed the document while the batch ran, the
  error starts with `Failed` and says that nothing was taken back, that the document still holds the changes, and that
  the batch must not run again. When a failed undo of another flow or a clear of the history dropped some or all of
  them, the error starts with `Failed` and says that the batch was not fully taken back, that the document still holds
  some or all of its changes, and that the batch must not run again. When taking them back failed, the error says that
  the changes may remain.
- **A preview keeps nothing that the undo history holds.** It runs the commands and takes them back, so an agent sees
  what an edit returns before it makes the edit. A command with an effect outside the history, such as a saved file,
  keeps that effect, so such a command does not belong in a preview.
- **`title`** names the undo step, which the user reads in the undo menu. Without one, or with a blank one, the step
  takes the title of its action, or of the first action and a count of the other actions.
- **A batch is bounded.** It holds from 1 to 100 commands, and a title is cut at 100 characters.

## Progress of a call

A client that sends a progress token with a `run_command`, `query_command` or `run_batch` call receives MCP progress notifications
before the answer, so it knows that the command works and a client that gives up on silence keeps waiting:

- **The reports of the handler.** Each `CommandContext.Report` goes out as a notification with its message,
  and a fraction goes out as a percentage of 100 in the `Total` of the notification.
- **A report without a fraction leaves out `Total`.** It stays out until a report gives one. The protocol
  wants each value to rise, so a report that does not rise goes out as the next value above the last.
- **The wait for the user.** While a call waits for `ApproveAsync`, a notice that names the command and the bound of
  `ApprovalTimeout` goes out at once and again every 10 seconds. A command that is already allowed sends none.
- **The wait for the turn.** While an `Action` waits for the action before it, a notice goes out at once and again every
  10 seconds. A command that runs at once sends none.
- **The order.** Every notification leaves before the answer of the call.

A client that sends no progress token gets no notification.

## The editor commands

`Nickelony.CodeKit.Editor.Commands` creates the commands of a code editor for the catalog of a runner, so an
agent reads what the user sees, moves around the open documents, reads the problems and the symbols of the
workspace, and proposes a change for the user to review:

```csharp
var hooks = new EditorCommandHooks
{
    OpenDocumentAsync = ShowDocumentAsync,
    ReadTextAsync = ReadTextAsync,
    GetDiagnosticsAsync = GetDiagnosticsAsync,
    ReviewChangeAsync = ShowReviewAsync,
};

var identityPolicy = new DocumentIdentityPolicy();   // which spellings of a path name one document, and the case rule of the path check
var editorOptions = new EditorCommandOptions { WorkspaceRootFolderPaths = [folder] };

IReadOnlyList<CommandDescriptor> editorCommands = EditorCommandFactory.CreateCommands(context, hooks, identityPolicy, editorOptions);
```

| Command | Kind | What it does |
| --- | --- | --- |
| `editor.getContext` | `Query` | Reads the [editor context](EditorGuide.md#editor-context): the active document, its selection and the lines on screen, and the open documents with their versions and diagnostics. |
| `editor.openDocument` | `Action` | Shows a document and makes it the active one; the answer is its caret. |
| `editor.goTo` | `Action` | Moves the caret to a line and a character and scrolls it into view. |
| `editor.select` | `Action` | Selects a range, with the caret at its end, and scrolls it into view. |
| `editor.revealLine` | `Action` | Scrolls a line into view and leaves the caret and the selection. |
| `editor.runCommand` | `Action` | Runs an editor command by its id; it exists only when the host gives `TryRunCommandAsync`, which decides the ids. |
| `editor.getDiagnostics` | `Query` | Reads the diagnostics of a document, open or not, with the document version they were computed for; it needs `GetDiagnosticsAsync`. |
| `editor.getWorkspaceDiagnostics` | `Query` | Reads the diagnostics of every document that has some, grouped by document; it needs `GetWorkspaceDiagnosticsAsync`. |
| `editor.getDocumentSymbols` | `Query` | Lists the symbols of a document as a tree with the range of each and the identifier of its kind, such as `Function`; it needs `GetDocumentSymbolProvider` and `ReadTextAsync`. |
| `editor.searchWorkspaceSymbols` | `Query` | Searches the symbols of the workspace by name across the providers of `GetWorkspaceSymbolProviders`, and resolves the range of each answer. |
| `editor.proposeChange` | `Action` | Proposes edits for the user to review and waits until the review closes; it needs `ReviewChangeAsync` and `ReadTextAsync`. |

- **Positions are zero-based.** Characters count UTF-16 code units, and the end of a range is exclusive. A
  position outside the document is an `InvalidArguments` error that names the bounds, because a miscounted
  line would otherwise act on the wrong text.
- **A path outside the workspace folders is refused.** The check runs before the host sees the path, and a
  relative path starts at the first folder. `WorkspaceRootFolderPaths` is empty by default, so no file is served
  until the host lists its folders; set it to `null` to accept any path the process can read.
- **A path must be local or listed.** A path is a local path, a `file` URI, or a URI of a scheme that
  `AdditionalDocumentSchemes` lists (`untitled` by default). Any other scheme is refused, so no text reaches a hook as a
  document that the folders did not test.
- **A text of one letter and a colon is a drive.** It is a local path, so `C:..` is resolved against the first
  folder and tested like `src/a.cs`.
- **A document of a listed scheme is no file.** The folders cannot bound it, so the host accepts it in
  `OpenDocumentAsync`. `editor.getContext` leaves out an open document outside the folders too, so the host
  sets the folders once and needs no second rule on the context service.
- **The folder check follows links.** It compares the final path of the path with the final path of each folder, so a
  symbolic link, a junction or a mount point inside a folder that leads out of it is refused, a folder that is itself a
  link still holds its files, and a path whose final path cannot be read, such as one through a dangling link, is
  outside. A path that does not exist yet is judged by the part of it that exists. The check stops the links that
  arrive with content, such as those of a shared project. A process that swaps a link between the check and the open
  of the file, a hard link and a bind mount of Linux are outside what it claims, so a host that must resist them opens
  the file without following links.
- **A path spelled on another volume is outside without a call.** On Windows a path is opened only when it is spelled
  on the drive, or on the server and share, that a folder is written on or leads to. A path such as
  `\\server\share\x` is never opened, so it cannot make the process authenticate to a machine that way, and a pipe,
  the `IPC$` share, a WebDAV host and a path with an empty server or share are always outside. A path on another
  drive that reaches a folder through a junction is outside too.
- **A link on a folder's own volume can still reach a server.** A symbolic link inside a folder that points to a
  share is followed by the open, so the check can contact that server; creating such a link needs the right to create
  symbolic links. Other platforms have one root and refuse nothing by volume: on macOS `/net/<host>` and on Linux an
  autofs mount contact a host when they are opened, and the check does not refuse them.
- **A link out of a folder is allowed by listing its target.** A host that wants such a link to work adds the
  target of the link as another workspace folder.
- **The check reads the disk.** Each document costs a few file-system calls, and the commands that list
  symbols or diagnostics ask once for each document. An offline share can block a call until the network times out.
- **The handlers touch the editors.** So the runner needs a dispatcher of the thread that owns them.
- **`editor.runCommand` runs outside the approval.** The bridge asks the user about `editor.runCommand` and
  not about the id it names. The nested run is not a call of the bridge, so it neither asks nor waits for the
  turn of the actions.
- **`TryRunCommandAsync` decides the ids.** It answers `false` for each id that the approval of
  `editor.runCommand` should not cover. The sample keeps a list of the editing commands that the user can
  undo, and it refuses the ones that close, revert, save or delete.
- **A command exists only when the host gives its hook.** So a host offers what its editor can answer. A hook
  that needs the text of a document throws from `CreateCommands` when `ReadTextAsync` is missing, because the
  symbol provider and the review both work on the text.
- **A diagnostics answer names the document version.** An empty list reads the same before and after the
  analysis of an edit has finished. So the answer carries the version the host computed it for, and a caller
  compares it with its edit's version before it trusts the list.
- **An older version can be the answer.** A host that states the version of the text it analyzed, as the
  language-server provider does, answers that version, which can be older than the edit until the server sees
  it. The version is absent for a document that is not open.
- **`GetDocumentVersionAsync` adds versions to two answers.** With it, `editor.getContext` names the version
  of each open document, and `editor.proposeChange` names the version after the accepted hunks, in the
  numbering of the diagnostics. So an agent that used no edit command of the host still has a version to
  compare.
- **An edit names its text, not an offset.** The old text of each edit of `editor.proposeChange` must occur
  once in the document, as the edits before it left it, because an offset that is wrong but in range damages
  the file with no error.
- **A text that does not match ends the call.** A text that does not occur, or occurs more than once, ends the
  call as `Unavailable` before any review opens.
- **A CRLF document stays CRLF.** Its text is edited as LF text and goes back to CRLF.
- **The call returns when the user has decided.** The answer counts the hunks accepted, rejected and left
  undecided for each document, and a host that cannot show a review leaves the command out.
- **The command reports that it waits.** It reports so when the review opens and every 10 seconds after, so a
  client that gave up on silence keeps waiting.
- **A review holds the turn of the actions.** The bridge runs one action at a time, so every other agent's
  action waits until the review closes, which can take minutes. Such a call reports its wait at the same
  interval to a client that sent a progress token.

## Add a tool

`CommandMcpServerOptions.ExtraTools` takes `CommandMcpToolDescriptor` values: a name, a description and an
input schema that an agent reads, and a handler. The bridge lists them after its own tools, and a bridge
without one lists the tools it always listed.

The handler receives a `CommandMcpToolContext` with the arguments of the call and the commands the agent can
reach (`GetCommands`). Its `RunCommandAsync` runs a command through the policy of `run_command`: the rule that
exposes it, the refusal of interactive commands and presets, the approval of the user, and the turn of the
actions. The answer is a `CommandMcpToolResult`, which carries text and an error flag. The attachments of a
run do not reach the handler.

A client that sent a progress token receives the waiting notices of those commands, as it does for
`run_command`. `EnsureApprovedAsync` asks the user about a command without running it, so a tool that bounds
its own time asks first, with its clock stopped, and then runs the command.

## Batch commands with a script

An agent that needs forty commands makes forty calls, each of which costs a round trip and some context.
`Nickelony.Toolkit.Commands.Mcp.Lua` adds a `run_script` tool that takes a Lua script instead:

```csharp
new CommandMcpServerOptions { ExtraTools = [LuaScriptToolFactory.Create()], ApproveAsync = AskTheUserAsync }
```

The options are the required `options` argument of `CommandMcpServer.Start`, which also set `ApproveAsync` or
`ApproveEveryRun`, as `Start` requires of every host.

The script sees the table `commands`, which holds a function for each command the agent can reach, keyed by its id:
`commands["rooms.list"]({ level = 1 })` returns the answer as a Lua value, and a failure raises an error that starts with
its outcome and that `pcall` catches. The script returns its result with `return`, and the tool sends it as JSON. A table
with only the keys 1 to n is a JSON array, any other table is an object, and an empty table is an empty object.

- **Each call is a run.** It raises `CommandRunner.CommandRunCompleted`, asks the approval of the user, and waits for its turn among
  the actions, so a script cannot do what `run_command` could not. The time that a script waits for the user is not
  part of its `Timeout`.
- **Each call is its own undo step.** A script that fails halfway keeps the commands before the failure, so an edit
  that must be all or nothing goes through [`run_batch`](#run-a-batch).
- **The interpreter is sandboxed.** It opens the basic, string, table, math, and bit libraries, and it removes
  `print`, `dofile`, `loadfile`, `require`, and `collectgarbage`.
- **A script is bounded.** `LuaScriptToolOptions` caps what a script costs, and the tool answers with the bound that
  the script passed:
  - **Time.** `Timeout` ends the script inside the interpreter, which checks it between instructions, and
    inside the pattern functions.
  - **Pattern matching.** The tool replaces `string.find`, `match`, `gmatch`, and `gsub` with ones that follow
    Lua 5.2 and check the time while they backtrack, because the functions of the interpreter do not.
  - **Commands in flight.** The tool cancels the commands in flight too. A command ends when its handler
    honors its token, and it is the one call that the tool cannot cut short.
  - **Commands.** `MaxCommands` raises a Lua error that the script can catch, so a loop that calls a command
    cannot run for good.
  - **Memory.** `MaxMemoryBytes` bounds how far the managed heap grows while the script runs, and a script
    that passes the bound ends with `Failed`. The interpreter counts no allocation, so the tool samples the
    heap every few instructions.
  - **Large results.** `string.rep`, `table.concat`, and `string.gsub` refuse a result above a fraction of the
    bound with a Lua error, before they allocate it.
  - **JSON.** `MaxJsonBytes` bounds the text of the arguments of a command and of the result. The conversion counts the
    bytes as it writes, so a table that holds another table twice ends the script with an error and never builds the
    text.
