# Client test fake server

A language server for the real-process tests in `Nickelony.Lsp.Client.Tests`. The client
starts it as `dotnet <fake server dll> <arguments>`, so the tests run process start, framing, and stderr
capture on real pipes. It speaks over stdio, or over one TCP connection with `--tcp-port`.

It answers:

- `initialize`, with the `capabilities` given by `--capabilities <json>` (default `{}`).
- `shutdown`, with a `null` result; `exit` ends the process.
- `example/echo`, with `{"echoed": <params>}`.
- Any other request, with a `-32601` error; notifications get no reply.

`--exit-immediately` exits before the handshake; every start writes `fake-server stderr marker` to stderr.

- `--tcp-port <port>` listens on that loopback port, writes `fake-server listening` to stderr, and speaks the
  protocol over the first connection instead of stdio. `--listen-delay-ms <milliseconds>` waits before it listens.
- `--request-after-initialized <method> <paramsJson>` sends that request to the client after the `initialized`
  notification, and the log file receives the client's answer as a line that starts with `response `.

- `--hang-after-initialize` answers `initialize` and nothing after it, so the server also ignores `shutdown` and `exit`
  as a hung server does. With `--answer-ping`, it still answers `example/ping`, and with `--cancel-ping` it answers with
  the `RequestCancelled` error.
- `--log-file <path>` appends the method of every message the server reads to the file, one per line.

The test project references this project with `ReferenceOutputAssembly="false"`, and a test reads the path of the
DLL from the `FakeServerAssemblyPath` metadata, which the project reference resolves. The test
`SendRequestAsync_BeyondTheInitializeHandshake_RoundTripsThroughTheStdioTransport` in
`LanguageServerClientRealProcessTests.cs` starts it with `--capabilities` and asserts the echoed `value`.
