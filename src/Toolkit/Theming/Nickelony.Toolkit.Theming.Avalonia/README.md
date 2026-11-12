# Nickelony.Toolkit.Theming.Avalonia

**What the lookless Avalonia controls of the Toolkit share:** the warning that names the theme to include when a control has no template, and the HighContrast theme variant that follows the contrast preference of the platform.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Theming.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Theming.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on Avalonia and targets `net8.0`. The packages that hold a lookless control reference it, so a host takes it directly only to select the HighContrast variant.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Theming.Avalonia --prerelease
```

```csharp
using Nickelony.Toolkit.Theming.Avalonia;

application.RequestedThemeVariant = ThemeVariantResolver.Resolve(ThemeVariant.Light, application.PlatformSettings);
```

`Resolve` returns `ThemeVariantResolver.HighContrast` when the platform reports a high-contrast preference and the variant you asked for otherwise. Call it again when `PlatformSettings.ColorValuesChanged` is raised to follow a change while the application runs.

## Remarks

- **A lookless control without its theme logs one warning for its type.** The message names the `avares://` address to add to the styles of the application, because an Avalonia control that finds no theme draws nothing and says nothing.
- **The HighContrast variant inherits Dark.** A theme dictionary that lacks a key in its `HighContrast` entry falls back to the `Dark` entry.
- **The package ships no theme and no key.** Each package that holds a lookless control ships its own.

The [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) owns what a host includes and overrides.

## License

MIT © 2026 Kewin Kupilas.
