# Color picker - design rationale

The color picker lets the user choose a color from a square, sliders, fields and swatches, in a popup behind a
swatch button or inline in a window, and it takes its whole look from theme keys and templates. This note decides
the engine-free color model, the lookless parts and their template parts, how a live change differs from a
committed one, the compact and the expanded layout, the popup and its anchor, and the intensity above 1.0.

## 1. Why

A host that needs a color picker finds one that brings its own look:

- **A picker of a control library looks like that library.** The WPF pickers of the large control suites and the
  `ColorView` of Avalonia are restyled through the theme of their own library, and none serves every engine from one
  API.
- **A picker that keeps its look in code cannot follow a host.** The color dialogs of the operating systems and the
  pickers that paint their own chrome ignore a dark variant, a high-contrast theme and the keys of the host.
- **A host keeps several pickers.** Tomb Editor shows a realtime color dialog that reports each change while it is
  open, a picker with a swatch button, a picker window with custom slots, and a light editor whose colors go past
  1.0. One model with a live event and a commit event covers each of them.

The picker is therefore a set of lookless parts that follow
[the lookless design](LooklessControlsDesign.md): the classes hold behavior, the default theme holds the look in
Light, Dark and high-contrast variants for each engine, and a host changes a key, a style or a template.

## 2. The model

The color model lives in `Nickelony.Toolkit.ColorSpaces` beside `ArgbColor`, names no engine type and is the only
place that converts between color spaces. The palette, the texts and the gesture kinds, which also name no engine type,
live in `Nickelony.Toolkit.ColorPicker`, the neutral package that the WPF and Avalonia pickers share, so a view model
names them with no engine reference.

- **Three spaces, one alpha.** `RgbColor`, `HsvColor` and `HslColor` hold `double` components and an `Alpha` that is
  opaque by default. Hue is in degrees, and every other component of a color in the picker is between 0 and 1.
- **Hue survives a gray.** A gray has no hue, so a conversion from RGB takes the hue to keep as an argument, and the
  conversion between HSV and HSL copies the hue as it is. The picker holds its color as an `HsvColor`, which makes
  the hue slider stay where it was while the square passes through white, black or gray.
- **Hex has one text form.** `#RRGGBB` and `#AARRGGBB`, alpha first as in WPF and Avalonia, and the short forms
  `#RGB` and `#ARGB`. Parsing reports whether the text carried an alpha, so a six-digit text keeps the alpha that
  the color already has. Formatting leaves the alpha out when the host asks for an opaque color.
- **A channel is an enum.** `ColorChannel` names hue, saturation, value, red, green, blue and alpha. A channel
  reads from an `HsvColor` as a position between 0 and 1 and is written back the same way, so one slider class
  edits any of them. The red, green and blue channels convert through RGB and keep the hue.
- **Intensity is split off.** A high-dynamic-range color has channels above 1. The model takes the largest channel
  as the intensity when it exceeds 1, and the remaining color has a largest channel of at most 1, which the square
  and the sliders edit. Scaling the color by the intensity restores the original, so a host that stores light colors
  with 1.0 as normal brightness divides before it opens the picker and multiplies after it commits.
- **A palette is a list of slots.** `ColorPalette` has a name, slots that hold a color or nothing, a flag that says
  whether the user may assign a slot, and a change event, so a host persists the custom slots of the user.

## 3. The parts

Each part is a lookless control with a class of behavior, a default template per engine and keys of its own, and
a host places it in its own layout.

| Part | What it does | Template parts |
| --- | --- | --- |
| `ColorSquare` | Edits saturation and value of an `HsvColor` with a thumb on a surface that the hue tints. | `PART_Surface`, `PART_Thumb` |
| `ColorSlider` | Edits one `ColorChannel` of an `HsvColor`, and paints its track as the gradient of that channel. | `PART_Track`, `PART_Thumb` |
| `ColorSwatchGrid` | Shows a `ColorPalette` as a grid of swatches, marks the swatch that holds the selected color, and reports a click or a key as a gesture. | `PART_Items` |
| `ColorPicker` | Holds the live and the committed color and composes the parts, the fields and the buttons. | See the next section. |
| `ColorPickerButton` | A button that shows the committed color as a swatch and opens a picker in a popup. | `PART_Swatch` |
| `ColorPickerPopup` | Not a control: shows a picker in a popup anchored to an element or a rectangle. | None |

- **The base is the engine's own.** WPF parts derive from `Control` and Avalonia parts from `TemplatedControl`, and the
  button derives from `Button` in both so it keeps focus, click and key handling.
- **A drag is a gesture, never a state of the color.** The square and the slider capture the pointer on a press,
  report each move, and take the arrow keys, Home, End and the page keys when they hold the focus. `IsDragging` is the
  state that a template reads for the pressed look of the thumb.
- **The track is data.** The slider computes the gradient from the color and the channel and assigns it to its
  track part, because a gradient that depends on the other channels cannot be a theme key. The square tints its
  surface the same way, and the two fixed overlays that fade it to white and to black are part of the template.
- **A missing part disables its behavior and never throws.** A template without the hex field loses the field and
  keeps the rest.

