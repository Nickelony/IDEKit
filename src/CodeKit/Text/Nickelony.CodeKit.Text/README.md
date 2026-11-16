# Nickelony.CodeKit.Text

**The text model of a code editor**: immutable snapshots, ranges and positions, an offset-based edit kernel, line diffing, identifier boundaries and diagnostic spans, targeting `net8.0` with nullable reference types.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Text.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Text)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

An editor, a language-server provider and a formatter all need to agree on what an offset, a line and a line terminator are. This package holds that agreement and nothing else: it references only the `Nickelony.Toolkit.TextDiff` and `Nickelony.Toolkit.TextFiles` leaves, so a host with no editor control takes it as it is. The namespaces are the inventory, and the editor engines, the language-feature contracts and the document store build on it.

## Getting started

```sh
dotnet add package Nickelony.CodeKit.Text --prerelease
```

```csharp
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

const string text = "let total = 1;\nlet count = 2;\n";
var snapshot = new StringTextSnapshot(text);

// Both ranges address the original text. The kernel orders the batch from the end, checks it for overlaps
// and applies it as one change.
TextEditPreparationResult result = TextEditKernel.Prepare(
    snapshot,
    [
        new TextIncrementalEdit(new TextRange(4, 5), "sum"),   // "total" -> "sum"
        new TextIncrementalEdit(new TextRange(19, 5), "n"),    // "count" -> "n"
    ]
);

string edited = result.Succeeded ? result.Edits.ApplyTo(text) : text;  // "let sum = 1;\nlet n = 2;\n"

TextPosition position = TextLineMap.Build(text).GetPosition(19);       // Line 1, Character 4 (zero-based)
```

## Remarks

- **Offsets are zero-based UTF-16 code-unit indexes.** Line lengths and end offsets exclude terminators, and LF, CRLF and lone CR each end a line.
- **Out-of-range input splits by type.** `StringTextSnapshot` and `TextRange` throw, and `TextLineMap` clamps.
- **The line rules are public.** `LineTerminatorProbe` (the terminator at a snapshot offset, by the rules of `LineTerminatorOperations` in `Nickelony.Toolkit.TextFiles`), `TextLineEnumerator`, `WhitespaceScan` and `EscapeRunProbe` give a host's own scanner the terminator, line, space-and-tab and escape-run rules that the snapshots follow. The two `ref struct` types cannot cross an `await` or sit in a field.
- **A `default` `TextIncrementalEdit` carries `null` text.** Build an edit through its constructor, because the kernel reports a `null` text as a preparation issue.

See the [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TextGuide.md) for the conventions, the choice between the line-shaped inputs, the edit kernel and the deliberate trade-offs.

## License

MIT © 2018-2026 Kewin Kupilas.
