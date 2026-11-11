# Message box guide

`Nickelony.Toolkit.MessageBox` models a message box: the preset button sets, icons and outcomes of the Windows message
box, the host's own buttons, and the keys each button answers. `Nickelony.Toolkit.MessageBox.Wpf` and
`Nickelony.Toolkit.MessageBox.Avalonia` show it as a window from one shared source, so both answer the same way, and
both take one `MessageBoxWindowOptions` record for the look and the behavior of a box. This guide owns what a window
answers and how a host customizes it. A message box asks one question and returns one answer, so it is not a dialog
service: a window with fields, a progress bar or a file picker is the host's own.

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

## Blocking and asynchronous calls

A WPF message box is modal, as `System.Windows.MessageBox` is, so the WPF `MessageBoxWindow` also has `Show` overloads
with the shapes of `ShowAsync`. `Show` blocks until the person closes the box and returns the outcome itself, for code
that is not asynchronous:

```csharp
MessageBoxOutcome answer = MessageBoxWindow.Show(
    owner: this,
    message: "Delete the file?",
    buttons: MessageBoxButtons.YesNo,
    icon: MessageBoxIcon.Warning);
```

- **`Show` and `ShowAsync` answer the same.** `Show` returns the result of the task of `ShowAsync`, which is complete
  when the dialog returns, so the owner rule, the options, the roles and the argument checks cannot differ between the two.
- **Avalonia has `ShowAsync` only.** An Avalonia dialog cannot block its thread, because the loop that shows it runs on
  that thread, so a caller awaits the task.
- **The owner is a WPF `Window`, or a native window handle.** A host whose owner is not a WPF window, such as a WinForms
  form, sets `OwnerHandle` in the options and passes `null` as the owner (see "A native window as the owner").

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

## Set the look once

`MessageBoxWindow.DefaultOptions` holds the options that every box without options of its own reads. A host assigns it
once at startup, and a change for one box is a `with` expression over it:

```csharp
// At startup: wider buttons and a dark bar behind them, for every box.
MessageBoxWindow.DefaultOptions = MessageBoxWindow.DefaultOptions with
{
    MinButtonWidth = 110,
    ButtonsPanelBackground = new SolidColorBrush(Color.FromRgb(0x39, 0x3C, 0x3E)),
};

// For one box: the buttons move to the left, and the default stays as it is.
MessageBoxOutcome answer = await MessageBoxWindow.ShowAsync(
    owner: this,
    message: "Delete the file?",
    buttons: MessageBoxButtons.YesNo,
    icon: MessageBoxIcon.Warning,
    options: MessageBoxWindow.DefaultOptions with { HorizontalButtonsPanelAlignment = HorizontalAlignment.Left });
```

- **The record is immutable.** A `with` expression copies it, so a box that is open keeps the options it started with and
  a box in construction never sees a half-changed default.
- **A box reads the default once**, when it is created, and an argument of `null` means `DefaultOptions`.
- **Each option validates itself when assigned**, so a negative size, a `null` brush or an undefined enum value fails at the
  object initializer and not when the window opens.
- **The settings of the two toolkits share their names.** Code that builds options compiles against either window with
  only the namespace changed, apart from the settings of one toolkit (see the table below).

## What the options set

`MessageBoxWindowOptions` documents each option and its default. The areas it covers:

- **Texts.** `Labels` replaces the texts of the preset buttons, and an underscore before a letter marks the access key.
- **Icons.** The icon is a system icon in WPF and a vector glyph in Avalonia. `MaxIconWidth` and `MaxIconHeight` size the
  area, `...PathIconGeometry` and `...PathIconBrush` redraw a glyph, `...IconOverride` replaces the icon of one kind with
  an image, and `CustomIcon` shows an image for any box, also one without an icon. A WPF window draws the glyphs when
  `UsePathIcons` is set, and loads the modern system icons only when the application manifest depends on
  `Microsoft.Windows.Common-Controls` version 6, because the scaling call that loads them lives there; without it the
  window falls back to the classic system icons.
- **Layout.** The orientation of the dialog, of the message panel and of the buttons, the alignment of each part, the
  spacing, the paddings, the minimum size of a button and the width at which a text message wraps.
- **Window.** The startup location, whether the box has a taskbar button, whether it stays on top, and whether the title
  bar shows the icon of the owner. A WPF window also takes a native owner (see below).
