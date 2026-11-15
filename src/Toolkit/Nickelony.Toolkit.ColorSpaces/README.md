# Nickelony.Toolkit.ColorSpaces

**Colors for any application**: an eight-bit ARGB value with hexadecimal parsing and formatting, luma and blending, the RGB, HSV and HSL models with an alpha channel, and palettes of color slots, independent of any UI toolkit.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.ColorSpaces.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.ColorSpaces)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references nothing, so a theme, an option record or a syntax highlighter can hold a color without taking a WPF or Avalonia type. A binding converts the value to the color type of its toolkit where it builds a brush, and the models are what the color picker of the Toolkit edits.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.ColorSpaces --prerelease
```

```csharp
using Nickelony.Toolkit.ColorSpaces;

bool parsed = ArgbColor.TryParse("#80FF8800", out ArgbColor orange);   // alpha first, as in WPF and Avalonia
string text = orange.ToHex(includeAlpha: false);                        // "#FF8800"

ArgbColor midpoint = ArgbColor.Blend(ArgbColor.Black, ArgbColor.White, 0.5);   // 128, 128, 128, fully opaque
bool isDark = ArgbColor.FromRgb(0x1E, 0x1E, 0x1E).GetLuma() < 0.5;          // true

// An editor holds the color as hue, saturation and value and hands the hue of a gray back when it converts.
HsvColor hsv = RgbColor.FromArgb(orange).ToHsv();
HsvColor gray = new RgbColor(0.5, 0.5, 0.5).ToHsv(achromaticHue: hsv.Hue);   // keeps the hue of the orange

// A light color above 1.0 splits into the color an editor shows and an intensity.
RgbColor bright = new RgbColor(1.6, 0.8, 1.2).SplitIntensity(out double intensity);   // 1, 0.5, 0.75 and 1.6
```

## Remarks

- **`TryParse` reads hexadecimal only.** It accepts `#RGB`, `#ARGB`, `#RRGGBB` and `#AARRGGBB` with digits of either case, and an omitted alpha is fully opaque. An overload reports whether the text carried an alpha, and `ToHex` writes the form that it reads back. Color names and `rgb(...)` functions are the host's to parse.
- **`Blend` rejects a ratio outside 0 to 1** with an `ArgumentOutOfRangeException`, because an extrapolated channel would wrap when it is cast to a byte.
- **The values are `readonly record struct` types**, so equality compares the channels.
- **`RgbColor`, `HsvColor` and `HslColor` hold `double` components.** The hue is in degrees and reads modulo 360, and every other component of an ordinary color is between 0 and 1. The default value of `RgbColor` is transparent black.
- **The hue survives a gray.** `ToHsv` and `ToHsl` take the hue to report when a color has none, and the conversion between HSV and HSL copies the hue as it is.
- **`SplitIntensity` takes the largest channel above 1 as an intensity** and `WithIntensity` multiplies it back, so a host that stores light colors with 1.0 as normal brightness edits the color in the range of a picker.
- **`ColorChannel` names the component that a slider edits.** `HsvColor.GetChannel` and `WithChannel` read and write it as a position between 0 and 1.
- **`ColorPalette` is a list of slots that hold a color or nothing**, with a change event for a host that saves the custom colors of a user. It is used from one thread.

## License

MIT © 2018-2026 Kewin Kupilas.