### 3.1 The picker

The template of `ColorPicker` names these parts, and each is optional: `PART_Square`, `PART_HueSlider`,
`PART_AlphaSlider`, `PART_IntensitySlider`, `PART_HexField`, `PART_RedField`, `PART_GreenField`, `PART_BlueField`,
`PART_AlphaField`, `PART_IntensityField`, `PART_Recent`, `PART_Palettes`, `PART_Current`, `PART_Opening`,
`PART_Accept` and `PART_Cancel`. The fields are text boxes, so the style of a host reaches them.
`PART_Palettes` is an items control whose default template shows one `ColorSwatchGrid` under the name of each
palette, and a grid inside any part reports to the picker through a routed event.

The picker keeps four states as properties: `IsExpanded`, `IsAlphaEnabled`, `HasIntensity` and `HasRecentColors`. WPF templates
trigger on them and Avalonia themes select `:expanded`, `:alpha-enabled`, `:has-intensity` and `:has-recent-colors`, so the
compact layout hides the square, the sliders and the numeric fields, and a color without alpha hides the alpha parts.
The strings of the default template are the properties of a `ColorPickerLabels` value, because a host localizes them.

### 3.2 UI Automation

`ColorSlider`, `ColorSquare`, `ColorSwatchGrid` and `ColorPickerButton` create an automation peer, so a screen reader
and a test client reach the parts that pick the color and the swatches around them.

- **The slider is a slider with a range value.** Value, minimum, maximum and the small and large change are on the scale
  of the numeric field of the channel: degrees from 0 to 360 for the hue, percent from 0 to 100 for the saturation and the
  value, and 0 to 255 for the others. A value outside the scale is refused and changes nothing. The name is
  `AutomationProperties.Name`, which the default template takes from the labels, and the channel without one.
- **The square is one element whose value is a text.** UI Automation has no pattern for two axes. Two range-value children
  could not take the focus, while the square is one focus target whose arrow keys move both axes, so the focus would name
  an element that no pattern reads. The value pattern therefore carries both axes in one text, saturation first and value
  second, in percent, such as `80%, 55%`. A client sets both with one text, which is one change of the color, and a text
  without two numbers from 0 to 100 is refused. The control type is custom, because the slider type requires a range
  value that one number cannot give.
- **A change of the color raises the property change of the pattern.** A client that listens hears an edit of
  the user and an edit of the host alike.
- **The swatch grid is a list of its swatches.** Each item is named by the hex color of its slot, or by
  `ColorPickerLabels.EmptySwatchName` for a slot with none, supports selection and invoke, and is the model of the slot, so
  it stays valid when a host replaces the template. Selecting an item chooses the swatch and invoking it commits the
  swatch, as a click and a double click do, and a disabled grid refuses both with the exception that its engine uses
  for a disabled element.
- **The list takes its name from the host or the template.** It takes the name of `AutomationProperties.Name`,
  which the default template sets to the caption of the group. Otherwise, it takes
  `ColorPickerLabels.SwatchGridName` of its `Labels`.
- **Focus in the list follows the engine.** WPF raises a focus event as the arrow keys move. Avalonia has no
  event for an item that no element draws, so a client reads `HasKeyboardFocus`.
- **The button reads as its color.** `ColorPickerButton` is a button whose read-only value is the hex text of its color,
  in the format of the hex field of its `Picker` (with the alpha pair while `IsAlphaEnabled` is on), named by
  `AutomationProperties.Name` or by `ColorPickerLabels.ColorButtonName` of its `Picker`. The picker in the popup changes the
  color. The popup is the expanded state of the button: expanding it opens the popup, and collapsing it commits the live
  color and closes the popup, as a click outside does.

## 4. Live and committed

A picker holds two colors. `Color` is the committed one, and `LiveColor` is what the parts show while the
user edits. The host reads the committed color and listens to the other two events:

| Event | Raised when | The host usually |
| --- | --- | --- |
| `LiveColorChanged` | Any part changes the live color: a drag, a key, a swatch, a typed value. | Shows the color without recording it, as a realtime dialog does. |
| `ColorCommitted` | The live color becomes the committed one. | Records the change and stores the color. |
| `ColorCanceled` | The live color goes back to the committed one. | Restores what it showed from the live changes. |

- **Nothing commits by itself.** A drag, a swatch click and a field edit change only the live color. Enter in any part,
  the OK button, and a click outside a popup commit it, and Escape and the Cancel button restore the committed color.
  A double click on a swatch commits it, because the choice is final there.
- **`UpdateColorLive` lets the committed color follow.** It is off by default. A host that binds `Color` two-way sets it,
  so `Color` and `Intensity` take each live change before `LiveColorChanged` is raised. The picker keeps the committed
  color and intensity from before the edit, which a cancel gives back and the opening swatch shows until the commit, and a
  color that the host assigns during the edit replaces them. The property is a switch of the picker and no new event: the
  commit, the cancel and the recent colors work as they do with it off.
