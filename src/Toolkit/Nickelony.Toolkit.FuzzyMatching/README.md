# Nickelony.Toolkit.FuzzyMatching

**Fuzzy matching and scoring of text** for any caller: a subsequence matcher with the scoring of the quick open of VS Code, the word matcher of its command palette, and an approximate matcher that tolerates a typo.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.FuzzyMatching.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.FuzzyMatching)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references nothing, so a host that ranks a list of names takes it without an editor, a quick pick or a UI toolkit.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.FuzzyMatching --prerelease
```

```csharp
using Nickelony.Toolkit.FuzzyMatching;

var matcher = new FuzzyMatcher("fmtdoc");

int score = matcher.Score("Format Document");                   // positive; 0 means no match
bool matched = matcher.TryMatch("Format Document", null, out FuzzyMatch match);

foreach (MatchRange range in match.LabelRanges)                  // F, m, t and "Doc": draw them bold
    Console.WriteLine($"{range.Offset}, {range.Length}");

bool inWords = WordMatcher.TryMatch("tlc", "Toggle Line Comment", out IReadOnlyList<MatchRange> ranges);
```

`FuzzyMatcher` needs every typed character in the candidate, so a mistyped or an extra character finds nothing. `ApproximateMatcher` always returns the best occurrence, and the caller decides how far off it may be:

```csharp
ApproximateMatch best = ApproximateMatcher.Find("lexel", "level map", StringComparison.OrdinalIgnoreCase);

bool close = best.Distance < 2;                                  // true: one substitution
MatchRange where = best.Range;                                   // offset 0, length 5: "level"
```

## Remarks

- **A matcher is immutable.** It is safe to call from several threads, and `Score` allocates nothing for a candidate of ordinary length, so a host can score every candidate on every keystroke.
- **A match is a subsequence.** The characters of the query appear in the candidate in order, compared ordinally and without regard to case.
- **The matcher only scores.** It orders nothing, so a caller compares `FuzzyMatchKind` first and the score second, or hands the matches to a `FuzzyCandidateComparer<T>`, which also breaks a tie between equal scores.
- **The case choice is the caller's.** `Find` takes `StringComparison.Ordinal` or `StringComparison.OrdinalIgnoreCase` and throws for any other value.

The [fuzzy matching guide](https://github.com/Nickelony/Toolkit/blob/main/docs/FuzzyMatchingGuide.md) owns the scoring rules, the differences from the scorer of VS Code and the cost model of the approximate match.

## License

MIT © 2018-2026 Kewin Kupilas.
