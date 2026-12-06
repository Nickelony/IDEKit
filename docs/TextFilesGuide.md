# Text files guide

`Nickelony.Toolkit.TextFiles` reads and writes text files in the encoding they had and tells their line terminators. The
package references nothing, so an application with no editor takes it alone. This guide owns the rules that the
signatures do not carry; the `.editorconfig` reader has its own package and the [editorconfig guide](EditorConfigGuide.md).

## Decoding and encoding

```csharp
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // once, during startup

TextEncoding[] noBomEncodings = [TextEncoding.Utf8, TextEncoding.Windows1252];

string text = TextFileCodec.Decode(File.ReadAllBytes(path), noBomEncodings, out TextEncoding encoding, out bool hasBom);

File.WriteAllBytes(path, TextFileCodec.Encode(text, encoding, hasBom));
```

- A UTF-8 or UTF-16 byte-order mark decides the encoding, whatever the no-BOM encodings are, and an invalid sequence after the
  mark fails the decode.
- Bytes with no mark decode with the first candidate whose strict decoder accepts them, so a file that is not valid
  UTF-8 decodes as the code page that follows UTF-8 in the list.
- Both directions are strict, so for UTF-8, UTF-16 and the Windows code pages a file writes back byte for byte.
- A UTF-32 file is a decode failure, and `LooksBinary` is a check that the caller makes first, because a zero byte is
  valid UTF-8.
- The codec throws its three expected failures: `DecoderFallbackException` for bytes that are not valid text,
  `EncoderFallbackException` for text that the encoding cannot store, and `EncodingUnavailableException` for an encoding
  that the process cannot resolve. A caller that reads or writes files of the user catches all three, or takes the
  result-returning path of `Nickelony.CodeKit.Documents`, where `FileReadResult` and `DocumentOperationFailure` report
  them.
- `IndexOfUnencodable(content, encoding)` returns the index of the first character that `Encode` would refuse, or `-1`.
  A surrogate pair that the encoding cannot store reports its high surrogate. A save that failed on such a character
  turns the index into a line and a column with its own line map, to tell the user which character blocks it. The
  index of an `EncoderFallbackException` is zero for a Windows character that the page leaves undefined, so a caller
  asks `IndexOfUnencodable` and not the exception.

## Line terminators

`LineTerminatorDetector` names the terminator that a text uses as a `LineTerminatorStyle`, and `TextFileFormat` pairs it
with the encoding and the mark of a file. `Mixed` and `None` describe a text that was read, so the terminator to write is
a `LineTerminator`, which holds only `CrLf`, `Lf` and `Cr`; `ToTerminator` of a style gives it, or `null` for `Mixed` and
`None`.
