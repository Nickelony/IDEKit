# Nickelony.CodeKit.Chat.Wpf

**A chat transcript view for WPF**: a lookless `ChatTranscriptView` that shows the messages of a conversation, renders
the Markdown of a streamed answer block by block, and offers the actions of a code block and of a tool call.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Chat.Wpf.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Chat.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It targets `net8.0-windows` (WPF) and depends on `Nickelony.CodeKit.Chat` (the transcript model),
`Nickelony.CodeKit.Markdown` and `Nickelony.CodeKit.Markdown.Wpf` (the renderer of the answers, with the AvalonEdit code
blocks).

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Chat.Wpf --prerelease
```

```csharp
using Nickelony.CodeKit.Chat;
using Nickelony.CodeKit.Chat.Wpf;

var transcript = new ChatTranscript();

var view = new ChatTranscriptView
{
    Transcript = transcript,
    CodeBlockHooks = new ChatCodeBlockHooks { Insert = block => editor.Document.Insert(editor.CaretOffset, block.Code) },
};

ChatMessage answer = transcript.BeginAnswer();

transcript.Append(answer, "Here is **code**:\n\n```lua\nprint(1)\n```\n");
transcript.Complete(answer);
```

## Remarks

- The view renders a closed block once, renders the block that still grows at most once for each turn of the dispatcher,
  and renders only the messages in view.
- The view keeps the end in view while the answer grows, until the user scrolls up.
- `ChatTranscriptView` is a lookless control whose messages refer to the keys of `ChatResourceKeys` and to the keys of
  `MarkdownResourceKeys`, so a switch of the variant restyles every message on show without a new render. The Light
  theme needs no include, and a WPF host merges `ChatResourceKeys.DarkThemeUri` for Dark, which includes the Dark file of
  `MarkdownResourceKeys`, so one merge themes both. A host that merges the Markdown file too does no harm. Under high
  contrast WPF loads `Themes/Classic.xaml` of each package, which reads every key from `SystemColors`.
- The [chat guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ChatGuide.md) owns the behavior of the view, the
  actions of a code block and the theme keys.

## License

MIT © 2018-2026 Kewin Kupilas.
