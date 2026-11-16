# Spaced panels guide

`Nickelony.Toolkit.SpacedPanels.Wpf` adds gaps between the children of WPF layout panels, with the property
names, the defaults and the measurement of the native spacing of Avalonia 12. A layout written for one toolkit
moves to the other by changing the panel name. Avalonia has no counterpart package because its own panels
space natively.

## Install

```sh
dotnet add package Nickelony.Toolkit.SpacedPanels.Wpf --prerelease
```

Declare the namespace once on the root element:

```xml
xmlns:tk="clr-namespace:Nickelony.Toolkit.SpacedPanels.Wpf;assembly=Nickelony.Toolkit.SpacedPanels.Wpf"
```

## The panels

| Panel | Spacing properties | WPF panel it extends | Avalonia 12 panel it matches |
| --- | --- | --- | --- |
| `SpacedGrid` | `RowSpacing`, `ColumnSpacing` | `Grid` | `Grid` |
| `SpacedStackPanel` | `Spacing`, `Orientation` | `Panel` | `StackPanel` |
| `SpacedDockPanel` | `HorizontalSpacing`, `VerticalSpacing` | `DockPanel` | `DockPanel` |
| `SpacedUniformGrid` | `RowSpacing`, `ColumnSpacing` | `UniformGrid` | `UniformGrid` |
| `SpacedWrapPanel` | `ItemSpacing`, `LineSpacing` | `WrapPanel` | `WrapPanel` |

Every spacing is a `double` in device-independent pixels that defaults to 0, affects measure, and rejects `NaN` and
infinity when it is set. A negative spacing overlaps the children, as it does in Avalonia.

### SpacedGrid

```xml
<tk:SpacedGrid ColumnDefinitions="Auto,*" RowDefinitions="Auto,Auto" RowSpacing="6" ColumnSpacing="8">
    <TextBlock Text="Name" />
    <TextBox Grid.Column="1" />
    <TextBlock Grid.Row="1" Text="Path" />
    <TextBox Grid.Row="1" Grid.Column="1" />
</tk:SpacedGrid>
```

The grid sizes its tracks as `Grid` does, from the room left after the gaps, so `SharedSizeGroup`,
`GridSplitter` and `ShowGridLines` work as on a `Grid`, except where the limits below say otherwise, and no
spacer row or column is added. Two limits follow:

- **A child that spans tracks is sized without the gaps it spans.** Two `Auto` columns of 50 under a 200 wide child
  that spans both, with a column spacing of 10, measure 210 wide here and 200 wide in Avalonia.
- **`ColumnDefinition.Offset` and `ShowGridLines` ignore the gaps.** Read the rectangle of a child to find its position.

Nested spaced grids do not repeat an arrange. A grid inside a spaced grid is arranged once, at its final
position, however deep the nesting goes.

### The definition strings

Avalonia declares a grid's tracks as strings, and `SpacedGrid` accepts the same strings, so one line replaces the
element form:

```xml
<tk:SpacedGrid ColumnDefinitions="Auto,*,2*,32" RowDefinitions="Auto,*" ColumnSpacing="8" />
```

```xml
<tk:SpacedGrid ColumnSpacing="8">
    <Grid.ColumnDefinitions>
        <ColumnDefinition Width="Auto" />
        <ColumnDefinition Width="*" />
        <ColumnDefinition Width="2*" />
        <ColumnDefinition Width="32" />
    </Grid.ColumnDefinitions>
    <Grid.RowDefinitions>
        <RowDefinition Height="Auto" />
        <RowDefinition Height="*" />
    </Grid.RowDefinitions>
</tk:SpacedGrid>
```

Both forms above fill the same collections. The string form replaces the definitions that are already there, and
`grid.ColumnDefinitions.Add(...)` and `grid.RowDefinitions[0]` in code work on the real `Grid` collections, so
`ActualWidth`, `Offset`, `GridSplitter` and `SharedSizeGroup` behave as on any grid.

The string grammar is the one of the Avalonia 12 `ColumnDefinitions` and `RowDefinitions` constructors:

- **Separators** are whitespace, one comma, or both between two tokens. A leading comma, a repeated comma and a trailing
  comma throw a `FormatException`; an empty or blank string yields no definitions.
- **`Auto`** is accepted in any case, `*` is one star, `N*` is `N` stars, and any other number is pixels.
- **Numbers** use the invariant culture, so `2.5*` is the same under every language. A negative number, `NaN` and
  infinity throw an `ArgumentException`, and any other token that is no length throws a `FormatException`.

