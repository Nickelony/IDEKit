# Nickelony.IDEKit.Core

Editor-neutral engines and building blocks for editor hosts and language tooling, targeting `net8.0` with
nullable reference types. It holds the engines that bindings and hosts call, such as comment scanning,
auto-closing, indentation, find and replace, bookmarks and line status, and the engine-free primitives that
several packages share, such as color and change notifications. It works over the text model of
`Nickelony.CodeKit.Text` (snapshots, ranges, positions and the edit kernel). The namespaces are the inventory. The language-feature payloads are in `Nickelony.IDEKit.LanguageFeatures`, the
provider lifecycle in `Nickelony.LanguageServer.Provider.Abstractions`, and the workspace-edit result contracts
in `Nickelony.IDEKit.Workspace.Views`.

## Getting started

```powershell
dotnet add package Nickelony.IDEKit.Core --prerelease
```

A minimal scan: wrap the text in a snapshot, resolve the code range before the
first comment, and mask the comments in a copy:

```csharp
using Nickelony.IDEKit.Core.Scanning;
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

The [Core guide](https://github.com/Nickelony/LanguageServer/blob/main/docs/CoreGuide.md) owns the editor
conventions, the behavior rules the signatures do not carry, and the deliberate trade-offs. The
[Text guide](https://github.com/Nickelony/LanguageServer/blob/main/docs/TextGuide.md) owns the text conventions
and the line-shaped inputs.

## License

MIT © 2026 Kewin Kupilas.
