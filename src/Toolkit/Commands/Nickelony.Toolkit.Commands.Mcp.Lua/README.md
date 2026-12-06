# Nickelony.Toolkit.Commands.Mcp.Lua

**A `run_script` tool for the agent bridge**: an agent batches many commands of your application in one call with a sandboxed Lua script, and each command runs through the runner and the policy of the bridge.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Commands.Mcp.Lua.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Commands.Mcp.Lua)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The bridge of [`Nickelony.Toolkit.Commands.Mcp`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Commands/Nickelony.Toolkit.Commands.Mcp/README.md) takes no Lua dependency. This package plugs into its `CommandMcpServerOptions.ExtraTools` and brings an interpreter written in C#, so it needs no native library.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Commands.Mcp.Lua --prerelease
```

```csharp
using Nickelony.Toolkit.Commands.Mcp;
using Nickelony.Toolkit.Commands.Mcp.Lua;

await using CommandMcpServer bridge = CommandMcpServer.Start(
    "my-app",
    runner,
    descriptor => descriptor.Id.StartsWith("rooms.", StringComparison.Ordinal),
    new CommandMcpServerOptions { ExtraTools = [LuaScriptToolFactory.Create()], ApproveEveryRun = true });
```

An agent then calls `run_script` with a script such as this one, which counts the rooms with one call for each level:

```lua
local total = 0
for level = 1, 3 do
    total = total + commands["rooms.count"]({ level = level }).total
end
return total
```

## Remarks

- **Each command is a function of the table `commands`, keyed by its id.** It takes the arguments as a table and returns the answer as a Lua value. A failure raises an error whose text starts with the outcome, and `pcall` catches it.
- **The bridge keeps its policy.** A script reaches only the commands the rule of the host exposes, never an interactive command or a preset. Each call raises `CommandRunner.CommandRunCompleted`, asks the approval of the user, and waits for its turn among the actions.
- **The interpreter has no way out.** It opens the basic, string, table, math and bit libraries, and removes `print`, `dofile`, `loadfile`, `require` and `collectgarbage`, so a script reaches no file, process or clock except through a command.
- **A script is bounded.** `LuaScriptToolOptions` limits its run time, the commands it calls, how far the heap grows and the JSON it
  sends. The tool cancels the commands in flight when the time ends, and a command that ignores its token is the one call it cannot
  cut short.
- **Library calls are bounded too.** The pattern functions check the time while they backtrack, and `string.rep`, `table.concat` and
  `string.gsub` refuse a result above a fraction of the memory bound before they allocate it.

The [agent tools](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsAgentToolsGuide.md#batch-commands-with-a-script) page owns the rest.

## License

MIT © 2018-2026 Kewin Kupilas.
