# Nickelony.CodeKit.Text.Roslyn

**Conversions between the text model of a code editor and the text types of Roslyn**: a span or a change becomes a range or an
edit, and a line position becomes a position that the editor's line map numbers.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Text.Roslyn.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Text.Roslyn)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A host that runs the Roslyn compiler platform in-process next to `Nickelony.CodeKit.Text` holds the same positions, ranges and edits in
two models. This package converts them with `Microsoft.CodeAnalysis.Common` and `Nickelony.CodeKit.Text` as its only dependencies. The
conversions for the Language Server Protocol are in `Nickelony.Lsp.Provider`.

## Getting started

```sh
dotnet add package Nickelony.CodeKit.Text.Roslyn --prerelease
```

```csharp
using Microsoft.CodeAnalysis.Text;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.CodeKit.Text.Roslyn;

SourceText source = SourceText.From("one\u0085two\nthree");
TextLineMap lines = TextLineMap.Build(source.ToString());

// Offsets convert without the text.
TextIncrementalEdit edit = RoslynTextConversion.ToTextEdit(new TextChange(new TextSpan(4, 3), "2"));

// Roslyn ends a line at U+0085, so its line 1 is the line 0 of the editor's map.
TextPosition position = RoslynTextConversion.ToTextPosition(new LinePosition(1, 2), source, lines); // line 0, character 6
```

## Remarks

- **A line position needs the text.** Roslyn also ends a line at U+0085, U+2028 and U+2029, not only at a line feed, a carriage return and
  their pair, so its line numbers differ from the editor's wherever one of them occurs. The conversion goes through the offset of the
  `SourceText` that the position was counted in.
- **A Roslyn position outside the text throws** an `ArgumentOutOfRangeException`, for a line past the last line and for a character past
  the end of its line, which Roslyn itself would move to a later line. A position of the editor's line map is clamped to the text, as
  `TextLineMap` does.
- **A character is one UTF-16 code unit** on both sides, so no encoding conversion applies.

The [Text guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TextGuide.md) owns the text model.

## License

MIT © 2018-2026 Kewin Kupilas.
