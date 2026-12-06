# TextMate guide

`Nickelony.CodeKit.TextMate.Wpf` (WPF) and `Nickelony.CodeKit.TextMate.Avalonia` (Avalonia) add TextMate
syntax highlighting to an editor for a host. Both are a thin layer over TextMateSharp: the package ships no
tokenizer, no grammar data, and no host-specific concepts. A host supplies the token theme and the grammar.

The wiring is the same in either binding; the engine-specific lines sit behind `#if AVALONIA` in the
shared sources. The tier model is in the [editor binding guide](EditorBindingGuide.md), and the shared-source
rules are in the [editor sharing guide](EditorSharingGuide.md). A runnable sample of the session wiring is
[`TextMateHighlighter`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Highlighting/TextMateHighlighter.cs).

## The pieces

The neutral package `Nickelony.CodeKit.TextMate` holds the token theme model and the scope-ranking rule
engine: `TextMateTokenTheme` and `TextMateTokenThemeRule` declare a theme, and `TextMateScopeResolver`
ranks its rules and returns a `TokenStyle`, an `ArgbColor` with font traits. It references only
`Nickelony.Toolkit.ColorSpaces` and the logging abstractions, so a host with another UI toolkit converts the style itself.
Each binding declares its own types in the one namespace that names it.

- A colorizer translates TextMate tokenization into the engine's visual-line runs and applies
  each resolved style through the base binding's `TextRunStyleApplier`.
- An incremental document line-list adapter feeds the tokenizer, and a session composes the line list, the
  model, the resolver, and the colorizer for one view.
- A theme style resolver wraps the neutral scope resolver and converts its result to `TextRunStyle` values
  (a brush and text decorations) from the base binding's `Rendering` namespace.

