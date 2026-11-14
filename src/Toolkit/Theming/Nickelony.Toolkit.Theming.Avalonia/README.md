# Nickelony.Toolkit.Theming.Avalonia

**What the lookless Avalonia controls and the drawn surfaces of the Toolkit share:** the warning that names the theme to include when a control has no template, the HighContrast theme variant that follows the contrast preference of the platform, a source that resolves a theme resource for an object that is no element, and the preference of the user for animation.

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

`Resolve` returns `ThemeVariantResolver.HighContrast` when the platform reports a high-contrast preference and the variant you asked for otherwise. To follow a change while the application runs, call `ThemeVariantResolver.Follow(application, ThemeVariant.Light)` once instead: it assigns the variant now and again on every change of the preference until the returned subscription is disposed.

A renderer or a margin reads a brush of the theme through the control it draws on, and redraws when the theme changes:

```csharp
var source = new ThemeResourceSource<IBrush>(textView, "FindMatchRendererMatchBrush", fallback: Brushes.Gold);

source.Changed += (_, _) => textView.InvalidateLayer(KnownLayer.Background);

// In the draw call: source.Value, with no resource lookup.
```

An animation starts only when the user wants motion, and jumps to its end value otherwise:

```csharp
if (MotionPreference.AreAnimationsEnabled)
    StartFade();
else
    ShowFinalFrame();
```

## Remarks

- **Avalonia exposes no setting for animation.** `MotionPreference` reads the system setting on Windows and answers `true` elsewhere until you set `MotionPreference.AreAnimationsEnabledOverride`. The event is static, so unsubscribe when the owner goes away.
- **A template that lacks a part leaves the behavior of that part off.** `MissingTemplateReporter.ReportMissingPart` is the call for a part of your own control; the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md#include-a-theme) says which missing parts log.
- **A lookless control without its theme logs one warning for its type.** The message names the `avares://` address to add to the styles of the application, because an Avalonia control that finds no theme draws nothing and says nothing.
- **The HighContrast variant inherits Dark.** A theme dictionary that lacks a key in its `HighContrast` entry falls back to the `Dark` entry.
- **The source resolves the key through an element of the tree.** A switch of the theme variant and an override in the resources of an ancestor or of the application reach it, and `Value` is the fallback until the element is attached and while no resource of the type answers. The element reaches the source weakly, so a source that nothing references is collected.
- **The package ships no theme and no key.** Each package that holds a lookless control ships its own.

The [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) owns what a host includes and overrides.

## License

MIT © 2018-2026 Kewin Kupilas.
