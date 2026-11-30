# Nickelony.Toolkit.EditorConfig

**The `.editorconfig` settings of a file**, read by the specification with no dependency beyond
`Nickelony.Toolkit.TextFiles`: the indentation, line ending, charset, final-newline and trailing-whitespace settings
that the `.editorconfig` files above a file give it, as typed values.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.EditorConfig.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.EditorConfig)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A script editor, a formatter or a save pass needs to know whether a file takes tabs or spaces, which line terminator it
ends with and whether it trims trailing whitespace. The reader walks up from the file, applies each section that matches
and gives the answer as `IndentStyle`, `LineTerminatorStyle`, `CharsetKind` and numbers, with `null` where no file sets
a value. It has no file-system abstraction and caches nothing.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.EditorConfig --prerelease
```

```csharp
using Nickelony.Toolkit.EditorConfig;

EditorConfigSettings settings = EditorConfigReader.Read(path);

// settings.IndentStyle, IndentSize, TabWidth, EndOfLine, Charset, InsertFinalNewline and
// TrimTrailingWhitespace are null where no file sets them.
```

The reader walks up from the folder of the file to the first file with `root = true`, and it applies the files from the
farthest to the nearest, so a nearer file wins. The
[editorconfig guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorConfigGuide.md) owns the rules of the
glob syntax and of the lookup, and the deliberate differences from the official test suite.

## License

MIT © 2018-2026 Kewin Kupilas.