- **Sound.** A WPF window plays the system sound of its icon; `PlaysSound` turns it off and `SoundOverride` replaces it.
- **Theming.** `DefaultButtonStyleKey` lets the button that answers Enter stand out, and `WindowStyleOverrideKey` and
  `ButtonStyleOverrideKey` name a style in place of the themed one.

A setting of one toolkit exists only there, because the other toolkit has nothing it could change:

| WPF only | Avalonia only |
| --- | --- |
| `UsePathIcons`, `PlaysSound`, `SoundOverride`, `OwnerHandle` | `MessagePanelToButtonsPanelSpacing` |
| `MessagePanelPadding`, `ButtonsPanelPadding`, `ButtonsPanelBackground` | `HorizontalButtonContentAlignment`, `VerticalButtonContentAlignment` |

A default can differ between the toolkits, because each window keeps the look of its toolkit: a WPF window has system
icons, a bar of buttons on the control color and a window padding of zero, and an Avalonia window draws vector icons in a
padded panel with wider buttons.

## A native window as the owner

A WPF box inside a host built on WinForms or Win32 names its owner by handle:

```csharp
MessageBoxOutcome answer = MessageBoxWindow.Show(
    owner: null,
    message: "Close without saving?",
    buttons: MessageBoxButtons.YesNo,
    options: MessageBoxWindow.DefaultOptions with { OwnerHandle = form.Handle });
```

- **The window owns the box.** The box stays above it, and the startup location `CenterOwner` centers the box on it.
- **A WPF owner wins.** A call with an `owner` window ignores the handle.
- **A handle skips the search for an owner.** Without a WPF owner the box does not fall back to the active WPF window.
- **A handle that is no window is ignored.** The box opens unowned and centers on the screen.

## Translating the buttons

`MessageBoxLabels` holds the text of each preset button. A host replaces the texts it needs and assigns them in
`MessageBoxWindowOptions.Labels`. To translate from `Nickelony.Toolkit.Localization`, read the texts from the localizer
when the application starts or when its language changes:

```csharp
MessageBoxWindow.DefaultOptions = MessageBoxWindow.DefaultOptions with
{
    Labels = MessageBoxLabels.Default with { Yes = localizer["Common.Yes"], No = localizer["Common.No"], Cancel = localizer["Common.Cancel"] },
};
```

## Theming through styles

A theme restyles the window by key, and the keys are `MessageBoxWindow.WindowStyleKey` and
`MessageBoxWindow.ButtonStyleKey`.

- **WPF** looks both up as resource keys of `Style`. A button's own `StyleKey` takes precedence for that button, then
  `ButtonStyleOverrideKey`, then `ButtonStyleKey`. `WindowStyleOverrideKey` replaces the key of the window.
- **Avalonia** adds the keys as style classes of the window and of every button. A key of a button, `ButtonStyleOverrideKey`
  and `DefaultButtonStyleKey` add their space-separated names as further classes, so a style such as `Button.accent`
  applies to the buttons that carry the class.

A style is named and never passed as an object, because an Avalonia style can have only one parent and a message box
opens many times.

## Migrating from the original libraries

The settings of `CMessageBox` (CustomMessageBox.WPF) and `MessageBox` (CustomMessageBox.Avalonia) were static members
and instance properties. Each became an option with the same effect, and a static default became the
`MessageBoxWindow.DefaultOptions` of the host.

