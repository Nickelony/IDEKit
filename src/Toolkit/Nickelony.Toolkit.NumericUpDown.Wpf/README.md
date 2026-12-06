# Nickelony.Toolkit.NumericUpDown.Wpf

**A lookless numeric field for WPF:** a text box with two spinner buttons, a minimum and a maximum, small and large steps, decimal places, wrap-around, a drag to scrub that wraps the cursor at the edge of the field, and a Light, Dark and high-contrast theme.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.NumericUpDown.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.NumericUpDown.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It targets `net8.0-windows` and references only [`Nickelony.Toolkit.Theming.Wpf`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Theming/Nickelony.Toolkit.Theming.Wpf/README.md). Avalonia has a numeric up-down of its own, so the package has no Avalonia half.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.NumericUpDown.Wpf --prerelease
```

The Light theme needs no include. For Dark, merge the dictionary into the resources of the application:

```csharp
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = NumericUpDownResourceKeys.DarkThemeUri });
```

```xml
<tk:NumericUpDown xmlns:tk="clr-namespace:Nickelony.Toolkit.NumericUpDown.Wpf;assembly=Nickelony.Toolkit.NumericUpDown.Wpf"
                  Value="{Binding Opacity, Mode=TwoWay}" Minimum="0" Maximum="1" Increment="0.05" DecimalPlaces="2" />
```

## Remarks

- **The value is a `double`.** It matches `Slider`, UI Automation and the number properties that a view model binds. A step rounds to `DecimalPlaces`, and while that is `-1` to the places of the step and of the value, so ten steps of `0.1` reach exactly `1`.
- **A binding survives.** A key, the wheel and a scrub change the value without replacing the binding.
- **Text follows the culture of the field.** `Culture` defaults to the current culture. The field reads no group separator, so `1.5` is never read as `15` in a culture that groups with a period.
- **`Up`, `Down`, `PageUp`, `PageDown` and the wheel step the value, and `Shift` takes the large step.** `Ctrl+Home` and `Ctrl+End` go to the limits, `Enter` commits and stays unhandled for a default button, and `Escape` puts back a typed number. The wheel steps only a field that holds the keyboard focus, so a wheel over another field scrolls the page; `RequireFocusForMouseWheel="False"` lets the wheel step the field under the pointer.
- **A press on a field that is not focused, then a drag, scrubs the value.** The value moves in whole steps: `Increment` for each pixel, the large step with `Shift` and a tenth of `Increment` with `Ctrl`, so a display scale of 125% or 150% never leaves a fraction. A press without a drag focuses the field and selects its number.
- **The cursor wraps at the edge of the field during a scrub**, so the drag never runs out of room. `ScrubStarted` and `ScrubCompleted` bracket the drag, so a host can make one undo step of it.
- **High contrast needs no code.** WPF loads `Themes/Classic.xaml`, which reads every color from `SystemColors`. A merged `Dark.xaml` outranks it, so a host merges no variant while `SystemParameters.HighContrast` is set.

The [numeric up-down guide](https://github.com/Nickelony/Toolkit/blob/main/docs/NumericUpDownGuide.md) owns the gestures, the rules and the keys.

## License

MIT © 2018-2026 Kewin Kupilas.
