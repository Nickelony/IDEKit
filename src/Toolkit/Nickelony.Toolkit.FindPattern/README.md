# Nickelony.Toolkit.FindPattern

**The find pattern of a find box** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: a find text with its case, whole-word and regular-expression switches becomes one regular expression that treats LF and CRLF text alike, and a replacement takes the case shape of its match.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.FindPattern.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.FindPattern)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The find bar of `Nickelony.CodeKit.Editor` and the search of `Nickelony.Toolkit.FileSearch` both build their expressions here, so one query finds the same text in an editor and in a folder. Both apply the preserve-case rule of `ReplacementCase` too, so one replacement produces the same text in both. A host that matches text for another job can use the package alone, because it references nothing.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.FindPattern --prerelease
```

```csharp
using System.Text.RegularExpressions;
using Nickelony.Toolkit.FindPattern;

string pattern = FindPatternBuilder.Build("foo$", useRegex: true, matchWholeWord: false);
RegexOptions options = FindPatternBuilder.BuildOptions(matchCase: false);

int lines = Regex.Matches("foo\r\nfoo\r\n", pattern, options).Count;   // 2: $ holds before each CRLF

string replaced = ReplacementCase.Apply(matchedText: "Foo", replacement: "bar");   // "Bar"
```

## Remarks

- **Literal text is escaped.** Both find modes share one code path, and an empty find text builds an empty pattern, which the caller treats as no search.
- **A CRLF is one line terminator.** `$` holds before a CRLF, `\n` outside a class matches the whole CRLF, and a match never starts or ends between the CR and the LF.
- **A replacement can take the case of its match.** `ReplacementCase.Apply` gives upper case over an upper-case match, lower case over a lower-case match, and a capital first letter over a match that starts with a capital; any other match leaves the replacement as it is. It uses the invariant culture.
- **The options anchor at each line.** They always hold `RegexOptions.Multiline`, and a case-insensitive search adds `RegexOptions.CultureInvariant`.
- **The rule has limits.** `RegexOptions.NonBacktracking` cannot run the pattern, because it has no lookaround, and `\b` anchors on word characters only.

## License

MIT © 2018-2026 Kewin Kupilas.
