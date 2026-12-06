# Nickelony.Toolkit.TextFiles

**Strict text-file encoding and line terminators** for any application: a byte-order mark decides the encoding, an
ordered list of no-BOM encodings such as UTF-8 and then an ANSI code page decides the rest, a write reproduces the bytes that
were read for UTF-8, UTF-16 and the Windows code pages, `LineTerminatorStyle` names the line terminator of a text and of a
file, and `LineTerminator` names the one to write, such as the `end_of_line` of an `.editorconfig` file.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.TextFiles.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.TextFiles)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

`StreamReader` detects a byte-order mark and reports the encoding it chose in `CurrentEncoding`, but it does not say
whether a mark was present, and `File.WriteAllText` writes UTF-8 whatever the file held. A script, a map description or
a log in Windows-1252 needs the encoding it had, with or without its mark. The package references nothing, so an
application with no editor can use it as it is.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.TextFiles --prerelease
```

```csharp
using System.Text;
using Nickelony.Toolkit.TextFiles;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // once, during startup

TextEncoding[] noBomEncodings = [TextEncoding.Utf8, TextEncoding.Windows1252];

string text = TextFileCodec.Decode(File.ReadAllBytes(path), noBomEncodings, out TextEncoding encoding, out bool hasBom);

// A file that is not valid UTF-8 decodes as Windows-1252, and the encoding and the mark come back with the text.
File.WriteAllBytes(path, TextFileCodec.Encode(text, encoding, hasBom));
```

## Line terminators

`LineTerminatorDetector` names the terminator a text uses, `LineTerminatorNormalizer` rewrites every terminator to a
line feed, and `TextFileFormat` pairs the encoding, the byte-order mark and the terminator style of a file:

```csharp
LineTerminatorStyle style = LineTerminatorDetector.Detect(text);   // CrLf, Lf, Cr, Mixed or None

var format = new TextFileFormat(encoding, hasBom, style);
```

`Mixed` and `None` describe a text that was read, so the terminator to write, such as the `end_of_line` that
`Nickelony.Toolkit.EditorConfig` reads, is a `LineTerminator`, which holds only `CrLf`, `Lf` and `Cr`; `ToTerminator` of a
style gives it, or `null` for `Mixed` and `None`. `LineTerminatorOperations` holds the scanning rules (`IsTerminator`,
`IsCrLfPair`, `GetTerminatorLength` and `IndexOfTerminator`) that the line maps of an editor share, and a
`LineTerminatorMode` makes them count the Unicode line and paragraph separators too.

The line terminator types live in this package, beside the codec, because `TextFileFormat` holds the detected style and
both describe the text of a file.

## Remarks

The decoding rules are in the remarks of `TextFileCodec` and `TextEncoding`. One rule the types do not state: `TextFileCodec.Decode` does not apply `LooksBinary`, because a zero byte is valid UTF-8, so a caller
that must not show a binary file as text checks it first.

## License

MIT © 2018-2026 Kewin Kupilas.
