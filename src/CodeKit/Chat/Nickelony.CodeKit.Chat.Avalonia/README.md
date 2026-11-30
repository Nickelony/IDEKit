# Nickelony.CodeKit.Chat.Avalonia

**A chat transcript view for Avalonia**: a lookless `ChatTranscriptView` that shows the messages of a conversation,
renders the Markdown of a streamed answer block by block, and offers the actions of a code block and of a tool call.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Chat.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Chat.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It targets `net8.0` and depends on `Nickelony.CodeKit.Chat` (the transcript model), `Nickelony.CodeKit.Markdown` and
`Nickelony.CodeKit.Markdown.Avalonia` (the renderer of the answers, with the AvaloniaEdit code blocks).

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Chat.Avalonia --prerelease
```

```csharp
using Avalonia.Markup.Xaml.Styling;
using Nickelony.CodeKit.Chat;
using Nickelony.CodeKit.Chat.Avalonia;

// Once, in the application: the theme of the chat view.
Uri themeUri = ChatResourceKeys.ThemeUri;
Styles.Add(new StyleInclude(themeUri) { Source = themeUri });

var transcript = new ChatTranscript();
var view = new ChatTranscriptView { Transcript = transcript };

ChatMessage answer = transcript.BeginAnswer();

transcript.Append(answer, "Here is **code**:\n\n```lua\nprint(1)\n```\n");
transcript.Complete(answer);
```

## Remarks

- The view renders a closed block once, renders the block that still grows at most once for each turn of the dispatcher,
  and renders only the messages in view.
- The view keeps the end in view while the answer grows, until the user scrolls up.
- `ChatTranscriptView` is a lookless control whose messages refer to the keys of `ChatResourceKeys` and to the keys of
  `MarkdownResourceKeys`, so a switch of the variant restyles every message on show without a new render. An Avalonia
  host adds `ChatResourceKeys.ThemeUri` to the styles of its application once, and that theme includes
  `MarkdownResourceKeys.ThemeUri`, so one include themes both. A host that adds the Markdown theme too does no harm. A
  transcript without the include draws no look and logs one warning that names the address to include.
- The package needs the Avalonia major that the
  [requirements](https://github.com/Nickelony/Toolkit/blob/main/README.md#requirements) name.
- The [chat guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ChatGuide.md) owns the behavior of the view, the
  actions of a code block and the theme keys.

## License

MIT © 2018-2026 Kewin Kupilas.
