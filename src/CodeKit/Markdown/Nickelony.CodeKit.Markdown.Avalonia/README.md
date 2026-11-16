# Nickelony.CodeKit.Markdown.Avalonia

**Markdown rendering for AvaloniaEdit editors**, built on AvaloniaEdit and Markdig: it parses a narrow CommonMark
pipeline and emits tooltip-shaped Avalonia controls or a plain block panel.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Markdown.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Markdown.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It targets `net8.0` and depends on `Nickelony.CodeKit.Editor.Avalonia`, `Nickelony.CodeKit.Editor`,
`Nickelony.CodeKit.Text` and the neutral `Nickelony.CodeKit.Markdown` package (the Markdig parse, the
engine-neutral content model, and the render theme and options). It references
`Microsoft.Extensions.Logging.Abstractions` for the optional logger.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Markdown.Avalonia --prerelease
```

```csharp
using System.Diagnostics;
using Avalonia.Controls;
using AvaloniaEdit;
using Nickelony.CodeKit.Markdown.Avalonia;
using Nickelony.CodeKit.Markdown;

const string markdown = "See the **guide** and `TextEditor`.";

// Tooltip-shaped content: passive by default, and links are opened through host callbacks.
Control tooltip = MarkdownRenderer.CreateContent(
    markdown,
    options: new MarkdownRenderOptions
    {
        OpenHyperlink = uri =>
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
    });

var button = new Button { Content = "Hover me" };
ToolTip.SetTip(button, tooltip);

// The same rendering as a plain block panel for a host-controlled container.
Control panel = MarkdownRenderer.CreateContentTree(markdown);

// An embeddable read-only code editor; the host owns it and can make it focusable again.
TextEditor editor = MarkdownRenderer.CreateCodeBlockEditor("lua", "print(\"hello\")");
```

The renderer never opens a link on its own: pass `OpenHyperlink` and/or `OpenExternalUri` to route
activation into the host.

## Remarks

- The package needs the Avalonia and `Avalonia.AvaloniaEdit` majors that the
  [requirements](https://github.com/Nickelony/Toolkit/blob/main/README.md#requirements) name.
- The parser is a deliberately narrow Markdig pipeline: CommonMark plus pipe tables, strikethrough, autolinks,
  task lists, and footnotes. Raw HTML and unenabled extensions render as literal text, so authored content is
  never dropped.
- A theme that sets no color makes the content refer to the keys of `MarkdownResourceKeys`, so it follows the
  theme variant of whatever shows it without a new render. An Avalonia host adds
  `MarkdownResourceKeys.ThemeUri` to the styles of its application once, and a color that the theme sets is an
  explicit override.
- `ChatTranscriptView` is a lookless control whose messages refer to the same keys and to the keys that start
  with `ChatTranscriptView`, so a switch of the variant restyles every message on show without a new render. A
  transcript without the include draws no look and logs one warning that names the address to include.
- Avalonia has no document model, so the neutral content model is emitted as native controls (the
  standalone `CreateContentTree` returns a block panel); rendering is passive by default, and
  `AllowContentInteraction` and `AllowCodeBlockSelection` opt in.
- Markdig is confined to the Markdown packages, so a host that does not use Markdown rendering never
  receives it.
- A block that fails to render shows its Markdown source as plain text and leaves the blocks around it; a parse
  failure falls back to plain text for the whole document. A rendering or hyperlink failure is reported through
  the optional `ILogger`.
- The [Markdown guide](https://github.com/Nickelony/Toolkit/blob/main/docs/MarkdownGuide.md) owns
  the rendering support, the code-block resolution order, the theme and options, hyperlink activation,
  wheel chaining, and the per-binding presentation.

## License

MIT © 2018-2026 Kewin Kupilas.
