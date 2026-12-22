# Agent bridge

This page owns the agent bridge, the MCP server that serves a runner's commands to a local AI agent, with its
approval, its shutdown, and its threat model. The [commands guide](CommandsGuide.md) owns the rules of a
command.

## The agent bridge

`Nickelony.Toolkit.Commands.Mcp` lets a local AI agent list, describe and run the commands of a running
application. It is an [MCP](https://modelcontextprotocol.io) server that offers the tools listed on the [agent
tools](CommandsAgentToolsGuide.md#what-an-agent-sees) page, and it stays off until the host starts it. The
host decides which commands an agent reaches, and `Start` demands the decision: it takes a rule with no
default, so reaching every command is a visible `_ => true` in the host's code and never an accident.

```csharp
using Nickelony.Toolkit.Commands.Mcp;

var agentRunner = new CommandRunner(new CommandCatalog([rotate, clockwise, capture, settings]), new CommandRunnerOptions { Dispatcher = dispatcher });

agentRunner.CommandRunCompleted += (_, e) => Console.WriteLine($"agent: {e.Request} -> {e.Result.Outcome}");

await using CommandMcpServer bridge = CommandMcpServer.Start(
    "my-app",
    agentRunner,
    command => command.Id.StartsWith("rooms.", StringComparison.Ordinal),
    new CommandMcpServerOptions { Instructions = "Room ids start at 1.", ApproveEveryRun = true }
);
```

`Start` takes the options as a required argument, and they need a way to approve a run: the options of this host that has no
user to ask set `ApproveEveryRun`, and a host that asks the user sets `ApproveAsync` instead
([Ask the user first](#ask-the-user-first)). `CommandMcpServerOptions.Default` sets neither, so passing it throws an
`ArgumentException`, and `null` throws an `ArgumentNullException`.

An agent reaches the catalog of the runner, narrowed by the rule. The kind cannot make that decision, because a kind says
whether a command needs the user and not whether an agent may run it. The rule has these properties:

- It runs on a bridge thread, once per listed command and once per description or run, so it reads no UI state and
  stays cheap.
- A command it rejects is left out of the list, and a description or a run of it answers `NotFound` with the
  text of a command that does not exist, so an agent cannot probe for the ids a host hides.
- The logger passed to `Start` records an attempt to reach a rejected command as a warning.
- A rule that throws ends the call as `Failed`, so the command stays out of reach.

The runner is the host's own, so its dispatcher puts a handler on the UI thread and its undo group function opens the step.
`CommandRunCompleted` reports the runs of the agent among those of every other surface of that runner, and a host that wants a trail of
the agent alone gives the bridge a runner of its own, as above. A host offers the bridge as a setting that is off until
the user turns it on.

### Watch the agents

The server raises three events, each on a thread-pool thread, so a handler that shows anything marshals to its
UI thread. `AgentConnected` and `AgentDisconnected` carry the number of the session in an
`AgentConnectedEventArgs` and an `AgentDisconnectedEventArgs`, the same number in both, so a host shows that
an agent is attached and tells the user when it leaves. The audit trail of the runs stays `CommandRunner.CommandRunCompleted`.

`AcceptLoopStopped` carries the exception in an `AcceptLoopStoppedEventArgs` when the accept loop ended after
an unexpected error and not by a disposal. The server object then still looks running and is disposable, but
no agent can connect, so a host disposes it and starts another. The handler runs inside the accept loop that
`DisposeAsync` waits for, so it starts the disposal without waiting for it, for example through `Task.Run`, as
`AgentDisconnected` says for its own case.

### One action at a time

The bridge runs one command that changes state at a time across all sessions, so one run stays one undo step, and a
`run_batch` holds that turn for all of its commands. A second
`Action` waits for the first, reporting that it waits at each interval to a client that sent a progress token, and a
call canceled while it waits answers `Canceled`. A `Query` never waits, so an agent reads while an action works. The
runner holds no queue, so a key press or a menu click during an agent's action still overlaps it.

### Stop the bridge

Disposing the `CommandMcpServer` stops accepting agents, ends the sessions, cancels the token of every command
that an agent started, and waits for the accept loop and the sessions. `CommandMcpServerOptions.ShutdownTimeout`
bounds the whole wait: five seconds by default, and from one tick to one day. A host that must exit quickly
shortens it, and a host whose commands cancel slowly lengthens it.

> [!WARNING]
> A handler that ignores its token keeps running after the wait, because the bridge cannot reach it. The
> logger of `Start` records a warning that a session was still running a command.

A session runs until its pipe is closed, its `AgentDisconnected` handler returned and it logged its last line.
A disposal that finishes within the grace therefore leaves no session running, starts none and logs nothing
afterwards, and a handler of `AgentDisconnected` must not wait for the disposal of its server, because the
disposal waits for the handler.

### Ask the user first

`Start` throws an `ArgumentException` for options that set neither `ApproveAsync` nor `ApproveEveryRun`, so running
commands unasked is a choice the host makes in plain sight. A host that has no user to ask sets
`CommandMcpServerOptions.ApproveEveryRun`, and any client that connects then runs every command the rule exposes.
A host that wants the user to decide sets `CommandMcpServerOptions.ApproveAsync` (when both are set, the callback
wins and the user is asked). The callback receives a `CommandMcpApprovalRequest` (the command, the arguments of the call
and the name the client gave itself) and returns a `CommandMcpApprovalDecision`: `Deny`, `AllowOnce` or
`AllowForSession`:

```csharp
var options = new CommandMcpServerOptions
{
    ApproveAsync = async (request, cancellationToken) =>
    {
        // The dialog is the host's own. It shows the title of the command and the client's claimed name, and the user decides.
        return await ShowApprovalDialogAsync(request.Command.Title ?? request.Command.Id, request.ClientName, cancellationToken)
            ? CommandMcpApprovalDecision.AllowForSession
            : CommandMcpApprovalDecision.Deny;
    },
    ApprovalTimeout = TimeSpan.FromMinutes(1),
};
```

The policy is fixed, so an agent can expect it:

- **Only `run_command`, `query_command` and `run_batch` ask.** `list_commands` and `describe_command` change nothing
  and never ask. An allowance covers a command whichever of the tools runs it.
- **Refused calls never ask.** The bridge refuses a command that the rule rejects, an interactive command, a
  preset, and an `Action` sent to `query_command` before any question, so the user never sees them.
- **A command is asked once for each session.** An `AllowForSession` holds until the agent disconnects, covers
  every later call for that command with any arguments, and each session keeps its own allowances.
- **An `AllowOnce` answer is not remembered.** It lets the calls that waited for that question run when their
  arguments equal those the user saw, so the next call asks again.
- **A script asks for each command, not once for the script.** Each command call of a `run_script` script goes through
  the same question as a direct call, because its question grants the run that follows it: a command that the session
  allowed already runs at once, and any other asks when the script reaches it.
- **A batch asks for each command before any runs.** `run_batch` puts the question of `run_command` for each command
  of the batch, once for each command with the same arguments, and `CommandMcpApprovalRequest.Batch` holds the whole
  batch, so the dialog shows every command and says when `Preview` means it is taken back. A refusal of any command
  runs none, and a command that the session allowed already raises no question.
- **Concurrent calls share a question.** A call for a command that is already being asked waits for that
  answer, and the callback runs once.
- **A question shows the arguments of its first call.** The arguments the callback sees are those of the call
  that raised the question. A call with other arguments that waited for an `AllowOnce` answer asks for itself,
  because the user did not see its arguments.
- **A refusal holds the question back for a short time.** A `Deny` ends the call as `Refused`, and the same
  command for the same client answers `Refused` without a question until `RefusalCooldown` has passed, in the session that
  heard the refusal and in every other session of the server. So an agent that retries at once, or reconnects, raises one
  dialog, not one for each call. The client is the cleaned name that it gave itself.
- **The cooldown names the time left.** The answer names the seconds that remain. Another command and another
  client are asked as before, and `TimeSpan.Zero` turns the cooldown off.
- **A missing answer, a fault and a canceled question are never remembered.** An answer that does not arrive
  within `ApprovalTimeout` and a callback that throws end the call as `Refused`, and the next call asks again.
  The text says so, and a thrown exception never reaches the agent.
- **The wait is bounded even for a callback that ignores its token.** The token is canceled at the bound, when
  every call that waits for the answer is canceled and when the session ends, so a dialog can close itself.
- **The question comes before the turn of the actions.** A question nobody answers holds no other agent's
  action back.
- **The server instructions name the policy.** They give the bound and the cooldown, so an agent waits for the
  user and does not retry at once.

The callback starts on the thread that runs the handlers of the runner
(`CommandRunner.InvokeOnHandlerThreadAsync`), where a host shows its dialog. A runner without a dispatcher has
it called on a bridge thread. A question that its callers gave up while the handler thread was busy never starts the
callback. It never runs twice at once, because the sessions share one turn.

A question that arrives while a dialog is open waits for it for at most `ApprovalTimeout`, and then has the
whole bound for its own answer. A dialog that ignores its token and closes late keeps the turn until it
returns, so the user never sees two questions over each other.

The callback shows `ClientName` as the claim of the client, never as proof of who asks: the client chooses it,
and the bridge only cuts it to one short line.

A dialog for a command of a batch names the batch, so the user does not approve a step without its context:

```csharp
string title = request.Command.Title ?? request.Command.Id;

string question = request.Batch is { } batch
    ? $"{title}, one of {batch.Runs.Count} commands of {(batch.Preview ? "a preview that is taken back" : "one change")}"
    : title;
```

### Connecting an agent

An agent starts an MCP server as a process and speaks to it over standard input and output, and a running desktop
application cannot be started that way. The host's own executable relays instead: started with a flag, it connects to
the application before it creates a window.

```csharp
if (args.Contains("--mcp-relay"))
    return CommandMcpRelay.RunAsync("my-app").GetAwaiter().GetResult();
```

The entry point blocks on the relay because an STA `Main`, which a WPF host needs, cannot be `async`.

Put the check first in the entry point, and keep the rest of the entry point in a method of its own. The runtime loads the
types that a method names when it compiles the method, so a relay that shares a method with the window code loads the UI
libraries before it connects. A single-instance test that comes first would bring the running window to the front and exit,
and the agent would get no connection.

The configuration of the agent names the executable and the flag:

```json
{ "mcpServers": { "my-app": { "command": "C:\\Program Files\\MyApp\\MyApp.exe", "args": ["--mcp-relay"] } } }
```

The pipe name derives from the application name, which holds at most 24 letters, digits, `.`, `-` or `_`, and from
the current user, so the configuration is static: it holds no port and no token, and it does not change between runs.

Agents read their configuration from different places, so a host does not hand-write each entry.
`CommandMcpAgentSnippetFactory.Create` writes the setup text of every common agent from the running bridge, with the
name the bridge serves, so a settings page or a log shows text that the agent accepts as it is:

```csharp
foreach (CommandMcpAgentSnippet snippet in CommandMcpAgentSnippetFactory.Create(bridge))
    Console.WriteLine($"{snippet.Agent} - {snippet.Target}\n{snippet.Text}\n");
```

A snippet holds the agent, where its text goes (a terminal, or a file such as `.mcp.json`), a `Language` of `shell`,
`json` or `toml` for highlighting, and the text. The entry that Claude Code reads from `.mcp.json` is the JSON above,
and the entry that Codex reads from `~/.codex/config.toml` is:

```toml
[mcp_servers.my-app]
command = "C:\\Program Files\\MyApp\\MyApp.exe"
args = ["--mcp-relay"]
```

`CommandMcpAgentSnippetOptions` changes what the text names:

- **`ExecutablePath`** is the running executable, or the application host beside the program when it runs through
  `dotnet`. An installed application names its installed path when it runs from elsewhere.
- **`RelayArguments`** is `--mcp-relay` and must match the flag that the entry point checks. The list may be empty for
  a host that relays without a flag.
- **`Shell`** takes a `CommandMcpShellKind` (`Posix`, `PowerShell` or `CommandPrompt`), which picks the
  quoting of the command lines. It defaults to PowerShell on Windows and a POSIX shell elsewhere, and a word
  is quoted only when the shell would split it.

An agent may change its configuration format, so a client that rejects an entry sends the user to the documentation
of the agent. Gemini CLI asks for a server name without an underscore, so a bridge name with `_` is a poor fit for it.
The set of agents grows with the package, so a host shows what `Create` returns and never a fixed set.

The relay waits five seconds for the application, then exits with code 1 and one sentence on standard error that
says the application is not running, its bridge is off, or every connection is in use. Each agent gets a session of
its own, up to eight at once, and an agent that disconnects cancels the commands it left running. A second running
instance of the application needs its own name and flag, such as `my-app-2`, because `Start` throws an `IOException`
for a name that another process serves.

An agent reads text better than it counts it, and an offset that is wrong but in range damages a file with no error.
Give a command that edits a document a text to find that must occur exactly once, as
[`edit.replaceText`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleEdits.cs)
of the samples does, and take an optional version so an edit fails when the document changed after the agent read it.

### Threat model

- **Who can connect.** Processes that run as the current user.
  - On Windows the pipe allows the user of the process token and denies network logons. The pipe is owned by the default
    owner of the token, which is the Administrators group for an elevated administrator, so an elevated and an
    unelevated process of one user do not reach each other, and another administrator has no rule to connect.
  - On Linux and macOS the runtime closes each connection whose peer is another user.
  - The relay checks the pipe's owner, so it refuses a pipe that another user created first.
  - The relay also checks the mandatory integrity label of the server it connected to, and refuses a server below the
    medium level and below its own. While the bridge is off, a process of low integrity of the same user can serve the pipe
    name, and the owner check passes for it because the user is the same, so the label tells the squatter apart before the
    relay writes anything. A label that cannot be read, because the server hung up the pipe, counts as a refusal too, and the
    relay then ends with the exit code 1 and a sentence. The server end of the library carries the default label of its
    process, which denies a process of a lower level the write access, so a squatter cannot serve its own pipe below a running
    bridge either.
- **What they reach.** The `Query` and `Action` commands that the rule exposes, with the arguments their handlers
  accept, and nothing else: no file, no shell and no other process. A handler that takes a path or a script is the
  host's to restrict, because the agent supplies the argument. The workspace folders of the editor commands compare
  the place a path finally leads to, so a link out of a folder is refused.
- **What a failure tells it.** A run that fails answers with the message of the exception, and so does a catalog or a
  rule that throws. The agent reads that message and never a stack trace, so a handler keeps a path, a connection
  string and other private data out of the message of an exception it throws.
- **What steers an agent.** An agent obeys what it reads, and a document, a command answer or a description can tell it
  to run something. A narrow reach is the defense, because a hostile text can ask only for what the rule exposes.
- **What asks first.** With `ApproveAsync` set, the user answers for each command before the agent runs it for
  the first time in a session. A missing answer is never remembered, while a refusal is remembered only for a
  short cooldown ([Ask the user first](#ask-the-user-first)).
- **An approval names a command, not a call.** It does not limit the arguments, and a client name is a claim:
  an approval is as good as the dialog's text and the user reading it.
- **A command that runs commands carries the approval.** A command whose handler runs other commands through
  the runner, such as `editor.runCommand`, carries the approval to each of them, so its handler limits the
  commands it runs ([the editor commands](CommandsAgentToolsGuide.md#the-editor-commands)).
- **What stops the rest.** The bridge does not exist until `Start`. It opens no TCP port, so a web page or a remote
  machine cannot reach it. The pipe refuses other users, and on Windows an elevated host and an
  unelevated client of the same user do not reach each other. The bridge refuses interactive commands and presets.
- **What it does not stop.** A process of the same user, such as malware, can connect and run what an agent can, and
  a token would not change that, because the same user can read the file that holds it. An approval changes who decides
  but not who can connect: the user who approves a command for a malicious client allows it.
- **What to do about it.** Keep a command that must not run unattended out of the rule, or declare it `Interactive`.
