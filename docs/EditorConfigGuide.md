# EditorConfig guide

`Nickelony.Toolkit.EditorConfig` reads the `.editorconfig` settings of a file as typed values: the indentation, the line
terminator, the charset, the final newline and the trailing whitespace. This guide owns the rules of the reader and how
its tests relate to the official core test suite.

The package references `Nickelony.Toolkit.TextFiles` for `LineTerminator`, and nothing else. The
reader depends on no file-system abstraction: it opens the `.editorconfig` files with `System.IO` when
`EditorConfigReader.Read` is called and caches nothing, so a host that reads many files of one tree keeps the result per
folder itself.

## Reading a file

```csharp
EditorConfigSettings settings = EditorConfigReader.Read(path);

if (settings.IndentStyle is IndentStyle.Tabs)
    Console.WriteLine($"Tabs, {settings.TabWidth ?? 4} columns wide.");
```

The reader finds `.editorconfig` in the folder of the file and in each folder above it, up to the first file whose
preamble sets `root = true`, and applies the files from the farthest to the nearest and the sections of a file from top
to bottom, so a nearer file and a later section win. The file itself need not exist.

- A line is a comment only when it starts with `#` or `;`. A marker later in a line is text, and a backslash before it
  stays in the value.
- A line splits at its first `=`, and a `:` separates nothing.
- A key is case-insensitive, and so are the values of the seven settings and the word `unset`. The glob of a section
  is case-sensitive, with the one exception that the first row of the table below names.
- A property that a section sets to `unset` removes the values of the earlier sections and files, and it counts as set,
  so the defaults that a missing property gets do not apply: with `indent_size = unset`, tabs give no indent size.
- An `indent_size` of `tab`, or tabs with no `indent_size`, take the `tab_width`, and a missing `tab_width` takes a
  numeric `indent_size`.
- A glob with a `/` outside a set is relative to the folder of its file, and a leading `/` changes nothing. A glob
  without one matches at any depth. Backslash is no separator: it escapes the next character in a glob and is a
  character of a name on Linux and macOS.
- `**` matches any run, and `/**/`, or `**/` at the start, also matches no folder, so `d/**/z.c` matches `d/z.c` and `**/obj/**` matches `obj/a.cs` at the top level.
- `{3..120}` matches an integer of the range without a leading zero, and a range that does not rise, such as `{3..1}`,
  is literal text, as is a brace pair with no comma.
- `charset` gives a `CharsetKind` that keeps the names of the specification: `latin1` is ISO 8859-1 (code page 28591)
  and not Windows-1252, `utf-8` has no byte-order mark, and `utf-8-bom` has one. The specification names only the byte
  order of `utf-16be` and `utf-16le`, so a writer that honors them keeps the byte-order mark that the file has and
  writes one for a file it creates.

## Conformance

The tests of the reader follow the behavior of the official `editorconfig-core-test` suite and the specification it
serves: `EditorConfigGlobConformanceTests` holds the glob cases (stars, question marks, sets, braces, numeric ranges,
anchoring and escapes), and `EditorConfigReaderConformanceTests` holds the parser, root, precedence, `unset`, default
and case cases. The suite is licensed under BSD-2-Clause, and the repository copies none of its files: each case is
written from the documented behavior, and a row states what it checks.

Each case passes, except the differences below. They are deliberate, and each has a reason.

| Difference | Reason |
| --- | --- |
| A glob ignores case in a folder whose file system ignores it, as on Windows. The suite matches case-sensitively. | A path on such a file system names the same file in any spelling, so a section must apply to it in any spelling. |
| The reader exposes the seven settings of `EditorConfigSettings` and no other key. | The type is typed. The cases that print a custom key are checked against the parser and the glob instead. |
| `indent_size = tab` with no known tab width, and `unset`, give `null`, where the suite prints the word. | `null` is the typed form of "the editor decides". |
| A value that a known property does not define gives `null`. | The specification asks a plugin to ignore an invalid value. |
| A set accepts ranges such as `[d-g]`, and a malformed set, such as `[z-a]` or `[!]`, matches no path. | The suite expects ranges, though the text of the specification calls the characters of a set literal, and it leaves a malformed set undefined. |
| `{3..3}` is literal text, and an endpoint may have a sign or a leading zero. | The specification requires the first number to be below the second and says nothing of signs and zeros. |
| No length limit applies to a key or a value, and none to a glob either, but a glob of about a thousand characters is too large for the engine that matches in linear time, so it matches with a one-second limit per path and applies to no path that exceeds it. | The specification fixes only the lengths a core must accept. |
| The cases of the suite that run an older version of a core are not run. | The reader has no version option and follows the current behavior. |
| A file that cannot be read counts as absent. | A host opens the file that an unreadable `.editorconfig` describes. |
