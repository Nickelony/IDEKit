# Fuzzy matching guide

`Nickelony.Toolkit.FuzzyMatching` scores text against a query for any list that filters as the user types. `FuzzyMatcher` is the
subsequence matcher scored like VS Code's Quick Open, `WordMatcher` is the word matcher of its Command Palette, and
`ApproximateMatcher` finds a query that has a typo, and `NameSuggester` names the closest known name to a mistyped
one. The package references nothing, and the [quick pick](QuickPickGuide.md) builds its filter modes on it.

## Score a list

A host constructs the matcher when the query changes and scores every candidate with it, because the constructor
prepares the query once:

```csharp
using Nickelony.Toolkit.FuzzyMatching;

var matcher = new FuzzyMatcher("fmtdoc");

int score = matcher.Score("Format Document");                   // positive; 0 means no match
bool matched = matcher.TryMatch("Format Document", null, out FuzzyMatch match);

foreach (MatchRange range in match.LabelRanges)                  // F, m, t and "Doc": draw them bold
    Highlight(range.Offset, range.Length);
```

- **A score of `0` means no match.** `Score` returns a positive number for a match, and the number has no unit, so
  it ranks candidates and is not a percentage. An empty query, or one of whitespace, matches nothing, and `IsEmpty`
  tells a host to show every candidate instead.
- **`Score` allocates nothing for a candidate of ordinary length.** `Score(label, description, out kind, out extent)`
  reports the `FuzzyMatchKind` and the span from the first to the last matched character of the label and of the
  description, which the tie-break below needs, without building ranges; a host that needs only one of them writes
  `out _` for the other. `TryMatch` builds the ranges to highlight and carries the kind in `FuzzyMatch.Kind`, so a
  host calls it for the candidates it shows and `Score` for the rest.
- **A matcher is immutable and safe to call from several threads.**
- **The matcher only scores.** It orders nothing, so a caller compares the kind first and the score second. A tie
  between equal scores breaks as VS Code breaks it: by the compactness of the match, the length of the label, a match
  in the label, the distance of the match, the length of the text, and the label that sorts first, ignoring case.
  `FuzzyCandidateComparer<T>` applies that order to a list of any type, given a function that reads a
  `FuzzyCandidate` (the texts, the score, the kind and the extent) from an item, and takes an optional tie-breaker of
  the host that runs between the score and the other rules.
- **A host can bring its own matcher.** `IFuzzyMatcher` is what the quick pick asks of a matcher, and `FuzzyMatcher`
  implements it. A host-written matcher builds its `FuzzyMatch` and `FuzzyMatchExtent` with their public constructors.
  Members added to `IFuzzyMatcher` after 1.0 arrive as default interface members, so a matcher keeps compiling.
- **Ranges cut a text into runs.** `HighlightSplitter.Split` cuts a text into `HighlightRun` values, plain and
  highlighted, at the ranges of a match, clamps a range that runs past the text and never splits a surrogate pair.
  The quick pick draws its rows with it, and a host that draws its own list calls it too.

## What matches

- **A match is a subsequence.** The characters of the query appear in the candidate in order, compared ordinally
  and without regard to case.
- **Whitespace splits the query into pieces that must all match.** The scores add and the matched ranges merge. A
  piece in double quotes must match as one contiguous run, the characters `*`, `…` and `"` are dropped, and `/` and
  `\` are equal.
- **The label is the primary text and the description is the secondary text.**
  - In `FuzzyMatchMode.Text` the description joins the label directly when the label alone does not match.
  - In `FuzzyMatchMode.Path` the label is a file name and the description is its folder, and a query without a
    separator prefers the file name.
- **A candidate that lacks the query in order is rejected in one pass.** The matrix of a pair is built only for a
  candidate that holds the query as a subsequence.
- **A pair whose lengths multiply past a bound never matches.** The bound is stated on the remarks of `FuzzyMatcher`,
  and a candidate of ordinary length stays far below it.

## What a score rewards

A match scores a point per matched character. It earns a bonus for a character at the start of the candidate, a
character at a word start (after a space or one of `/ \ _ - . ' " :`), an upper-case letter that begins a run, a
character that continues a run, and a character whose case equals the query's. So `uie` finds `IUiDispatcher` and
`xhr` finds `XMLHttpRequest`.

