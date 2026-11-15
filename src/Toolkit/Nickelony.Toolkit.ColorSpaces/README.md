# Nickelony.Toolkit.ColorSpaces

**A color value for any application**: eight-bit alpha, red, green and blue channels with hexadecimal parsing, luma and blending, independent of any UI toolkit.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.ColorSpaces.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.ColorSpaces)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references nothing, so a theme, an option record or a syntax highlighter can hold a color without taking a WPF or Avalonia type. A binding converts the value to the color type of its toolkit where it builds a brush.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.ColorSpaces --prerelease
```

```csharp
using Nickelony.Toolkit.ColorSpaces;

bool parsed = ArgbColor.TryParse("#80FF8800", out ArgbColor orange);   // alpha first, as in WPF and Avalonia

ArgbColor midpoint = ArgbColor.Blend(ArgbColor.Black, ArgbColor.White, 0.5);   // 128, 128, 128, fully opaque
bool isDark = ArgbColor.FromRgb(0x1E, 0x1E, 0x1E).GetLuma() < 0.5;          // true
```

## Remarks

- **`TryParse` reads hexadecimal only.** It accepts `#RGB`, `#ARGB`, `#RRGGBB` and `#AARRGGBB` with digits of either case, and an omitted alpha is fully opaque. Color names and `rgb(...)` functions are the host's to parse.
- **`Blend` rejects a ratio outside 0 to 1** with an `ArgumentOutOfRangeException`, because an extrapolated channel would wrap when it is cast to a byte.
- **The value is a `readonly record struct`**, so equality compares the four channels.

## License

MIT © 2018-2026 Kewin Kupilas.
