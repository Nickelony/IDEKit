# Nickelony.Toolkit.Theming

**A catalog of named themes** for any application: it resolves a theme of a type of your own by name or alias, with a configured default and a deterministic order.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Theming.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Theming)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references nothing, so a host with no editor and no UI toolkit takes it as it is. `Nickelony.Toolkit.Theming.Wpf` and `Nickelony.Toolkit.Theming.Avalonia` are the engine halves for the lookless controls and hold no catalog.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Theming --prerelease
```

```csharp
using Nickelony.Toolkit.Theming;

var catalog = new ThemeCatalog<AppTheme>(
    themes,
    defaultThemeName: "Dark",
    new ThemeCatalogHooks<AppTheme>(theme => theme.Name, theme => theme.Aliases));

AppTheme dark = catalog.GetThemeOrDefault("night");              // an alias; an unknown name returns DefaultTheme
bool found = catalog.TryGetTheme("Solarized", out AppTheme? solarized);
```

## Remarks

- **Names compare ordinally and ignore case.** A name or alias is trimmed first, a blank name drops the theme, and the catalog offers no comparer option.
- **The default comes first.** `Themes` lists the default theme, then the rest ordered by name, so a host that shows display names sorts them itself.
- **A duplicate name resolves to the first ordered theme.** Duplicates are kept, so keeping names unique is the host's job.
- **The catalog is immutable**, so any thread may read it.

## License

MIT © 2018-2026 Kewin Kupilas.