A match falls into one `FuzzyMatchKind`, from a match that needs the description up to a label that starts
with the query and, in `FuzzyMatchMode.Path`, a query equal to the whole path. For a query of one piece, the
kinds rank the matches in that order.

A piece adds no band for a match that needs the description, one band for a match in the label, and twice that
for a match at the start of the label. The kind classifies the sum of the bands of every piece, as the scorer
of VS Code sums them, so a query of several pieces reaches `LabelPrefix` when its summed bands do, as when two
pieces each match inside the label. A score alone does not keep the kinds apart, because a long match of a
description can outscore a short match of a label, so a host that ranks matches compares the kind first and
the score second.

The scores follow the fuzzy scorer of VS Code, so a host that lists files or symbols ranks them the way that
editor does. The remarks of `FuzzyMatcher` name the differences: how a description joins the label, the
trailing `#` that the query keeps, the comparison of one UTF-16 unit at a time, and the bound on a pair.

## Match words

`WordMatcher.TryMatch` matches a query against the words of a text as the command palette of VS Code does, and
returns the matched characters as ranges. A match is the first of three forms that holds, all ignoring case:

1. The query is a prefix of the text.
2. The first character of the query matches the start of a word, and each later character matches the next
   character of the text or the start of a later word. A word start is the first character of the text, a
   space or a tab, or the character after a space or a tab.
3. The query is a contiguous substring of the text.

The search for word starts backtracks, so a step budget bounds it. A text that exhausts the budget has no
word-start match, and the substring form can still match it. A query longer than the cap that the
`WordMatcher` remarks name skips the word-start form, because that search recurses once per query character. Such a query matches
only as a prefix or a substring. A call that finds no match allocates nothing for a query and a text of up to 256
characters each, so a host can try every candidate on every keystroke. A longer query or text rents its buffers from
the shared array pool, which reuses them across calls.

## Match a query with a typo

`FuzzyMatcher` and `WordMatcher` need every character of the query to appear in the candidate, so a mistyped
or an extra character in the query finds nothing. `ApproximateMatcher.Find` instead returns the best approximate
occurrence of the query inside the text, with its distance and the range it covers, and the host decides how far
off an occurrence may be:

```csharp
ApproximateMatch best = ApproximateMatcher.Find("lexel", "level map", StringComparison.OrdinalIgnoreCase);

bool close = best.Distance < 2;                                  // true: one substitution
MatchRange where = best.Range;                                   // offset 0, length 5: "level"
```

- **The distance counts edits.** Substituting a character, deleting one from the text and inserting one of the
  query each cost 1.
- **Where the occurrence starts matters.** A start at the beginning of the text or right after a whitespace
  character is free, and a start after any other character costs 1, so `map` in `level map` is at distance 0 and
  `ap` is at distance 1.
- **The text after the occurrence is free.** `lev` in `level map` is at distance 0.
- **The best occurrence always exists.** `Find` never reports "no match": a query with nothing in common with the
  text is at a distance of about its length, so the host compares the distance with its threshold.
- **An empty query or an empty text has a fixed result.** An empty query is at distance 0, and an empty text is at
  the length of the query, both with an empty range at offset 0.
- **A range can be empty.** It is empty at offset 0 when no occurrence costs less than the length of the query, so
  the distance is that length, and a host that highlights the range paints nothing for it. An empty query returns
  `default(ApproximateMatch)`, so that value does not mean no match.
- **The first end wins.** Where several end positions share the lowest distance, the earliest is the end of the
  range, so `ab` in `ab ab` is the first word.
