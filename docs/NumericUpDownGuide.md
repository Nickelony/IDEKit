# Numeric up-down guide

`NumericUpDown` of `Nickelony.Toolkit.NumericUpDown.Wpf` is a lookless field for one number: a text box with two spinner
buttons, a range, small and large steps, rounding, a wrap-around, culture-aware text, the mouse wheel and a drag to scrub
that wraps the cursor at the edge of the field. It takes its whole look from theme keys and a template. Avalonia ships
a numeric up-down of its own, so the package has no Avalonia half.

## Install

```sh
dotnet add package Nickelony.Toolkit.NumericUpDown.Wpf --prerelease
```

Declare the namespace once on the root element:

```xml
xmlns:tk="clr-namespace:Nickelony.Toolkit.NumericUpDown.Wpf;assembly=Nickelony.Toolkit.NumericUpDown.Wpf"
```

## Show a field

```xml
<tk:NumericUpDown Value="{Binding Opacity, Mode=TwoWay}" Minimum="0" Maximum="1" Increment="0.05" DecimalPlaces="2"
                  TextAlignment="Right" AutomationProperties.Name="Opacity" />
```

The Light theme needs no include. Add Dark and high contrast as [the theming guide](ThemingGuide.md#include-a-theme)
describes: merge `NumericUpDownResourceKeys.DarkThemeUri` into the application resources for Dark, and merge no variant
while Windows runs a high-contrast theme.

## The value

`Value` is a `double`, because `Slider`, UI Automation and the number properties of a view model use one, and a field that
shows a `double` needs no converter in a binding. A step rounds to `DecimalPlaces`, and while that is `-1` to the decimal places of
the step and of the value, so ten steps of `0.1` reach exactly `1` and not `0.9999999999999999`. A host that needs exact
decimal arithmetic converts at the binding.

| Property | Rule |
| --- | --- |
| `Minimum`, `Maximum` | The limits, which default to the whole range of a `double`. A `Maximum` below the `Minimum` is held at the `Minimum`. |
| `Value` | Rounded to `DecimalPlaces`, then kept between the limits. The value that was assigned is kept, so a later change of the limits can give it back. |
| `DecimalPlaces` | From `0` to `15`; `-1` rounds nothing. Halves round away from zero. |
| `Increment` | The small step, at least `1e-15`; it defaults to `1`. A step is never finer than the grid of `DecimalPlaces`: `0.05` with one place steps by `0.1`, in the keys, the wheel, the spinner buttons and a scrub alike. |
| `LargeIncrement` | The large step; `0` means ten times `Increment`, and it defaults to `0`. |
| `WrapAround` | A step past a limit lands on the other limit. A range of one value never wraps. |

A property that gets a value its rule rejects, such as `NaN` or a `DecimalPlaces` of `16`, throws `ArgumentException`.
The user changes `Value` without replacing a binding, so a two-way binding survives every key, wheel notch and scrub.

## The text

`FormatString` is a standard or custom numeric format. While it is `null`, the field writes `DecimalPlaces` places, or up
to 15 significant digits when `DecimalPlaces` is `-1`. The decimal separator and the signs come from `Culture`, which
follows the current culture while it is `null`:

```xml
<tk:NumericUpDown Culture="de-DE" DecimalPlaces="2" Value="19.9" />  <!-- shows 19,90 -->
```

The field reads text that is a number, with white space and a sign around it. It reads no group separator and no
exponent, because a period that groups digits in German would turn `1.5` into `15`. A format that adds units or group
separators therefore shows that text until the user edits it, and then the user types a plain number. Typing a letter or
a second separator is refused as it is typed, a lone minus sign is allowed only while the range holds negative numbers,
and pasted text that is no number is refused.

## Keyboard and wheel

| Gesture | Effect |
| --- | --- |
| `Up`, `Down` | Step by `Increment`. |
| `PageUp`, `PageDown` | Step by the large step. |
| `Shift` with `Up`, `Down`, the wheel or a spinner click | Step by the large step. |
| `Ctrl+Home`, `Ctrl+End` | Go to `Minimum` or `Maximum`. Ctrl with another modifier, such as `Ctrl+Shift+Home`, stays with the text box. |
| `Enter` | Commit the typed text. The key stays unhandled, so the default button of a dialog still runs. |
| `Escape` | Put back the typed text. With nothing to put back, the key reaches the cancel button of a dialog. |
| Keyboard focus leaving the field | Commit the typed text, also when the focus goes to a toolbar, a menu or another window. |

The wheel steps once for each notch, and a wheel that reports less than a notch at a time adds up to one. `AllowMouseWheel`
turns the wheel off. `RequireFocusForMouseWheel` defaults to `true`, so a wheel over a field that does not hold the keyboard
focus is left to the page that scrolls, and a bound value does not change during a scroll. A host whose fields sit in a panel
that has no page to scroll sets it to `false`, and the wheel then steps the field under the pointer. A held
spinner button repeats after `RepeatDelay` and then every `RepeatInterval`; both are a `TimeSpan`, so XAML writes
`RepeatDelay="0:0:0.4"`, and `RepeatInterval` is at least one millisecond. The field gives its focus to its text box, so a label
with an access key can target it and Tab visits it once.

## Drag to scrub

A press on a field that is not focused, then a drag to either side, changes the value as it does in Blender and Unity.

1. The drag starts once the pointer has moved by the drag distance of the system, and `ScrubStarted` is raised.
2. The value moves in whole steps of the step in use: `Increment` for each pixel, the large step with `Shift`, and a tenth of
   `Increment` with `Ctrl`. `ScrubSensitivity` scales the travel. The part of a step that a move leaves is kept for the next
   move, so a display scale of 125% or 150%, which makes a pixel a fraction of a unit, never leaves a fraction in the value.
   A fine scrub of an integer field needs ten pixels for one unit.
3. Each step is a step of a key. The value stops at a limit, and a scrub that overshoots a limit answers a reverse at once.
   With `WrapAround`, a step past a limit lands on the other limit, so 0 to 359 goes from 359 to 0, and a `Shift` scrub stays
   on multiples of the large step after an upward wrap. A downward wrap lands on the maximum, which need not be one.
4. `ScrubCompleted` is raised when the button is released or the field loses the pointer.

A press without a drag focuses the field and selects its number, and a press on a focused field selects text as in any
text box. `AllowScrubbing` turns the drag off.

**The cursor wraps at the edge of the field.** While the button is held, a pointer that reaches the left or the right edge
moves to the other edge, so the drag never runs out of room. Pointer events that were queued before the move report
the old edge, and the field ignores them, so the jump is never counted as travel. A host that makes an undo step of a
scrub starts it at `ScrubStarted` and ends it at `ScrubCompleted`, because each step raises `ValueChanged`, whose
`OldValue` and `NewValue` hold the two numbers of the change.

## Screen readers

The field exposes a spinner with the range value pattern. The small change is `Increment`, the large change is the large
step, and a client that sets a number outside the range gets an `ArgumentOutOfRangeException` instead of a coerced
value. The name is the `AutomationProperties.Name` of the field, which the template gives to the text box too. The
spinner buttons are not in the automation tree, because the pattern steps the value.

## The look

The default template is a frame around a text box and two repeat buttons, and it reads the keys of
`NumericUpDownResourceKeys` for the frame, the text and the buttons in Light, Dark and Classic, which WPF loads under high
contrast. A key sets the brush of a state: hover, keyboard focus, a scrub in progress, or disabled. Override a key as
[the theming guide](ThemingGuide.md#change-a-few-keys) says, or retemplate the field. A template names its parts
`PART_Input` for a `TextBox`, and `PART_Increase` and `PART_Decrease` for the buttons. A template without `PART_Input`
leaves the field without text, and the field writes one trace warning for it.
