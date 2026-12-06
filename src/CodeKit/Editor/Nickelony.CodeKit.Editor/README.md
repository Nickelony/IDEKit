# Nickelony.CodeKit.Editor

**Editor-neutral engines and building blocks** for editor hosts and language tooling, targeting `net8.0` with
nullable reference types.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Editor.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Editor)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It holds the engines that bindings and hosts call, such as comment scanning, auto-closing, indentation, find
and replace, bookmarks and line status. It also holds the reader of the `language-configuration.json` of
Visual Studio Code, the catalog of languages by file name, the context of the editor that an agent reads, and
the engine-free primitives that several packages share, such as color and change notifications.

It works over the text model of `Nickelony.CodeKit.Text` (snapshots, ranges, positions and the edit kernel).
The find bar builds its regular expression with `Nickelony.Toolkit.FindPattern`, the rule that the search of a
folder shares. The two bookmark stores take an optional logger, so the package depends on
`Microsoft.Extensions.Logging.Abstractions`. The namespaces are the inventory. The language-feature payloads are in
`Nickelony.CodeKit.LanguageFeatures`, the provider lifecycle in `Nickelony.Lsp.Provider.Abstractions`, and the
workspace-edit result contracts in `Nickelony.CodeKit.Documents.Views`.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Editor --prerelease
```

A minimal scan: wrap the text in a snapshot, resolve the code range before the
first comment, and mask the comments in a copy:

```csharp
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;

const string line = "let total = 1; // running total";
var snapshot = new StringTextSnapshot(line);
var syntax = new CommentSyntax("//", null, StringLiteralStyles.DoubleQuoted);

TextRange codeRange = CommentOperations.GetCodeRange(line, syntax);
string code = codeRange.GetTextFrom(snapshot).TrimEnd();       // "let total = 1;"
string masked = CommentOperations.MaskComments(line, syntax);  // comments become spaces

Console.WriteLine($"{code.Length} code chars, masked length {masked.Length}");
```

## Remarks

- **Indentation, trailing-whitespace trimming, and line-comment toggling recognize spaces and tabs only**, so any
  other Unicode whitespace is content; comment scanning and auto-closing follow `char.IsWhiteSpace`.
- **A no-op returns the original instance.** The `CommentOperations` string overloads, `WhitespaceOperations`,
  and `TrimTrailingWhitespaceFormatter` return the same instance when nothing changed, so a no-op is detectable
  by reference.
- **Comment scanning is an approximation, not a parser.** Each `StringLiteralStyles` flag models one quote
  shape; a host that has a tokenizer or grammar should use that tokenizer or grammar for full-fidelity scanning.

The [Editor guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorGuide.md) owns the editor
conventions, the behavior rules the signatures do not carry, and the deliberate trade-offs. The
[Text guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TextGuide.md) owns the text conventions
and the line-shaped inputs.

## License

MIT © 2018-2026 Kewin Kupilas.