- **The last start wins.** Where several alignments that end there share the distance, the range starts at the
  latest start, which is the shortest range. `abc` in `aabc` is at distance 1 as the range `abc`, not as `aabc`
  with its first character deleted.
- **The case choice is the host's.** `Find` takes `StringComparison.Ordinal` or
  `StringComparison.OrdinalIgnoreCase` and throws for any other value, so the result never depends on the culture of
  the thread.
  - Both compare one UTF-16 unit at a time, and `OrdinalIgnoreCase` agrees with `string.Equals` for every pair of
    units that are not surrogates.
  - A character outside the Basic Multilingual Plane, such as a Deseret letter, matches only in its exact case.
- **A range counts UTF-16 units.** It can end between the halves of a surrogate pair.
- **The search takes time proportional to the product of the two lengths.** Its memory is proportional to the query,
  and it allocates nothing for a query of ordinary length. A host that searches a very long text with a very long
  query pays for that product.

## Suggest a known name

`ApproximateMatcher` looks for a query inside a longer text. `NameSuggester` answers a different question: which name of
a known set is closest to what the user typed, as for an unknown setting key, command-line switch or command id.

```csharp
string[] known = ["--verbose", "--version", "--quiet"];

if (NameSuggester.TryFindNearest("--qiuet", known, StringComparison.Ordinal, out string? nearest))
    Console.WriteLine($"Did you mean {nearest}?");                // --quiet

IReadOnlyList<NameSuggestion> options = NameSuggester.Suggest("--verson", known, StringComparison.Ordinal);
// --version at distance 1, then --verbose at distance 3
```

- **`TryFindNearest` answers only when one name is clearly nearest.** It returns `false` when no name is within the
  bound, and when two or more share the lowest distance, so a host does not guess between them. An empty input
  matches nothing.
- **`Suggest` lists the names to offer.** It returns each name within the bound as a `NameSuggestion`, ordered by
  distance and then by the order of the candidates, and cuts the list to `maxSuggestions`, which is `3` unless the host
  passes another.
- **The bound defaults from the length of the input.** `GetDefaultMaxDistance` is `1` for an input of two or three
  characters, `2` for four to seven and `3` from eight on, and it stays below the length, so an input of one
  character matches only an equal name. A host that wants another bound passes `maxDistance`.
- **A name listed twice counts once.** Names that are equal under the comparison are one name, and the first of them
  is the one that is returned or listed, so under `StringComparison.OrdinalIgnoreCase` `Verbose` and `VERBOSE` are
  one name that never ties with itself.
- **The case choice is the host's.** Both methods take `StringComparison.Ordinal` or
  `StringComparison.OrdinalIgnoreCase` and throw for any other value, as `Find` does.

Both methods measure with `EditDistanceCalculator.TryCalculate`, which a host can call for a pair of its own:

```csharp
bool within = EditDistanceCalculator.TryCalculate("tset", "test", 1, StringComparison.Ordinal, out int edits);   // true, 1
```

- **The distance is the optimal string alignment distance.** An insertion, a deletion, a substitution and the swap
  of two neighboring characters each cost 1, so `tset` is one edit from `test`, where the Levenshtein distance counts
  two. No substring is edited twice, so `ca` to `abc` costs 3.
- **The method answers within a bound.** It returns `false`, with `0` as the distance, when the distance is larger than
  `maxDistance`, and it stops as soon as no alignment can stay within it. A bound of `0` asks whether the strings
  are equal, and a bound beyond the longer length changes nothing.
- **The strings compare as a whole, one UTF-16 unit at a time.** Case folds as in `Find`, so a swap of the two halves
  of a surrogate pair counts as one swap of units. `OrdinalIgnoreCase` folds each unit on its own, so two characters
  above the Basic Multilingual Plane that differ only in case, such as U+10400 and U+10428, are one substitution
  apart, although `string.Equals` reports them as equal.
- **The calculation takes time proportional to the length times the bound.** It allocates nothing for a string of
  ordinary length, and the calculator is safe to call from several threads.
