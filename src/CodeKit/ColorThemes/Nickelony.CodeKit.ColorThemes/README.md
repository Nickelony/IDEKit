# Nickelony.CodeKit.ColorThemes

**Import of a Visual Studio Code color theme file**: the editor colors keyed by theme resource key, the TextMate token rules
and the semantic token styles, for any editor engine.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.ColorThemes.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.ColorThemes)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package reads the JSON of a theme file, with its comments, trailing commas and `include`, and returns plain values: the
`TextMateTokenTheme` of `Nickelony.CodeKit.TextMate`, a style set for semantic tokens, and a map from the name of an
editor theme resource key to an `ArgbColor`. It references no UI framework, so a host copies the map into the resources of its
own engine, which `EditorThemeColorApplier` of `Nickelony.CodeKit.Editor.Wpf` and `Nickelony.CodeKit.Editor.Avalonia` does for the
editor surfaces.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.ColorThemes --prerelease
```

```csharp
using Nickelony.CodeKit.TextMate;
using Nickelony.CodeKit.ColorThemes;
using Nickelony.Toolkit.ColorSpaces;

ColorThemeReadResult result = new ColorThemeReader().ReadFile(@"C:\themes\dark_modern.json");

if (!result.Succeeded)
{
    // The issue names the file, which is an included file when the fault lies there, and the line and column.
    Console.WriteLine($"{result.Issue.FilePath}({result.Issue.LineNumber},{result.Issue.ColumnNumber}): {result.Issue.Message}");
    return;
}

ColorTheme theme = result.Theme;

ArgbColor background = theme.EditorColors["EditorSurfaceBackground"]; // always present, whichever keys the file sets
TextMateTokenTheme tokens = theme.TokenTheme;                           // for a TextMate highlighter
bool hasHover = theme.WorkbenchColors.TryGetValue("list.hoverBackground", out ArgbColor hover); // a raw key of the file
TokenStyle function = theme.SemanticTokenStyles.Resolve("function"); // for a ThemeSemanticTokenStyleResolver
```

## Remarks

- **The keys of the editor are always present.** A key that the file leaves out holds the color of the Dark or the Light theme of its
  package, chosen by the kind of the theme, and a high-contrast kind takes the dark or the light colors. The keys of the breadcrumb bar,
  the sticky scroll strip, the popups, the inline decorations and the Markdown renderer are present only when the file describes them,
  and a bar, a menu or a popup is written whole, so a host that maps those surfaces to its own palette keeps its mapping under a theme that does not describe them. The kind is the one the host passes, which is the
  `uiTheme` of a Visual Studio Code extension, else the `type` of the file, else the one the luminance of `editor.background` shows,
  because the light themes of Visual Studio Code have no `type`.
- **A color with an alpha composes over the editor background** where the surface is a text or a stroke, and keeps its alpha where the
  surface is a fill over the text.
- **A key of the file that no editor surface reads** is left out of `EditorColors` and logged once for the read.
- **`WorkbenchColors` holds the raw `colors` of the file.** Every entry that parses as a color is there, keyed by the
  key of Visual Studio Code as the file writes it (`list.hoverBackground`), after the `include` chain is merged, with its
  alpha kept and nothing composed. A host that themes its own shell from the same file reads it; a theme that is
  built by hand has an empty map.
- The [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md#import-a-visual-studio-code-theme) owns the
  mapped keys and how a host applies the map.

## License

MIT © 2018-2026 Kewin Kupilas.
