# Nickelony.Toolkit.TextFiles

**Strict text-file encoding and line terminators** for any application: a byte-order mark decides the encoding, an
ordered list of candidates such as UTF-8 and then an ANSI code page decides the rest, a write reproduces the bytes that
were read for UTF-8, UTF-16 and the Windows code pages, and one enum names the line terminator of a text, of a file and
of an `.editorconfig`.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.TextFiles.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.TextFiles)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

`StreamReader` detects a byte-order mark and reports the encoding it chose in `CurrentEncoding`, but it does not say
whether a mark was present, and `File.WriteAllText` writes UTF-8 whatever the file held. A script, a map description or
a log in Windows-1252 needs the encoding it had, with or without its mark, and an application with no editor takes this
package as it is, because it references nothing.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.TextFiles --prerelease
```

```csharp
using System.Text;
using Nickelony.Toolkit.TextFiles;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // once, during startup

TextEncoding[] candidates = [TextEncoding.Utf8, TextEncoding.Windows1252];

string text = TextFileCodec.Decode(File.ReadAllBytes(path), candidates, out TextEncoding encoding, out bool hasBom);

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

`Mixed` and `None` describe a text that was read, so a setting that names the terminator to write, such as
`EditorConfigSettings.EndOfLine`, rejects them. `LineTerminators` holds the scanning rules (`IsTerminator`,
`IsCrLfPair`, `GetTerminatorLength` and `IndexOfTerminator`) that the line maps of an editor share, and a
`LineTerminatorMode` makes them count the Unicode line and paragraph separators too.

## Reading `.editorconfig`

`EditorConfigReader.Read` gives the indentation, line ending, charset, final-newline and trailing-whitespace
settings that the `.editorconfig` files above a file set for it:

```csharp
EditorConfigSettings settings = EditorConfigReader.Read(path);

// settings.IndentStyle, IndentSize, TabWidth, EndOfLine, Charset, InsertFinalNewline and
// TrimTrailingWhitespace are null where no file sets them.
```

The reader walks up from the directory of the file to the first file with `root = true`, applies the files from the
farthest to the nearest and the sections of each file from top to bottom, and honors `unset`. A section glob follows the
specification: `*`, `**`, `?`, `[set]`, `[!set]`, `{a,b}`, `{1..9}` and the backslash escape. A glob without a `/`
matches a name at any depth, a glob with one is relative to the file that holds it, and the match is case-sensitive.
The reader caches nothing, skips a file it cannot read, applies a section with a malformed set such as `[z-a]` to no
file, and leaves a setting unset when its value is not one the specification defines.

## Remarks

- **A byte-order mark decides first.** UTF-8 and UTF-16 marks win over the candidates, and a UTF-32 mark fails the
  decode.
- **Bytes without a mark decode with the first candidate that accepts them strictly**, so list UTF-8 before a code
  page, and expect a single-byte code page to end the search because it accepts nearly every sequence.
- **`LooksBinary` tells a binary file from text.** A zero byte within the first 8,000 bytes marks a file as binary,
  unless a UTF-16 or UTF-32 mark starts it or a candidate encoding is UTF-16, because UTF-16 text holds zero bytes
  by design. `Decode` does not apply it, since a zero byte is valid UTF-8, so a caller that must not show a binary file
  as text asks first.
- **Both directions are strict.** An invalid sequence throws `DecoderFallbackException`, and a character the encoding
  cannot represent throws `EncoderFallbackException`, so a write never turns a character into `?`.
- **A Windows single-byte code page refuses its undefined bytes.** The runtime would decode such a byte to a control or
  private-use character and encode it back, so the codec refuses it in both directions and a file that decoded always
  encodes again.
- **The package never registers a code-page provider**, because that is process-wide state. `TextEncoding.FromCodePage`
  throws, and a decode or an encode with a preset such as `Windows1252` throws `EncodingUnavailableException` (a
  `NotSupportedException`), when the process cannot resolve the code page. Registering the provider recovers.
- **A stateful encoding can write other bytes than it read.** ISO-2022-JP has several byte sequences for one text, so
  `Encode` writes the shortest one, so a file that held a redundant escape sequence is written without it.
- **`TextEncoding.SupportsBom` says whether a mark exists.** `Encode` and `TextFileCodec.ValidateBom` reject
  `hasBom: true` for any other encoding.
- **The codec leaves line terminators untouched.** The text keeps the terminators it had.
- **`TextFileFormat.EnsureEncodable` checks a format where a host receives it**, so a byte-order mark that the encoding
  cannot write fails there and not at the first save.

## License

MIT © 2018-2026 Kewin Kupilas.
