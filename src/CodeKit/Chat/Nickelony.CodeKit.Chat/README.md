# Nickelony.CodeKit.Chat

**The engine-neutral model of a chat transcript**: the messages of a conversation, their tool calls and states, and
the splitter that cuts a Markdown answer into blocks while it streams in, with no UI toolkit types.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Chat.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Chat)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

`Nickelony.CodeKit.Chat.Wpf` and `Nickelony.CodeKit.Chat.Avalonia` show the model in a `ChatTranscriptView`, and a host
can show it in a view of its own. The package references no other package.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Chat --prerelease
```

```csharp
using Nickelony.CodeKit.Chat;

var transcript = new ChatTranscript();

transcript.AddMessage(ChatRole.User, "What does this function do?");

ChatMessage answer = transcript.BeginAnswer();

foreach (string chunk in new[] { "It **prints** ", "a greeting." })
    transcript.Append(answer, chunk);

transcript.Complete(answer);

Console.WriteLine(answer.Text);
```

## Remarks

- The host drives the transcript. `AddMessage`, `BeginAnswer`, `Append`, `Complete`, `Fail` and `Cancel` change it,
  and `MessagesChanged` says what changed. A view calls `RequestCancel`, `Approve` and `Deny`, and the host answers
  the `CancelRequested` and `ToolCallDecided` events that the transcript raises for them.
- A message that is not streaming takes no more chunks, so the host stops its stream before it cancels the message,
  and `Clear` throws while a message streams.
- `StreamedMarkdown` splits the streamed text into blocks, so a view renders a closed block once and only the last
  block again. It does not validate the Markdown: an unterminated code fence keeps the rest of the text as code.
- A tool call that requires approval waits in `ChatToolCallState.AwaitingApproval` until `Approve` or `Deny`.
- `ChatTranscriptLabels` holds the English defaults of the words a view shows, and a host replaces them.
- The [chat guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ChatGuide.md) owns the behavior of the model and
  of the views.

## License

MIT © 2018-2026 Kewin Kupilas.
