# Message box guide

`Nickelony.Toolkit.MessageBox` models a message box: the preset button sets, icons and outcomes of the Windows message
box, the host's own buttons, and the keys each button answers. `Nickelony.Toolkit.MessageBox.Wpf` and
`Nickelony.Toolkit.MessageBox.Avalonia` show it as a window from one shared source, so both answer the same way. This guide
owns what a window answers and why. A message box asks one question and returns one answer, so it is not a dialog service:
a window with fields, a progress bar or a file picker is the host's own.

## Example

```csharp
using Nickelony.Toolkit.MessageBox;
using Nickelony.Toolkit.MessageBox.Wpf;

MessageBoxOutcome answer = await MessageBoxWindow.ShowAsync(
    owner: this,
    message: "Save the changes to Sample.cs?",
    caption: "Unsaved changes",
    buttons: MessageBoxButtons.YesNoCancel,
    icon: MessageBoxIcon.Question,
    defaultButton: MessageBoxDefaultButton.Button1);

if (answer == MessageBoxOutcome.Yes)
    Save();
```

The Avalonia call is the same with `using Nickelony.Toolkit.MessageBox.Avalonia;`. The owner is the window the box belongs
to; `null` means the active window of the application, then its main window, and a box with neither centers on the screen.

## What a close answers

A person can answer with a button, with Enter, with Escape or by closing the window. `MessageBoxButtonFactory.Create`
gives each preset button the keys it answers, and the window answers by those roles:

| Set | Enter | Escape and the close button |
| --- | --- | --- |
| `OK` | The button chosen by `defaultButton`. | `OK` |
| `OKCancel`, `YesNoCancel`, `RetryCancel`, `CancelTryContinue` | The button chosen by `defaultButton`. | `Cancel` |
| `YesNo`, `AbortRetryIgnore` | The button chosen by `defaultButton`. | Nothing: the window closes with `MessageBoxOutcome.None`. |

- **A default button the set lacks gives no button the default role.** `Button3` over an `OKCancel` set leaves Enter unanswered.
- **A host's own buttons name their roles.** `MessageBoxButton<TOutcome>` takes the content, an outcome of any enum, the
  `MessageBoxButtonRoles` and an optional style key. A window that closes without a choice answers the outcome of the
  button with the cancel role, or the default value of the enum when none has it.
- **The outcome type is the host's.** A save question that answers `Save`, `Discard` or `Keep` is clearer than `Yes`, `No` or
  `Cancel`, and the same window answers both.

## Translating the buttons

`MessageBoxLabels` holds the text of each preset button. A host replaces the texts it needs and passes them in
`MessageBoxWindowOptions.Labels`; an underscore before a letter marks the access key. To translate from
`Nickelony.Toolkit.Localization`, read the texts from the localizer when the box opens:

```csharp
MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with
{
    Labels = MessageBoxLabels.Default with { Yes = localizer["Common.Yes"], No = localizer["Common.No"], Cancel = localizer["Common.Cancel"] },
};
```

## Look and theme

The window keeps the look of each toolkit. A WPF window is a dialog with the system icons, the bar of buttons on the
control color, and the sound of its icon. An Avalonia window draws vector icons in a padded panel, with wider buttons.
A text message wraps at a fixed width, and any other object is shown as the content.

A theme restyles the window by key. WPF looks `MessageBoxWindow.WindowStyleKey` and `MessageBoxWindow.ButtonStyleKey` up as
resource keys of `Style`, and a button's `StyleKey` takes precedence for that button. Avalonia adds the same keys as style
classes. The layout itself is not configurable: a host that wants another layout builds its own window.

## What stays out

- The package ships no file picker, input box, progress window or any other dialog. A window that asks more than one
  question is the host's.
- `Nickelony.Toolkit.MessageBox` has no UI dependency, so a host can map and test its answers without a window.
