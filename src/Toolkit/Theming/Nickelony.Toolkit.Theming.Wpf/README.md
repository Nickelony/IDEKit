# Nickelony.Toolkit.Theming.Wpf

**What the drawn surfaces of the Toolkit share in WPF:** a source that resolves a theme resource for an object that is no element, caches it, and raises one event when a switch of the theme variant or an override changes it, and the preference of the user for animation.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Theming.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Theming.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It references no other package and targets `net8.0-windows`. The packages with a drawn surface reference it, so a host takes it directly only to read a theme resource in a renderer or a margin of its own.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Theming.Wpf --prerelease
```

A renderer reads its brush through the text view it draws on, and redraws when the theme changes:

```csharp
using Nickelony.Toolkit.Theming.Wpf;

var source = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.FindMatchRendererMatchBrush, fallback: Brushes.Gold);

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

- **`MotionPreference` reads `SystemParameters.ClientAreaAnimation`.** `MotionPreference.Changed` is static, so unsubscribe when the owner goes away.
- **The source resolves the key through an element of the tree.** A merged dictionary, an override in the resources of an ancestor and an override in the resources of the application all reach it, and `Value` is the fallback while no resource of the type answers.
- **The element holds the source weakly.** A source that nothing references is collected, so it needs no cleanup.
- **A template that lacks a part leaves the behavior of that part off.** `MissingTemplateReporter.ReportMissingPart` is the call for a part of your own control; the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md#include-a-theme) says which missing parts write a trace warning.
- **The package ships no theme and no key.** Each package that holds a lookless control or a drawn surface ships its own.

The [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) owns what a host includes and overrides.

## License

MIT © 2018-2026 Kewin Kupilas.
