# Nickelony.Toolkit.SpacedPanels.Wpf

**WPF layout panels whose spacing matches the native spacing of Avalonia 12:** a grid, a stack panel, a dock panel, a uniform grid and a wrap panel that put a gap between their visible children.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.SpacedPanels.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.SpacedPanels.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It references no other package and targets `net8.0-windows`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.SpacedPanels.Wpf --prerelease
```

```xml
<tk:SpacedGrid xmlns:tk="clr-namespace:Nickelony.Toolkit.SpacedPanels.Wpf;assembly=Nickelony.Toolkit.SpacedPanels.Wpf"
               ColumnDefinitions="Auto,*" RowDefinitions="Auto,Auto" RowSpacing="6" ColumnSpacing="8">
    <TextBlock Text="Name" />
    <TextBox Grid.Column="1" />
    <TextBlock Grid.Row="1" Text="Path" />
    <TextBox Grid.Row="1" Grid.Column="1" />
</tk:SpacedGrid>

<tk:SpacedStackPanel Orientation="Horizontal" Spacing="8">
    <Button Content="OK" />
    <Button Content="Cancel" />
</tk:SpacedStackPanel>
```

## Remarks

- **The names and the defaults are Avalonia's.** Every spacing is a `double` that defaults to 0, and the grid reads the same definition strings, such as `ColumnDefinitions="Auto,*,2*,32"`.
- **A collapsed child leaves no gap.** A gap lies only between children that take part in the layout.
- **A child that spans tracks of a `SpacedGrid` is sized without the gaps it spans.** The [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/SpacedPanelsGuide.md) gives the numbers.
- **There is no Avalonia package**, because Avalonia 12 spaces these panels natively.

The [spaced panels guide](https://github.com/Nickelony/Toolkit/blob/main/docs/SpacedPanelsGuide.md) owns the rest, including the move from DarkUI.WPF and from the `SpacedGrid-WPF` package.

## License

MIT © 2018-2026 Kewin Kupilas.
