# Color picker guide

The color picker lets the user choose a color from a square, sliders, fields and swatches, in a popup behind a swatch
button or inline in a window, and it takes its whole look from theme keys and templates. It is a `Toolkit` group,
`Nickelony.Toolkit.ColorPicker.Wpf` and `Nickelony.Toolkit.ColorPicker.Avalonia`, over the palettes, the texts and the
gesture kinds of `Nickelony.Toolkit.ColorPicker` and the color models of `Nickelony.Toolkit.ColorSpaces`, and it needs
no editor. This guide covers the parts, the live and committed colors, the popup, the palettes, the intensity and the
look. [The design note](ColorPickerDesign.md) gives the reasons.

## Show a swatch button

`ColorPickerButton` shows a color as a swatch and opens a compact picker in a popup when it is clicked or pressed with the
keyboard. Its `Picker` is the picker in the popup, where a host sets the palettes and listens for the live and the
committed colors:

```csharp
using Nickelony.Toolkit.ColorPicker;
using Nickelony.Toolkit.ColorPicker.Wpf;   // or Nickelony.Toolkit.ColorPicker.Avalonia
using Nickelony.Toolkit.ColorSpaces;

var button = new ColorPickerButton { Color = ArgbColor.FromRgb(0xFF, 0x88, 0x00) };

button.Picker.Palettes = [new ColorPalette("Basic", basicColors), new ColorPalette("Custom", customSlots, isEditable: true)];
button.Picker.LiveColorChanged += (_, _) => Preview(button.Picker.LiveColor);
button.Picker.ColorCommitted += (_, _) => Save(button.Picker.Color);
```

