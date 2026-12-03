# Nickelony.Toolkit.UserPipes

**Per-user named pipes** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: a pipe name that holds a tag of the current user, and a server end that admits the current user alone.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.UserPipes.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.UserPipes)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references nothing. The agent bridge of `Nickelony.Toolkit.Commands.Mcp` and `Nickelony.Toolkit.SingleInstance` build their pipes with it.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.UserPipes --prerelease
```

```csharp
using Nickelony.Toolkit.UserPipes;

string pipeName = UserPipeOperations.PipeName("myfeature", "tomb-editor");

await using var server = UserPipeOperations.CreateServer(pipeName, isFirstInstance: true);
await server.WaitForConnectionAsync(cancellationToken);
```

```csharp
await using var client = UserPipeOperations.CreateClient(pipeName);
await client.ConnectAsync(5000, cancellationToken);
```

## Remarks

- **The pipe admits the current user alone.** On Windows the server end allows the user of the process token and denies network logons, and elsewhere the pipe is a Unix socket that the runtime closes for another user.
- **A client verifies its server.** `UserPipeOperations.VerifyServer(client)` after `Connect` refuses, on Windows, a server whose mandatory integrity label is below the medium level and below the client's own, which is how a process of low integrity that serves an unserved name is told apart from the application. A label that cannot be read, because the server already hung up the pipe, counts as a refusal, so one `UnauthorizedAccessException` covers both. The single-instance hand-over, the closer and the agent bridge relay all call it after they connect.
- **The name holds a tag of the user.** Users of one machine never share a pipe, and the prefix keeps two features of one application apart.
- **A name is short.** `MaxNameCharacters` keeps the socket path under the limit of macOS.

## License

MIT © 2018-2026 Kewin Kupilas.