A malformed string in XAML fails the load with a `XamlParseException` that carries the exception. Avalonia's
`UniformGrid`, `DockPanel`, `WrapPanel` and `StackPanel` have no string form, so the other panels have none either.

### SpacedStackPanel

```xml
<tk:SpacedStackPanel Orientation="Horizontal" Spacing="8" HorizontalAlignment="Right">
    <Button Content="OK" />
    <Button Content="Cancel" Visibility="{Binding CanCancel, Converter={StaticResource BoolToVisibility}}" />
</tk:SpacedStackPanel>
```

A gap lies only between two children that take part in the layout, so a collapsed child leaves no gap before, after
or between its neighbors, and the OK button above sits at the right edge while Cancel is collapsed. A `Hidden` child
keeps its size, so it keeps its gap too.

A child is measured with an unbounded length along the stacking direction, so a wrapping child wraps at its own
width, and across the direction it gets the larger of the panel's size and its own desired size. The panel does not
implement `IScrollInfo`: a `ScrollViewer` scrolls it by pixels, and `CanContentScroll` has no effect on it.

### SpacedDockPanel

```xml
<tk:SpacedDockPanel HorizontalSpacing="8" VerticalSpacing="4">
    <Menu DockPanel.Dock="Top" />
    <StatusBar DockPanel.Dock="Bottom" />
    <TreeView DockPanel.Dock="Left" Width="200" />
    <TextBox />
</tk:SpacedDockPanel>
```

A gap follows each docked child on its docked side, so it separates that child from everything docked after it,
including the child that fills the rest. With `LastChildFill="False"`, the gap after the last visible child is left
out of the desired size.

### SpacedUniformGrid

```xml
<tk:SpacedUniformGrid Columns="3" RowSpacing="6" ColumnSpacing="4">
    <Button Content="1" /> <Button Content="2" /> <Button Content="3" />
    <Button Content="4" /> <Button Content="5" />
</tk:SpacedUniformGrid>
```

Every cell is as large as the largest child asks for. A collapsed child takes no cell. With `Rows` and
`Columns` both 0, the grid has as many rows as columns, enough for the visible children. A `FirstColumn` that
is not smaller than `Columns` counts as 0.

### SpacedWrapPanel

```xml
<tk:SpacedWrapPanel Orientation="Horizontal" ItemSpacing="5" LineSpacing="8" ItemWidth="80">
    <Button Content="One" />
    <Button Content="Two" />
    <Button Content="Three" />
</tk:SpacedWrapPanel>
```

`Orientation`, `ItemWidth` and `ItemHeight` are the ones of `WrapPanel`. An item that would end past the room of its
line starts the next line, and a collapsed item takes no gap. Avalonia's `ItemsAlignment` has no counterpart: items
start at the beginning of their line.

## Layout rounding

When `UseLayoutRounding` is on, a spacing is rounded to whole device pixels before it is used, and so is the
cell size of a uniform grid. At a fractional scale such as 150 percent, rounding gives every gap of a panel
the same number of device pixels, where 5 device-independent pixels would otherwise give gaps of 7 and 8
device pixels.

## Moving to these panels

### From DarkUI.WPF

`SpacedGrid` and `SpacedStack` of DarkUI.WPF map to `SpacedGrid` and `SpacedStackPanel`:

1. Replace the namespace of the prefix with the one above, and rename `SpacedStack` to `SpacedStackPanel`.
   `RowSpacing`, `ColumnSpacing`, `Spacing` and `Orientation` keep their names, and `Grid.Row`, `Grid.Column` and the
   `Grid.ColumnDefinitions` element form need no change.
2. Expect the stack to differ when a child is collapsed: the old stack left a gap after every child, visible or not,
   so a footer whose last button was collapsed sat off the edge. The new stack leaves no such gap.
3. Expect a wrapping child in a horizontal stack to wrap later, because it is measured with an unbounded width.

### From the SpacedGrid-WPF package

The `SpacedGridControl.SpacedGrid` of the `SpacedGrid-WPF` package has the same two property names:

1. Replace the `sg:` namespace with the one above.
2. Set `RowSpacing` and `ColumnSpacing` where the old default of 3 was relied on, because the default is 0, as in
   Avalonia.
3. Replace `UserDefinedRowDefinitions` and `UserDefinedColumnDefinitions` with `RowDefinitions` and
   `ColumnDefinitions`. The new grid inserts no spacer definitions, so these collections hold only your own.

### From Avalonia

A layout moves to Avalonia by renaming the panels back to `Grid`, `StackPanel`, `DockPanel`, `UniformGrid` and
`WrapPanel`: the spacing properties, the definition strings and the numbers stay. A spanning child in a grid is the
one place where the two toolkits differ, as described above.