- **The numeric fields step.** The red, green, blue, alpha and intensity fields are text boxes that the picker steps:
  Up and Down by 1, PageUp and PageDown by 16 (10 for the intensity) and each notch of the wheel by 1 over the field that
  has the focus, inside the range of the field. A key with a modifier stays with the text box, and a wheel over a field
  without the focus scrolls the panel around the picker, so a turn never changes a value by accident. They stay plain text
  boxes, so a template of a host keeps working and no part constant changes.
- **A field applies on Enter and on losing the focus.** A text that does not parse keeps the field in its error
  state and leaves the live color alone, and Escape restores the text of the committed color.
- **A picker outside a popup takes Enter and Escape only while it holds an edit.** An edit is a live color or intensity
  that differs from the committed one, or a field text that no refresh wrote. With none, both keys reach the host, so the
  default and cancel buttons of a dialog around the picker work. In a popup the keys always end the edit.
- **A committed color is pushed to the recent list.** The list is a `ColorPalette` that the picker owns and the host
  reads and fills, so the recent colors survive a restart. It keeps a bounded number of colors, newest first.
- **The host sets `Color` to open the picker on a color.** The assignment resets the live color and keeps the hue of
  the live color when the new one is a gray.

## 5. Compact, expanded and the popup

The compact picker shows the recent colors, the palettes and the hex field with an expander and the buttons. The
expanded picker adds the square, the hue and alpha sliders, the numeric fields and, when the host allows it, the
intensity. `IsExpanded` switches between them, so the same control serves an inline panel and a popup.

- **`ColorPickerPopup` anchors to an element or to a rectangle.** The rectangle is in the coordinates of the element
  and names the area the popup keeps clear, so an editor can anchor the picker to the swatch it draws beside a color
  in its text. Without a rectangle the popup opens below the whole element.
- **A popup that closes commits, unless the picker canceled first.** A click outside or a loss of the window focus ends
  the popup the way Enter does, and Escape ends it the way Cancel does, so the host reads one event for either end.
- **Focus returns to what held it.** The popup moves the focus into the picker when it opens, onto the hex field in
  the compact layout, and gives it back when it closes.
- **The button wraps a popup of its own.** `ColorPickerButton` creates a `ColorPickerPopup`, mirrors the committed
  color in its `Color` property and exposes the picker, so a host configures the palettes and the intensity on it.

## 6. Intensity

A host sets `MaxIntensity` above 1 to let a color go past normal brightness. The picker then edits a color in the
0 to 1 range and a separate `Intensity` between 1 and the maximum, and shows an intensity slider and field in the
expanded layout. A host that holds one high-dynamic-range color converts at the boundary with the split of the
model. At the default maximum of 1 the intensity parts are hidden and the intensity stays 1.

## 7. Keys and variants

Every key is owned by one part and follows the key rule of the lookless design: the frame, the thumb and the focus
border of the square and the slider, the border of each swatch with its selected and current states, the background
and borders of the picker, the fields and the error border of a field that does not parse, and the frame of the
button. Each variant defines each key. Light and Dark are fixed palettes. HighContrast reads the system colors in
WPF and a fixed palette in Avalonia, as every package of the lookless design does.

### 7.1 The checkerboard behind a color with alpha

A color that can be translucent is drawn over a checkerboard, so the user sees the alpha instead of the
background of the picker through it. The swatches of the grids, the previews of the opening and the live
color, the swatch of the button and the track of the alpha slider all draw it.

- **The theme describes the pattern.** Two brush keys give the colors of the two kinds of cell, and a `double`
  key gives the edge of one cell in device-independent pixels. The colors differ for each variant, and the cell size is
  the same in every variant, so it is defined once, with the picker.
- **Code draws the pattern, because a part paints one brush.** A template cannot size a tile from a key, and a color
  over a pattern cannot be two backgrounds of one element. A translucent color is therefore one tiled drawing of
  the two cells with the color over them, and an opaque color stays a solid brush. The alpha track is one drawing of
  the pattern with the gradient over it, which needs the size of the track, so the slider paints again when the
  track is resized.
- **A control follows its keys.** Each control that paints a possibly translucent color reads these keys through
  its own element, so an override in the resources of a host or a switch of the variant paints the surfaces again.
  A key that a host sets to a brush that is no solid color reads as the Light value.

## 8. Rejected alternatives

- **A picker of the engine's control library.** It imposes its look, and every engine would need its own API.
- **One hue ring and one square in a single control.** The ring is a second layout of the same model, so it can come
  later as a part without a change to this one.
- **Commit on release of a drag.** A realtime dialog needs the live events, and a host that wants one change per
  drag commits on Enter.
- **Hold the color as `ArgbColor` inside the picker.** Eight-bit channels lose the hue of a gray and make the
  square jump; the committed color is an `ArgbColor` and the live one an `HsvColor`.
- **The picker owns its popup in the template.** A host could then not anchor it to a rectangle, so the popup is a
  presenter that places a picker, as the quick pick places its box.
- **A neutral package for the palette and the state.** The model is color math and a list of colors, so it stays in
  the color package, and the state of the picker is internal to the engine packages.

## 9. Not covered

A hue ring, a screen eyedropper and a dialog that shows the old and the new color side by side are separate work.
