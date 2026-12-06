# Nickelony.Toolkit.ColorPicker.Avalonia

**A lookless color picker for Avalonia**: a saturation and value square, channel sliders, swatches of recent colors and palettes with custom slots, hex and numeric fields, and a compact picker in a popup that anchors to a control or a rectangle, with live and committed changes and a Light, Dark and HighContrast theme.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.ColorPicker.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.ColorPicker.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It targets `net8.0`, needs no editor control, and edits the colors of [`Nickelony.Toolkit.ColorSpaces`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.ColorSpaces/README.md). The palettes, the texts and the swatch gesture kinds are in [`Nickelony.Toolkit.ColorPicker`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/ColorPicker/Nickelony.Toolkit.ColorPicker/README.md), which the package brings.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.ColorPicker.Avalonia --prerelease
```

Add the theme once to the styles of the application, beside the Fluent theme:

```csharp
Uri theme = ColorPickerResourceKeys.ThemeUri;
Styles.Add(new StyleInclude(theme) { Source = theme });
```

```csharp
using Nickelony.Toolkit.ColorPicker.Avalonia;
using Nickelony.Toolkit.ColorSpaces;

// A swatch button that opens the picker in a popup:
var button = new ColorPickerButton { Color = ArgbColor.FromRgb(0xFF, 0x88, 0x00) };
button.Picker.LiveColorChanged += (_, _) => Preview(button.Picker.LiveColor);   // each drag and key, before anything is committed
button.Picker.ColorCommitted += (_, _) => Save(button.Picker.Color);            // Enter, OK, or a click outside the popup

// A picker that anchors to a rectangle of a control, such as the swatch of a color in a text.
// The popup is a field of its owner, which disposes it; disposing an open popup cancels the edit:
_popup = new ColorPickerPopup(editor);
_popup.Picker.Color = ArgbColor.FromRgb(0x10, 0x20, 0x30);
_popup.Open(anchor: new Rect(x, y, width, height));
```

## Remarks

- **A drag changes only the live color.** `Commit` makes it the committed `Color`, and `Cancel` gives the committed color back, so Enter, the OK button and a click outside the popup commit while Escape and the Cancel button restore. A host that binds `Color` and wants each step of a drag sets `UpdateColorLive`, so `Color` follows the live color and a cancel still gives back the color from before the edit.
- **The numeric fields step.** Up and Down move a channel or the intensity by 1, PageUp and PageDown by 16 and by 10, and a notch of the mouse wheel over the focused field by 1, always inside the range of the field.
- **The picker is a set of lookless parts.** `ColorSquare`, `ColorSlider`, `ColorSwatchGrid`, `ColorPicker` and `ColorPickerButton` take their look from the keys of `ColorPickerResourceKeys` and from a control theme, and `ColorPicker` reads its texts from `ColorPickerLabels`.
- **The recent colors and the palettes are `ColorPalette` lists.** `RecentColors` updates at each commit, and a palette that is editable lets the user store a color in a slot with Ctrl and a click.
- **An intensity above 1 is optional.** Set `MaxIntensity` to let a color go past normal brightness, and split a color above 1 with `RgbColor.SplitIntensity` before it goes into the picker.
- **A host that includes nothing gets a warning.** A control with no template logs one warning for its type through the Avalonia logger, and the warning names the theme to include.
- **High contrast is a variant.** The `HighContrast` variant of `Nickelony.Toolkit.Theming.Avalonia` selects the third entry of each theme dictionary, which a host sets when the platform asks for high contrast.

The [color picker guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ColorPickerGuide.md) owns the gestures, the parts and the keys.

## License

MIT © 2018-2026 Kewin Kupilas.
