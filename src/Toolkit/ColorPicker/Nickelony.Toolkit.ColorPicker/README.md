# Nickelony.Toolkit.ColorPicker

**The engine-free parts of a color picker** in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: the palettes of color slots that a picker shows as swatches, the texts of its default template, and the kinds of gesture the user makes on a swatch.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.ColorPicker.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.ColorPicker)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references only [`Nickelony.Toolkit.ColorSpaces`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.ColorSpaces/README.md), so a view model can hold the palettes and the texts of a picker without a WPF or Avalonia reference. [`Nickelony.Toolkit.ColorPicker.Wpf`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/ColorPicker/Nickelony.Toolkit.ColorPicker.Wpf/README.md) and [`Nickelony.Toolkit.ColorPicker.Avalonia`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/ColorPicker/Nickelony.Toolkit.ColorPicker.Avalonia/README.md) show the picker.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.ColorPicker --prerelease
```

```csharp
using Nickelony.Toolkit.ColorPicker;
using Nickelony.Toolkit.ColorSpaces;

// A palette of fixed colors, and a palette of eight slots that the user fills from the picker.
var basic = new ColorPalette("Basic", [ArgbColor.Black, ArgbColor.White, ArgbColor.FromRgb(0xFF, 0x88, 0x00)]);
var custom = new ColorPalette("Custom", new ArgbColor?[8], isEditable: true);

// A host saves the custom colors each time the user changes a slot.
custom.Changed += (_, _) => Save(custom.Slots);

// A host translates the texts of the default template.
ColorPickerLabels labels = ColorPickerLabels.Default with { Accept = "Anwenden", Cancel = "Abbrechen" };
```

## Remarks

- **A `ColorPalette` is a list of slots that hold a color or nothing.** `SetSlot` and `Replace` give the palette a new list and raise `Changed` when a slot changes, and the `Slots` list that a host read earlier stays as it was. A call that changes no slot does nothing.
- **A palette is used from one thread**, the thread of the picker that shows it.
- **`ColorPickerLabels` is an immutable record.** Start from `Default`, replace the texts with a `with` expression, and a text refuses `null`.
- **`ColorSwatchActionKind` names what the user did on a swatch**: `Choose`, `Assign`, `Clear` or `Commit`. The grid of the WPF or Avalonia package raises it.

The [color picker guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ColorPickerGuide.md) owns the gestures, the parts and the keys.

## License

MIT © 2018-2026 Kewin Kupilas.
