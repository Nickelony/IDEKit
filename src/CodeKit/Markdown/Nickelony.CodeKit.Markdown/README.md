# Nickelony.CodeKit.Markdown

**The engine-neutral Markdown content model**: a Markdig-backed parse of Markdown text into a tree of block and inline
records, with no UI toolkit types, and the `MarkdownRenderTheme` and `MarkdownRenderOptions` that both editor
bindings render with.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Markdown.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Markdown)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

`Nickelony.CodeKit.Markdown.Wpf` and `Nickelony.CodeKit.Markdown.Avalonia` render the model into WPF and Avalonia
content, and a host can render it into its own toolkit the same way.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Markdown --prerelease
```

```csharp
using Nickelony.CodeKit.Markdown.Model;

MarkdownDocumentModel model = MarkdownDocumentModelBuilder.Build(
    "# Title\n\nSome **bold** text.",
    supportedSchemes: new HashSet<string> { "http", "https" });

foreach (MarkdownBlock block in model.Blocks)
{
    switch (block)
    {
        case MarkdownHeading heading:
            Console.WriteLine($"Heading, level {heading.Level}");
            break;

        case MarkdownParagraph paragraph:
            Console.WriteLine($"Paragraph of {paragraph.Inlines.Count} inline nodes");
            break;
    }
}
```

## Remarks

- The pipeline is deliberately narrow: CommonMark plus pipe tables, strikethrough, autolinks, task lists, and
  footnotes. Raw HTML and every extension the pipeline leaves disabled appear as literal text.
- A task-list checkbox is a `MarkdownTaskCheckbox` inline, and a footnote reference is a `MarkdownFootnoteReference`.
  The definitions of the footnotes become a thematic break and an ordered list at the end of the document.
- A block carries the `SourceText` it was parsed from, which an emitter shows as plain text when that block alone
  fails; `MarkdownBlockFallback.Emit` does this for every emitter.
- A link carries an absolute `OpenableUri` only when its scheme is in `supportedSchemes`; any other link keeps
  its text and has no target.
- A code block's `NormalizedCode` is the text to show, with line feeds only and no final line feed, whereas
  `Code` holds the source text.
- `MarkdownRenderTheme` holds fonts, sizes, colors, and layout limits as plain values, and
  `MarkdownRenderOptions` holds the interaction switches, the hyperlink openers, and the logger. Neither
  names a toolkit type, so a host that targets every binding builds each once.
- `ChatTranscript` models a conversation whose answer streams in chunks, and `StreamedMarkdown` splits the
  streamed text into blocks so a view renders a closed block once and only the last block again, and renders a
  completed message that defines a footnote or a link reference as one document.

The [Markdown guide](https://github.com/Nickelony/Toolkit/blob/main/docs/MarkdownGuide.md) owns the
rendering behavior.

## License

MIT © 2018-2026 Kewin Kupilas.
