# Nickelony.Toolkit.Commands.Mcp

**An MCP server for the commands of a desktop application**: a local AI agent lists, describes and runs them, and the bridge stays off until the host starts it.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Commands.Mcp.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Commands.Mcp)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The bridge serves a [`Nickelony.Toolkit.Commands`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Commands/Nickelony.Toolkit.Commands/README.md) catalog through the tools `list_commands`, `describe_command`, `run_command` and the read-only `query_command`, so an agent's context holds one definition for each tool and none for a command, however many commands the application has. It listens on a named pipe that the current user can open (the [threat model](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#threat-model) lists who can connect), opens no TCP port, reaches only the commands a rule of the host exposes, and refuses interactive commands and presets.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Commands.Mcp --prerelease
```

```csharp
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Commands.Mcp;

// An agent's configuration starts this executable with --mcp-relay. The relay copies the agent's standard input and output to the running application.
// The call blocks because an STA Main, which a WPF host needs, cannot be async.
if (args.Contains("--mcp-relay"))
    return CommandMcpRelay.RunAsync("my-app").GetAwaiter().GetResult();

CommandDescriptor rooms = CommandDescriptor
    .Create<RoomList>("rooms.list", CommandKind.Query, (context, cancellationToken) => Task.FromResult(new RoomList([1, 2, 3])))
    .WithTitle("List rooms");

var catalog = new CommandCatalog([rooms]);
var runner = new CommandRunner(catalog);

// Every run of an agent is reported here, like a run from a key or a menu.
runner.Ran += (_, e) => Console.WriteLine($"agent: {e.Request} -> {e.Result.Outcome}");

await using CommandMcpServer bridge = CommandMcpServer.Start(
    "my-app",
    runner,
    descriptor => descriptor.Id.StartsWith("rooms.", StringComparison.Ordinal),
    new CommandMcpServerOptions { Instructions = "Room ids start at 1." }
);

Console.WriteLine("The agent bridge is listening. Press Enter to stop it.");
Console.ReadLine();

return 0;

public sealed record RoomList(IReadOnlyList<int> Rooms);
```

The configuration of the agent names the executable and the flag, and it holds no port and no token, so it stays the same between runs:

```json
{ "mcpServers": { "my-app": { "command": "C:\\path\\to\\MyApp.exe", "args": ["--mcp-relay"] } } }
```

Agents read different files, so a settings page asks the running bridge for the text of each agent, as a command line or
the entry of a configuration file:

```csharp
foreach (CommandMcpAgentSnippet snippet in CommandMcpAgentSnippetFactory.Create(bridge))
    Console.WriteLine($"{snippet.Agent} - {snippet.Target}\n{snippet.Text}\n");
```

## Remarks

- **The bridge is opt-in.** A host that never calls `CommandMcpServer.Start` exposes nothing, and a host that offers the bridge makes it a setting that is off until the user turns it on.
- **The rule is the whole reach.** `Start` takes a required rule, so reaching every command is a visible `_ => true`. A command the rule rejects is `NotFound`, and a rule that throws exposes nothing.
- **An agent runs through the runner.** It runs only the commands of the catalog of the runner that the rule exposes, through that runner, so the dispatcher, the undo step and `Ran` apply to it.
- **The user can approve each command.** `CommandMcpServerOptions.ApproveAsync` is asked before the first `run_command` or `query_command` of a command in a session and answers with a `CommandMcpApprovalDecision` (`Refuse`, `AllowOnce` or `AllowForSession`), concurrent calls share the question, and a refusal answers `Refused` and holds the question back for `RefusalCooldown`, and a missing answer within `ApprovalTimeout` answers `Refused` and asks again on the next call.
- **A command that changes state runs alone.** The bridge runs one action at a time across all sessions, and a query runs beside it.
- **A command carries a description.** `list_commands` shows `description` beside the title, so a command an agent can reach says what it does and when to prefer it.
- **A run that does not complete is a tool error** that starts with its outcome, such as `NotFound`, `InvalidArguments` or `Unavailable`, a refused command answers `Refused` with the reason, and a run whose attachment holds more bytes than `CommandMcpServerOptions.MaxAttachmentBytes`, or whose text holds more than `MaxTextBytes`, answers `TooLarge`.
- **One name serves one running instance.** `Start` throws an `IOException` for a name that another process of the user serves.
- **The MCP SDK needs a newer `Microsoft.Extensions.Logging.Abstractions` than an old central pin holds.** A host that pins an older release centrally raises the pin to the version that `ModelContextProtocol.Core` lists as its dependency.

The [commands guide](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#the-agent-bridge) owns the tools, the threat model and the configuration of an agent.

## License

MIT © 2018-2026 Kewin Kupilas.
