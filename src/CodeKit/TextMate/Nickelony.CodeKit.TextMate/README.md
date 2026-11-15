# Nickelony.CodeKit.TextMate

**The engine-neutral TextMate theme model and scope-ranking rule engine**: a token theme made of selector rules, and a
resolver that turns a token's scope stack into a color and font traits the way VS Code ranks theme rules.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.TextMate.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.TextMate)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The `Nickelony.CodeKit.TextMate.Wpf` and `Nickelony.CodeKit.TextMate.Avalonia` convert the result to WPF and Avalonia
brushes and text decorations, and a host can do the same for its own toolkit. The package depends on
`Nickelony.Toolkit.ColorSpaces` and `Microsoft.Extensions.Logging.Abstractions`; it ships no tokenizer and no grammar data.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.TextMate --prerelease
```

```csharp
using Nickelony.CodeKit.TextMate;

var theme = new TextMateTokenTheme
{
    Rules =
    [
        new TextMateTokenThemeRule { Scope = "keyword, storage", Foreground = "#CC99CC", FontStyle = "bold" },
        new TextMateTokenThemeRule { Scope = "comment", Foreground = "#6A9955", FontStyle = "italic" },
    ],
};

var resolver = new TextMateScopeResolver(theme);

// The scope stack of a token runs from the root scope to the innermost scope.
TextMateTokenStyle style = resolver.Resolve(["source.lua", "keyword.control.lua"]);

// style.Foreground is the opaque color #CC99CC and style.IsBold is true.
```

## Remarks

- The ranking, selector, and color rules are documented on `TextMateScopeResolver` and
  `TextMateTokenThemeRule`. A malformed color, an unsupported selector, and an unrecognized font style trait
  are reported through the optional `ILogger` and ignored.
- The resolver is safe to share between threads, and it caches the styles it resolved in a bounded cache.
- The [TextMate guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TextMateGuide.md) owns the
  selectors, the style resolution, and the session lifecycle of the bindings.

## License

MIT © 2018-2026 Kewin Kupilas.