A commit sets `button.Color` too, so a binding on `Color` is the shortest host. Add the theme as
[the theming guide](ThemingGuide.md#include-a-theme) describes: an Avalonia host includes
`ColorPickerResourceKeys.ThemeUri` once, and a WPF host includes nothing for Light.

## The parts

Each part is a lookless control, so a host places it in a layout of its own and retemplates it.

| Part | What it edits | Template parts |
| --- | --- | --- |
| `ColorSquare` | The saturation and the value of its `Color`, an `HsvColor`, with the hue tinting the surface. | `PART_Surface`, `PART_Thumb` |
| `ColorSlider` | One `ColorChannel` of its `Color`, with a track that paints the gradient of the channel. | `PART_Track`, `PART_Thumb` |
| `ColorSwatchGrid` | Nothing: it shows the slots of a `ColorPalette` and reports a gesture on a swatch. | `PART_Items` |
| `ColorPicker` | The committed `Color`, an `ArgbColor`, and an `Intensity`, through the parts below. | Listed in the design note. |
| `ColorPickerButton` | A swatch that opens a picker; its `Color` follows the commits. | `PART_Swatch` |

`ColorPickerPopup` is no control: it shows a picker in a popup that is anchored to an element or a rectangle.

A part changes its `Color` while the user drags it or presses a key on it, and raises `ColorChanged`. The square and
the slider take the focus with a press. A press or a drag on the square sets the saturation from the horizontal
position and the value from the vertical one, and keeps the hue. With the focus on the square, Left and Right
change the saturation and Up and Down change the value by 1 percent, 10 percent with Shift, Home and End set the
saturation to its ends, and the page keys change the value by a tenth.

On the slider, a press or a drag sets the channel from the horizontal position. With the focus, the arrow keys move a
value by 1 percent, 10 percent with Shift, Home and End move to an end, and the page keys move by a tenth.

The default template of `ColorPicker` composes the square, a hue and an alpha slider, a hex field, a field for each
channel, the swatches and the buttons, and a part that a retemplate leaves out loses only its own behavior.

## Screen readers

`ColorSlider` is a slider with a range value on the scale of its numeric field: degrees for the hue, percent for the
saturation and the value, and 0 to 255 for the others. `ColorSquare` is one element whose value is the text `80%, 55%`,
the saturation and then the value, and a client that sets that text sets both. Each takes its name from
`AutomationProperties.Name`, which the default template of `ColorPicker` sets from `ColorPickerLabels`. Without a name, the
slider is named by its channel and the square is named "Saturation and value".

A swatch grid that the host sets no name for takes `SwatchGridName` of its `Labels`, an empty swatch takes `EmptySwatchName`, and
a `ColorPickerButton` takes `ColorButtonName` of the labels of its `Picker`; the default template passes its own labels to the
grids it holds.

The channel fields are named the same way. `ColorPickerLabels` holds a short caption for each channel (`Red`, "R" by
default, and likewise `Green`, `Blue` and `Alpha`) and a separate name for a screen reader (`RedName`, "Red" by
default, and likewise `GreenName`, `BlueName` and `AlphaName`). The alpha slider and the alpha field share
`AlphaName`, and the intensity slider and field share `Intensity`. A host that translates the picker sets both the
caption and the name.

## Live and committed colors

`ColorPicker` holds two colors. `LiveColor` is what the parts show while the user edits, and `Color` is the committed one.
A drag, a key, a click on a swatch and a field that is applied change only the live color and raise
`LiveColorChanged`. These gestures end the edit:

| Gesture | Result |
| --- | --- |
| Enter in a field, the square, a slider or the swatches, the OK button, a click outside the popup | `Commit`: `Color` becomes the live color, the color goes first into `RecentColors`, and `ColorCommitted` is raised. |
| A double click on a swatch | The swatch is chosen and committed. |
| Escape, the Cancel button | `Cancel`: the live color goes back to `Color`, which raises `LiveColorChanged` when it changed, and `ColorCanceled` is raised. |

A host that applies each live change, as a realtime dialog does, restores what it showed when it sees
`ColorCanceled`. Setting `Color` from the host resets the live color without an event.

A host that binds `Color` to a view model and wants the model to follow a drag sets `UpdateColorLive`, which is `false` by
default. Then `Color` and `Intensity` follow each live change, before `LiveColorChanged` is raised, and a two-way binding of
`Color` hears every step. The first change of an edit remembers the color and the intensity from before it, so `Cancel` and
Escape give those back, and `Commit` keeps the live color and ends the edit. The opening swatch keeps showing the color from
before the edit until the commit. A `Color` that the host assigns during an edit ends it and becomes the color that a cancel
gives back, and turning the property off ends the following and leaves `Color` as it stands.

`LiveColor`, `LiveIntensity`, `HasIntensity` and `HasRecentColors` are read-only properties that a binding can read: a
dependency property in WPF and a direct property in Avalonia, each with a `...Property` identifier.

A field applies when it loses the focus and when Enter is pressed in it. A hex text accepts `#RGB`, `#ARGB`, `#RRGGBB`
and `#AARRGGBB`, with or without the hash sign, and a text without alpha keeps the alpha of the color. A text that is no
value marks the field with the error border and changes nothing, and a channel field accepts 0 to 255.

The red, green, blue, alpha and intensity fields also step, and a step is a live change like any other. Up and Down move the
value by 1, PageUp and PageDown move a channel by 16 and the intensity by 10, and a notch of the mouse wheel over the field
that has the keyboard focus moves it by 1, where a fine wheel adds its turns up until they make a notch. A step stays inside
the range of the field, 0 to 255 for a channel and 1 to `MaxIntensity` for the intensity, and it starts from the text of the
field when that is a value and from the live value when it is not. The keys step with no edit pending too, and with Shift,
Ctrl or Alt held they stay with the text box. A wheel over a field that has no focus is not taken, so a picker inside a
scrolling panel scrolls over its fields until the user clicks one. The hex field has no step.

## Open a popup at a rectangle

`ColorPickerPopup` places a picker below an element, or below a rectangle in the coordinates of that element. The rectangle
is the swatch of a color that an editor draws beside the text, which the popup keeps clear:

```csharp
_popup = new ColorPickerPopup(editorElement);   // a field of the owner, which disposes it

_popup.Picker.Color = currentColor;
_popup.Picker.ColorCommitted += (_, _) => Replace(_popup.Picker.Color);
_popup.Open(anchor: swatchRectangle);   // null anchors to the whole element
```

The owner disposes the popup when it goes away. An open popup ends as a cancel, which raises `ColorCanceled` and
`Closed`, and the picker, which the popup never disposes, can be shown again.

The popup commits the live color when it closes without an answer, so a click outside it ends the edit as Enter does, and
Escape and the Cancel button end it with `ColorCanceled`. It moves the focus into the picker when it opens and gives it
back when it closes. It resolves the theme through its element, so a theme and the keys of the host reach the picker
while it is open.

The click that dismisses the popup can reach the element that opens it, such as a swatch beside the text, and ask for
the popup again at once. `Open` ignores a call within 250 milliseconds of such a dismissal, so the opener needs no
clock of its own; a call after `Close()`, an answer of the picker or a later moment opens the popup as usual.
`Picker.Commit()` and `Picker.Cancel()` end the edit and close the popup, also for the popup of a
`ColorPickerButton`.

## Palettes and recent colors

A `ColorPalette` is a name and a list of slots that each hold a color or nothing, and it lives in
`Nickelony.Toolkit.ColorPicker`, so a view model holds one with no reference to an engine. `Palettes` of a picker shows
each one under its name, and `RecentColors` is the palette of the last colors that were committed, newest first and
without repeats, up to `MaxRecentColors`. A host saves `RecentColors` and the editable palettes from their `Changed` events and
fills them again at start-up.

| Gesture on a swatch | Result |
| --- | --- |
| A click, or Space | The picker takes the color of the swatch. A slot of an editable palette that is empty takes the live color. |
| Ctrl and a click, or Ctrl and Enter | An editable palette stores the live color in the slot. |
| Delete | An editable palette empties the slot. |
| Arrow keys, Home, End | The keyboard moves between the swatches. |

The grid changes nothing itself: it raises `SwatchActionRequested` for each gesture, and the
`SwatchActionRequestedEventArgs` carry the palette, the index, the color of the slot as it was at the gesture and a
`ColorSwatchActionKind`, which is `Choose`, `Assign`, `Clear` or `Commit`. The template of a
swatch reads a `ColorSwatchModel`, whose `Color` and `Brush` paint the swatch and whose `IsSelected` and `IsCurrent`
mark it.

## Alpha, intensity and compact layout

- **`IsAlphaEnabled`** is `true` by default. Set it to `false` for a color without alpha: the picker keeps the alpha at 255, writes
  the hex text as `#RRGGBB` and hides the alpha parts.
- **`MaxIntensity`** above 1 shows an intensity slider and field and lets the user set an `Intensity` up to the maximum.
  `RgbColor.SplitIntensity` splits a color above 1 into the color and the intensity that go in, and `ApplyIntensity` restores
  it. The default of 1 hides the parts.
- **`IsExpanded`** switches between the compact layout, with the swatches and the hex field, and the layout that adds the
  square, the sliders and the numeric fields. The toggle of the default template sets it.

## The look

The keys of `ColorPickerResourceKeys` give each part its borders, thumb, focus and swatch states, and the picker its
background, text, fields and error border. A color with alpha shows over a checkerboard in the swatches, the previews,
the button and the alpha track: `ColorPickerCheckerboardBrush` and `ColorPickerCheckerboardAlternateBrush` set its
two colors, and the `double` key `ColorPickerCheckerboardSize` sets the edge of a cell. WPF and Avalonia ship Light,
Dark and high-contrast values for each key, as [the theming guide](ThemingGuide.md) describes.

The fields are text boxes, and the buttons and the expander are the buttons of the engine, so the style of a host for
those types applies to them. `ColorPickerLabels` holds the texts of the default template for a host that translates them:

```csharp
picker.Labels = ColorPickerLabels.Default with { Accept = "Anwenden", Cancel = "Abbrechen", RecentColors = "Zuletzt" };
```

The samples show the picker three ways, as a button, as a popup anchored to the swatch of a rectangle and inline, under
**View > Color picker...**.