A host with a Visual Studio Code theme file reads it with `ColorThemeReader` of
`Nickelony.CodeKit.ColorThemes`, which returns the `TextMateTokenTheme` and the other colors of the theme. The
[theming guide](ThemingGuide.md#import-a-visual-studio-code-theme) owns the import.

The file tree and the generated API reference are the inventory.

The binding packages bring the TextMateSharp core runtime on top of the base binding, so a host that does not
use TextMate highlighting never receives TextMateSharp. Hosts supply grammar data themselves (for example
through the `TextMateSharp.Grammars` package), so the bundled grammar set is not forced on a host that
provides its own.

## Grammars from files

`TextMateGrammarReader.ReadFile` reads a `.tmLanguage.json` file, such as the one that a Visual Studio Code extension
ships, into the `IGrammar` that `TextMateHighlightingSession.Start` takes, so a host adds a language with a grammar file
and no grammar package. The path comes from a `LanguageDefinition` of `Nickelony.CodeKit.Editor`, which reads the manifest
of the extension (see [languages by file name](EditorGuide.md#languages-by-file-name)):

```csharp
TextMateGrammarReadResult read = TextMateGrammarReader.ReadFile(language.GrammarPath!);

if (read.Succeeded)
{
	var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, read.Grammar, theme);
}
else
{
	logger.LogWarning(read.Exception, "{Message}", read.Message);
}
```

- **A grammar is read once.** It is immutable, so a host shares one between the editors of its language.
- **There is no async form.** The loader of TextMateSharp reads a grammar only synchronously, so a host that reads
  a large grammar file off the UI thread wraps the call itself; `ColorThemeReader.ReadFileAsync` is the one reader
  with an asynchronous form.
- **A grammar that includes another file colors only its own scopes.** The reader resolves no included scope.
- **A file that fails is a result, not an exception.** A grammar a user dropped in may be missing, unreadable or no
  grammar, so `ReadFile` returns a `TextMateGrammarReadResult` whose `Succeeded` tells whether `Grammar` is set, and
  whose `Message` and `Exception` say why not: `FileNotFoundException` for a missing file, `IOException` or
  `UnauthorizedAccessException` for a file that cannot be read, and `InvalidDataException` for a file that holds no
  grammar or that the loader cannot read (a loader failure is its inner exception). A blank path still throws
  `ArgumentException`.

## Session lifecycle

`TextMateHighlightingSession.Start(view, grammar, theme)` creates the line list, model, resolver, and
colorizer for one view and the document it renders, starts tokenization, and inserts the colorizer first
among the view's `LineTransformers`. The syntax colors are the bottom layer, so semantic tokens or any other
transformer paints over them no matter when it was added. The optional logger reaches the style resolver.

Setting `session.Theme` recolors the view without tokenizing the document again. The session does not
follow a document swap, so a host starts a new session for a new document. The session keeps the
TextMateSharp model and the line list internal, and disposing the session tears them down in the safe
order and removes the colorizer from the view.

```csharp
TextMateHighlightingSession session = TextMateHighlightingSession.Start(
	editor.TextArea.TextView,
	grammar,
	theme,
	logger);

session.Theme = darkTheme;

session.Dispose();
```

Lines render with the base style until the model's background tokenizer completes them, and token-change
notifications then coalesce into a single queued redraw scoped to the changed lines.

`GetLineNumbersInsideStrings` names the lines that begin inside a string of the grammar, as the one-based numbers that
`IndentationConversionOptions.LiteralLineNumbers` and `SavePassOptions.LiteralLineNumbers` take, so a conversion of the
indentation and the trim before a save leave the text of a multi-line string as it is:

- A line begins inside a string when its first token carries a scope that starts with `string.`, `markup.fenced_code`,
  `markup.raw` or `meta.fstring`. A grammar scopes its verbatim, raw and heredoc strings, template literals, docstrings
  and long strings that way, and the set errs towards a line kept.
- The result is `null` while the tokenizer has not reached every line of the document as it stands, and after disposal.
- A literal that the grammar scopes otherwise, such as a preformatted element of HTML, needs a set that the host builds.

## Selectors

Selectors support comma-separated alternatives and space-separated descendant chains (for example
`source.lua keyword.control`), including the `>` child combinator (`source.lua > keyword.control`), which
requires the scope named before the `>` to directly enclose the scope named after it.

A selector part matches a token scope when the scope equals it or extends it with a dot-separated suffix. The
rightmost part of a chain matches the innermost scope of the matched path, and the remaining parts match
enclosing scopes in order, skipping scopes that do not match them. A `>` without a scope name on each side is a
misplaced child combinator.

The TextMate exclusion (`-`), wildcard (`*`), priority (`L:`), and parenthesized group operators belong to
injection selectors; a selector that uses them never matches in theme data and is reported through the
resolver logger, as is a misplaced child combinator.

## Style resolution

`TextMateScopeResolver` resolves styles one scope push at a time, the way VS Code does. `TextMateTokenThemeRule`
owns the theme value conventions: the color forms, the `fontStyle` reset, and the defaults rule. A foreground
is read as a hexadecimal color only; a color name is reported as invalid, because the neutral package parses
no toolkit color.

- Each push anchors the rightmost selector part at one scope of the token's scope stack, and the most specific
  matching rule of the push overrides the accumulated attributes with the properties it sets.
- A parent-scoped rule falls back to the theme's bare rules for the properties it omits, the way VS Code bakes
  their values into the rule when it parses the theme.
- A property that no rule of a push sets falls back to the shallower pushes, then to the theme defaults.
- The ranking follows VS Code's token-theme ordering (TextMate's "Ranking Matches"): a deeper scope wins, then a
  longer parent scope name compared from the deepest parent toward the root, then a higher parent part count.
  Child combinator parts are skipped in the name comparison but still count.
- Rules that repeat the same selector merge, and a later rule overwrites each property it sets.
- Distinct rules of equal specificity resolve in selector order, the order VS Code's theme parser sorts them
  in, not in the order the theme declares them.
- Invalid colors, unsupported selectors, misplaced child combinators, unrecognized traits, and `null` rules are
  ignored and reported as warnings. Rule backgrounds are not supported and are ignored without a warning.

A host declares a theme as a list of rules, and the resolver turns a scope sequence into a style:

```csharp
using Nickelony.CodeKit.TextMate;

var theme = new TextMateTokenTheme
{
    Rules =
    [
        // A rule without a scope sets the default of every token.
        new TextMateTokenThemeRule { Foreground = "#D4D4D4" },
        new TextMateTokenThemeRule { Scope = "comment", Foreground = "#6A9955", FontStyle = "italic" },
        new TextMateTokenThemeRule { Scope = "keyword.control, storage", Foreground = "#C586C0" },
    ],
};

var resolver = new TextMateScopeResolver(theme);

// The comment rule matches the last scope, so the style is italic with the foreground of that rule.
TokenStyle style = resolver.Resolve(["source.lua", "comment.line.double-dash.lua"]);
```

`TextMateHighlightingSession.Start` takes the same theme and builds its own resolver, so a host calls `Resolve`
itself only to convert styles for another toolkit.

The resolver ranks matches itself rather than delegating to `TextMateSharp.Themes`. A rule that matches a
deeper scope wins over a rule that matches only an enclosing scope. The internal style resolver of each
binding converts the result once per distinct style, so two scope sequences that resolve alike share one
brush and one decoration collection.

## Thread affinity

A session is created and its theme is set on the UI thread that owns the text view, and token-change redraws
marshal to it. A session disposed on another thread posts the removal of its colorizer to that thread. The line list is
safe to read from the tokenizer thread, and the resolved-style cache is synchronized.

## Logging

`TextMateScopeResolver` and `TextMateHighlightingSession.Start` accept an optional
`Microsoft.Extensions.Logging.ILogger` and default to `NullLogger` when none is supplied, so hosts control
where malformed theme data is logged.

Invalid foreground colors, unsupported selectors, unrecognized font style traits, misplaced child combinators,
and null theme rules are reported as warnings. Event ids follow the [log event
ids](ArchitectureGuide.md#log-event-ids) registry.

## Design notes

- The document line-list adapter keeps a full snapshot of line texts so the tokenizer thread can read the
  document without touching the UI-thread document; a large document pays for one extra copy of its text.
  The remarks of the internal line list own the snapshot's locking, invalidation, and line-count rules.
- The colorizer never tokenizes from the paint path, because TextMateSharp's tokenizer is not
  safe to drive from two threads at once.
