# Nickelony.CodeKit.Markdown.Wpf

**Markdown rendering for AvalonEdit editors**, built on AvalonEdit and Markdig: it parses a narrow CommonMark
pipeline and emits tooltip-shaped WPF content or a `FlowDocument`.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Markdown.Wpf.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Markdown.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It targets `net8.0-windows` (WPF) and depends on `Nickelony.CodeKit.Editor.Wpf`, `Nickelony.CodeKit.Editor`,
`Nickelony.CodeKit.Text` and the neutral `Nickelony.CodeKit.Markdown` package (the Markdig parse, the
engine-neutral content model, and the render theme and options). It references
`Microsoft.Extensions.Logging.Abstractions` for the optional logger.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Markdown.Wpf --prerelease
```

```csharp
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Markdown.Wpf;
using Nickelony.CodeKit.Markdown;

const string markdown = "See the **guide** and `TextEditor`.";

// Tooltip-shaped content: passive by default, and links are opened through host callbacks.
FrameworkElement tooltip = MarkdownRenderer.CreateContent(
    markdown,
    options: new MarkdownRenderOptions
    {
        TryOpenLink = uri =>
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
    });

var button = new Button { Content = "Hover me", ToolTip = tooltip };

// The same rendering as a plain document for a host-controlled container.
FlowDocument document = MarkdownRenderer.CreateContentTree(markdown);

// An embeddable read-only code editor; the host owns it and can make it focusable again.
TextEditor editor = MarkdownRenderer.CreateCodeBlockEditor("lua", "print(\"hello\")");
```

The renderer never opens a link on its own: pass `TryOpenLink` and/or `TryOpenLinkFallback` to route
activation into the host. A link is activatable only while one of them is set.

## Remarks

- The parser is a deliberately narrow Markdig pipeline: CommonMark plus pipe tables, strikethrough, autolinks,
  task lists, and footnotes; Raw HTML and unenabled extensions render as literal text, so authored content is
  never dropped.
- A theme that sets no color makes the content refer to the keys of `MarkdownResourceKeys`, so it follows the
  theme variant of whatever shows it without a new render. The Light theme needs no include, a WPF host merges
  `MarkdownResourceKeys.DarkThemeUri` for Dark, and a color that the theme sets is an explicit override.
- Under high contrast WPF loads `Themes/Classic.xaml`, which reads every key from `SystemColors`.
- `MarkdownThemeResources` hands a host the fonts of a theme and `Apply`, which colors an element of the host like the
  rendered Markdown, so it follows the same keys and the same explicit colors.
- Rendering is passive by default; `AllowContentInteraction` opts content into text selection and
  keyboard-reachable links, and `AllowCodeBlockSelection` opts code blocks into mouse selection.
- Markdig is confined to the Markdown packages, so a host that does not use Markdown rendering never
  receives it.
- A block that fails to render shows its Markdown source as plain text and leaves the blocks around it; a parse
  failure falls back to plain text for the whole document. A rendering or link failure is reported through
  the optional `ILogger`.
- The [Markdown guide](https://github.com/Nickelony/Toolkit/blob/main/docs/MarkdownGuide.md) owns
  the rendering support, the code-block resolution order, the theme and options, link activation,
  wheel chaining, and the per-binding presentation.

## License

MIT © 2018-2026 Kewin Kupilas.