| Original | Option |
| --- | --- |
| `OKText`, `YesText`, `NoText`, `AbortText`, `RetryText`, `IgnoreText`, `CancelText`, `TryAgainText`, `ContinueText` | `Labels` |
| `QuestionPathIconGeometry` and `QuestionPathIconBrush`, and the same pair for `Error`, `Warning` and `Information` | The same names |
| `QuestionIconOverride`, `ErrorIconOverride`, `WarningIconOverride`, `InformationIconOverride` | The same names |
| `Show` with an image as the icon | `CustomIcon` |
| `PlaySoundsByDefault`, `SoundOverride` | `PlaysSound`, `SoundOverride` |
| `UsePathIconsByDefault`, `ShowTitleBarIconByDefault`, `ShowInTaskbarByDefault`, `TopmostByDefault` | `UsePathIcons`, `ShowTitleBarIcon`, `ShowInTaskbar`, `Topmost` |
| `DefaultPadding`, `DefaultWindowStartupLocation` | `WindowPadding`, `WindowStartupLocation` |
| `DefaultMessagePanelPadding`, `DefaultButtonsPanelPadding`, `DefaultButtonsPanelBackground` | `MessagePanelPadding`, `ButtonsPanelPadding`, `ButtonsPanelBackground` |
| `DefaultMaxIconWidth`, `DefaultMaxIconHeight`, `DefaultMinButtonWidth`, `DefaultMinButtonHeight` | `MaxIconWidth`, `MaxIconHeight`, `MinButtonWidth`, `MinButtonHeight` |
| `DefaultIconToMessageSpacing`, `DefaultButtonSpacing`, `DefaultMessagePanelToButtonsPanelSpacing` | The same names without `Default` |
| `DefaultHorizontalButtonContentAlignment`, `DefaultVerticalButtonContentAlignment` | `HorizontalButtonContentAlignment`, `VerticalButtonContentAlignment` |
| `DefaultDialogContentOrientation`, `DefaultMessagePanelOrientation`, `DefaultButtonsPanelOrientation` | `DialogContentOrientation`, `MessagePanelOrientation`, `ButtonsPanelOrientation` |
| `DefaultHorizontal...Alignment` and `DefaultVertical...Alignment` of the message panel, buttons panel, icon and message | The same names without `Default` |
| `WindowStyleOverride`, `ButtonStyleOverride`, a `Style` | `WindowStyleOverrideKey`, `ButtonStyleOverrideKey`, the key of a style |
| `WINDOW_STYLE_KEY` and `BUTTON_STYLE_KEY` (`WINDOW_STYLE_CLASS` and `BUTTON_STYLE_CLASS`) | `MessageBoxWindow.WindowStyleKey`, `MessageBoxWindow.ButtonStyleKey` |
| `defaultButtonClassNames` | `DefaultButtonStyleKey` |
| `CMessageBoxButton.SpecialRole`, `StyleKey` (`MessageBoxButton.ClassNames`) | `MessageBoxButton<TOutcome>.Roles`, `StyleKey` |
| `Show`, which blocks in WPF and returns a task in Avalonia | `Show` in WPF, `ShowAsync` in both |

A property that a host set on a `CMessageBox` or `MessageBox` instance before showing it, such as `MaxIconWidth` or
`HorizontalButtonsPanelAlignment`, moves into the options of that call.

A call that built the box, set its properties and showed it with custom buttons becomes one call. This host, a WinForms
application with WPF message boxes, asks a question with three buttons and reads the answer in code that is not
asynchronous:

```csharp
// Before: CustomMessageBox.WPF
var messageBox = new CMessageBox(
    "Visual Studio Code is not installed. Would you like to install it now?",
    "VSCode not found",
    CMessageBoxIcon.Question);

SetMessageBoxOwner(messageBox, dialogOwner);

CMessageBoxResult result = messageBox.Show(
    new CMessageBoxButton<CMessageBoxResult>("Yes", CMessageBoxResult.Yes),
    new CMessageBoxButton<CMessageBoxResult>("No", CMessageBoxResult.No),
    new CMessageBoxButton<CMessageBoxResult>("Select Code.exe file...", CMessageBoxResult.Continue));

// After: Nickelony.Toolkit.MessageBox.Wpf
MessageBoxOutcome result = MessageBoxWindow.Show(
    owner: null,
    message: "Visual Studio Code is not installed. Would you like to install it now?",
    caption: "VSCode not found",
    icon: MessageBoxIcon.Question,
    buttons:
    [
        new MessageBoxButton<MessageBoxOutcome>("Yes", MessageBoxOutcome.Yes),
        new MessageBoxButton<MessageBoxOutcome>("No", MessageBoxOutcome.No),
        new MessageBoxButton<MessageBoxOutcome>("Select Code.exe file...", MessageBoxOutcome.Continue),
    ],
    options: MessageBoxWindow.DefaultOptions with { OwnerHandle = dialogOwner.Handle });
```

- **The owner moves into the options.** `dialogOwner` is a WinForms window here. The original set its handle through
  `WindowInteropHelper`, and `OwnerHandle` takes that handle; a host whose owner is a WPF `Window` passes it as `owner`.
- **The outcome type is a choice.** `MessageBoxOutcome` has `Yes`, `No` and `Continue`, and a host that prefers its own
  enum passes it as the outcome type of the buttons.
- **Roles are optional.** A set of buttons without a cancel role answers the default value of the outcome type when the
  window closes without a choice; give one button `MessageBoxButtonRoles.Cancel` to answer Escape.

## What stays out

- The package ships no file picker, input box, progress window or any other dialog. A window that asks more than one
  question is the host's.
- `Nickelony.Toolkit.MessageBox` has no UI dependency, so a host can map and test its answers without a window.
