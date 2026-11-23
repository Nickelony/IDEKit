# Message box guide

`Nickelony.Toolkit.MessageBox` models a message box: the preset button sets, icons and outcomes of the Windows
message box, the host's own buttons, and the keys each button answers. `Nickelony.Toolkit.MessageBox.Wpf` and
`Nickelony.Toolkit.MessageBox.Avalonia` show it from one shared source, so both answer the same way.

A box has one lookless content control, `MessageBoxContent`, and two ways to show it: in a window of its own,
or as an overlay inside the window of its owner. This guide owns what a box answers and how a host customizes
it.

A message box asks one question and returns one answer. It can carry one line of text or a small form of the
host below its message, but it is not a dialog service: a window with several panes, a progress bar or a file
picker is the host's own.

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
An Avalonia owner may be any `TopLevel`: a `Window` owns a dialog, and a top level that is no window, such as the view
of a single-view application, shows the box as an overlay in its overlay layer. An Avalonia host adds the theme of the
package to its styles once, as the [theming guide](ThemingGuide.md) shows.

## Blocking and asynchronous calls

A WPF message box in a window is modal, as `System.Windows.MessageBox` is, so the WPF `MessageBoxWindow` also has `Show`
overloads with the shapes of `ShowAsync`. `Show` blocks until the user closes the box and returns the outcome itself,
for code that is not asynchronous:

```csharp
MessageBoxOutcome answer = MessageBoxWindow.Show(
    owner: this,
    message: "Delete the file?",
    buttons: MessageBoxButtons.YesNo,
    icon: MessageBoxIcon.Warning);
```

- **`Show` and `ShowAsync` answer the same.** `Show` returns the result of the task of `ShowAsync`, which is complete
  when the dialog returns, so the owner rule, the options, the roles and the argument checks cannot differ between the two.
- **`Show` shows a window only.** A window can run a modal loop on the thread of its caller and an overlay cannot, so
  `Show` throws `InvalidOperationException` for options that select `MessageBoxPresentationMode.Overlay`.
- **Avalonia has `ShowAsync` only.** An Avalonia dialog cannot block its thread, because the loop that shows it runs on
  that thread, so a caller awaits the task.
- **The owner is a WPF `Window`, or a native window handle.** A host whose owner is not a WPF window, such as a WinForms
  form, sets `OwnerHandle` in the options and passes `null` as the owner (see "A native window as the owner").

## What a close answers

The user can answer with a button, with Enter, with Escape or by closing the window. `MessageBoxButtonFactory.Create`
gives each preset button the keys it answers, and the box answers by those roles:

| Set | Enter | Escape and the close button |
| --- | --- | --- |
| `OK` | The button chosen by `defaultButton`. | `OK` |
| `OKCancel`, `YesNoCancel`, `RetryCancel`, `CancelTryContinue` | The button chosen by `defaultButton`. | `Cancel` |
| `YesNo`, `AbortRetryIgnore` | The button chosen by `defaultButton`. | Nothing: the window closes with `MessageBoxOutcome.None`. |

- **A default button the set lacks gives no button the default role.** `Button3` over an `OKCancel` set leaves Enter unanswered.
- **A host's own buttons name their roles.** `MessageBoxButton<TOutcome>` takes the content, an outcome of any
  struct, usually an enum, the `MessageBoxButtonRoles` and an optional style key.
- **A box that closes without a choice answers the cancel button's outcome.** That is the outcome of the
  button with the cancel role, or `default` when no button has that role.
- **The outcome type is the host's.** A save question that answers `Save`, `Discard` or `Keep` is clearer than `Yes`, `No` or
  `Cancel`, and the same box answers both.
- **The window and the overlay answer by one path.** `MessageBoxContent` turns a button, Enter or Escape into one
  outcome and raises it once, so the table holds for both presentations.

## Two presentations

`MessageBoxWindowOptions.Presentation` selects where the box shows.

| Mode | The box shows | Notes |
| --- | --- | --- |
| `Automatic` | In a window where the application has windows, and as an overlay where it has none. | The default. WPF always has windows. An Avalonia desktop lifetime has them, and a single-view lifetime, as on mobile or in a browser, has none. |
| `Window` | In a window of the operating system. | Where no window can open, the box shows as an overlay instead, so a box can always ask its question. |
| `Overlay` | In the overlay layer of the owner window: the adorner layer in WPF, the `OverlayLayer` in Avalonia. | `ShowAsync` only. The owner is the given owner, the active window, then the main window or the single view. An Avalonia owner that is no window gets an overlay in every mode, unless it has no overlay layer. |

- **The overlay dims the owner and keeps the focus in the box.** It swallows the pointer over the owner and
  cycles Tab within the box.
- **The overlay answers the keys of the box.** Escape answers by the cancel role, and Enter answers by the
  focused button or the default one. When the box closes, the focus returns to the element that had it.
- **The overlay reports a dialog to automation.** Its name is the caption of the box. It also disables the content of the
  owner while it shows, so an automation client cannot invoke a command behind the box. A content that the host had
  disabled stays disabled afterwards.
- **The overlay is a lookless control of its own.** `MessageBoxOverlay` holds the caption and the frame around
  the content, and a host that needs another frame retemplates it as it retemplates the content.
- **The overlay has keys of its own.** `MessageBoxOverlayBackground` paints the dimming layer, which is
  translucent so the owner stays readable. `MessageBoxOverlayFrameBackground`,
  `MessageBoxOverlayFrameBorderBrush` and `MessageBoxOverlayCaptionForeground` paint the frame and the
  caption.
- **The overlay keeps unused keys inside the box.** It keeps a key that no element of the box used, except the
  keys that type text and move the focus, so a shortcut or a function key never reaches the owner window.
- **Focus and typing stay in the box.** Tab and the arrows move the focus within the box, and a text field of
  the box takes its typing.
- **The settings that name a window apply to `Window` only.** They are `WindowStartupLocation`, `ShowInTaskbar`,
  `Topmost`, `ShowTitleBarIcon`, `OwnerHandle` and `WindowStyleOverrideKey`. The overlay centers itself in its owner.
- **The sound of a WPF box plays in both presentations.**

## Ask for text

`MessageBoxWindow.PromptAsync` asks for one line of text. It shows a text field below the message, an OK button and a
Cancel button, and answers a `MessageBoxPromptResult`:

```csharp
MessageBoxPromptResult result = await MessageBoxWindow.PromptAsync(
    owner: this,
    message: "Name of the new file:",
    caption: "New file",
    icon: MessageBoxIcon.Question,
    prompt: new MessageBoxPromptOptions
    {
        InitialValue = "Notes.txt",
        Placeholder = "File name",
        Validate = name => name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "A file name cannot contain \\ / : * ? \" < > or |." : null,
    });

if (result.Text is { } fileName)
    Create(fileName);
```

- **The answer carries the text or a cancellation.** `Outcome` is `OK` and `Text` is the text of the field when the user
  accepts. Escape, the Cancel button and the close button of the window answer `Cancel` with `Text` set to `null`.
- **`InitialValue` is selected when the box opens**, so typing replaces it. The field takes the focus in both presentations.
- **`Placeholder` shows while the field is empty.** An Avalonia box uses the placeholder text of its text box. A WPF box lays a text
  block over the field, which reads the key `MessageBoxContentInputPlaceholderForeground`.
- **`Validate` refuses a text.** It returns `null` for a text it accepts, and otherwise the message that shows
  below the field in the color of `MessageBoxContentInputErrorForeground`.
- **A refusal disables the OK button.** While `Validate` refuses, the OK button is disabled and Enter answers
  nothing. An empty string refuses the text and shows no message, which keeps an empty field quiet. The check
  runs on the UI thread after each change of the text.
- **The field has a name for automation.** It takes the message when the message is text, otherwise `Placeholder`, then the
  caption. A button without a name in the template of the field, such as the one that clears the text in a modern theme,
  takes `ClearLabel`, which defaults to `Clear`.
- **The prompt belongs to one call.** `MessageBoxPromptOptions` is an argument and not part of
  `DefaultOptions`, because the text, the hint and the check differ for every question.
- **A prompt takes the other options.** The labels, the presentation and the other options of the box apply to
  a prompt as to any other box, and `Labels.OK` names the accept button.
- **WPF blocks with `Prompt`**, which takes the same arguments and shows a modal window, as `Show` does for `ShowAsync`.

## Put a form of your own in the box

A host that needs more than one line, such as a sign-in form of two fields, passes its own control as the `input` of
`ShowAsync`. The box does not know the fields: the host builds them, checks them and reads them.

```csharp
var userName = new TextBox();
var password = new PasswordBox();
var form = CreateSignInForm(userName, password);

MessageBoxOutcome answer = await MessageBoxWindow.ShowAsync(
    owner: this,
    message: "Sign in to the server.",
    caption: "Sign in",
    buttons: MessageBoxButtons.OKCancel,
    icon: MessageBoxIcon.Information,
    defaultButton: MessageBoxDefaultButton.Button1,
    input: new MessageBoxInput(form, validate: () => userName.Text.Length == 0 ? "Enter a user name." : null));

if (answer == MessageBoxOutcome.OK)
    SignIn(userName.Text, password.Password);
```

- **The box lays the control out below the message** and keeps its icon, buttons, theme, Enter and Escape, in a window and
  in an overlay. The icon sits at the top of the message while the box has an input.
- **`Validate` gates the accept button.** The accept button is the button with the default role. While the
  check returns a message, the message shows below the control, the accept button is disabled, and Enter
  answers nothing.
- **`null` accepts, and an empty string refuses with no message.** A button without the default role, such as
  Cancel, answers as always, and a box whose buttons give none the default role gates nothing.
- **The box checks again when the control changes.** It checks when it opens, and when a change of text,
  password, selection or toggle bubbles up from the control. `MessageBoxInput.Revalidate` checks after a
  change that the host makes in code, and the accept button checks once more before it answers.
- **The line of the message is reserved**, so the box keeps its size as the message comes and goes, and a long message wraps
  at the least width of the input instead of widening the box.
- **The message is a live text to automation.** The default template lists it as text and announces it politely while it
  shows, and hides the reserved blank line. A template of the host that replaces `PART_InputMessage` decides for itself
  how the message reaches automation.
- **Focus starts in the first field.** The first control of the input that takes the focus gets it when the box opens, and
  a text box selects its text. In an overlay, Enter in a text box that accepts Return inserts the line break.
- **The input is a call argument.** A control has one parent, so a `MessageBoxInput` belongs to one box at a
  time, and the options record, which every box that reads it shares, holds none.
- **The box lets go of the control when it answers.** The host reads its fields then, and it can show the same
  input in a later box, such as a sign-in form after a refused password.

## Set the options once

`MessageBoxWindow.DefaultOptions` holds the options that every box without options of its own reads. A host assigns it
once at startup, and a change for one box is a `with` expression over it:

```csharp
// At startup: the texts of the buttons, for every box.
MessageBoxWindow.DefaultOptions = MessageBoxWindow.DefaultOptions with
{
    Labels = MessageBoxLabels.Default with { Yes = "_Ja", No = "_Nein" },
};

// For one box: an overlay in the owner window.
MessageBoxOutcome answer = await MessageBoxWindow.ShowAsync(
    owner: this,
    message: "Delete the file?",
    buttons: MessageBoxButtons.YesNo,
    icon: MessageBoxIcon.Warning,
    options: MessageBoxWindow.DefaultOptions with { Presentation = MessageBoxPresentationMode.Overlay });
```

- **The record is immutable.** A `with` expression copies it, so a box that is open keeps the options it started with and
  a box in construction never sees a half-changed default.
- **A box reads the default once**, when it is created, and an argument of `null` means `DefaultOptions`.
- **Each option validates itself when assigned**, so a `null` label set or an undefined enum value fails at the
  object initializer and not when the box opens.

`MessageBoxWindowOptions` holds what a box says and does, and no look:

- **Texts.** `Labels` replaces the texts of the preset buttons, and an underscore before a letter marks the access key. Automation
  reads the name of a button without the underscore.
- **Images.** `CustomIcon` shows an image for any box, also one without an icon. `QuestionIconOverride`,
  `ErrorIconOverride`, `WarningIconOverride` and `InformationIconOverride` replace the icon of one kind.
- **Glyphs.** A WPF box draws the glyphs when `UsePathIcons` is set. Otherwise it loads the modern system
  icons only when the application manifest depends on `Microsoft.Windows.Common-Controls` version 6, because
  the scaling call that loads them lives there, and without it the box falls back to the classic system icons.
- **Window.** `WindowStartupLocation`, `ShowInTaskbar`, `Topmost`, `ShowTitleBarIcon`, `WindowStyleOverrideKey`, and the
  native owner of a WPF box (see below).
- **Sound.** A WPF box plays the system sound of its icon; `PlaysSound` turns it off and `SoundOverride` replaces it.
- **Presentation and content.** `Presentation` selects the window or the overlay, and `ConfigureContent` receives the
  content before the box shows.

## Change the look

The look of a box is a theme. `MessageBoxContent` holds the icon, the message and the buttons, and its theme
gives the colors and the glyphs, in Light, Dark and high contrast. A host changes the look in the ways below,
and the [theming guide](ThemingGuide.md) owns how a key reaches the controls.

- **A key.** `MessageBoxResourceKeys` declares the keys of the theme, such as `MessageBoxContentBackground`
  and `MessageBoxContentInputErrorForeground` for the message of a failed input check, and
  `MessageBoxOverlayBackground` for the dimming layer of the overlay. A host sets a key in the resources of
  the application, the window or a dictionary of its own.
- **A style of the buttons.** The theme leaves `MessageBoxResourceKeys.MessageBoxContentButtonStyle` undefined. A WPF
  host defines a `Style` for `Button` under it, and an Avalonia host writes a style for the class
  `MessageBoxContentButtonStyleClass`, so the buttons of a message box look apart from the other buttons of the host.
- **A style of the text field of a prompt.** The theme leaves `MessageBoxResourceKeys.MessageBoxContentInputStyle` undefined. A WPF
  host defines a `Style` for `TextBox` under it, which the field looks up once it is loaded, and an Avalonia host writes a style
  for the class `MessageBoxContentInputStyleClass`, so a host restyles the field without searching the visual tree for it.
- **A button can take its own style.** The `MessageBoxButton<TOutcome>.StyleKey` of one button wins for that button. The
  button that answers Enter has `IsDefault` set, which a WPF button style triggers on and an Avalonia style selects as
  `Button[IsDefault=true]`.
- **A style of the window.** A WPF host defines a `Style` under
  `MessageBoxResourceKeys.MessageBoxWindowStyle`, and an Avalonia host styles the class
  `MessageBoxWindowStyleClass`.
- **`WindowStyleOverrideKey` names a style of the host.** A WPF implicit style for `Window` never reaches the
  derived type, so the key names a style the host owns in its place.
- **A property for one box.** `ConfigureContent` runs on the UI thread before the box shows, in both presentations, and
  receives the `MessageBoxContent`:

```csharp
MessageBoxOutcome answer = await MessageBoxWindow.ShowAsync(
    owner: this,
    message: "Delete the file?",
    buttons: MessageBoxButtons.YesNo,
    options: MessageBoxWindow.DefaultOptions with
    {
        ConfigureContent = content =>
        {
            content.MinButtonWidth = 110;
            content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left;
        },
    });
```

The properties of `MessageBoxContent` are grouped as follows.

- The sizes are `MaxIconWidth`, `MaxIconHeight`, `MinButtonWidth`, `MinButtonHeight`, `MaxTextWidth` and
  `MinInputWidth`.
- The spacings are `IconToMessageSpacing`, `ButtonSpacing`, `MessagePanelToButtonsPanelSpacing` and
  `MessageToInputSpacing`.
- The paddings are `Padding`, `MessagePanelPadding` and `ButtonsPanelPadding`.
- The orientations are `DialogContentOrientation`, `MessagePanelOrientation` and `ButtonsPanelOrientation`.
- The alignments are `Horizontal...Alignment` and `Vertical...Alignment` of the message panel, the buttons,
  the icon and the message, and `HorizontalButtonContentAlignment` and `VerticalButtonContentAlignment` of the
  content of a button.
- The surface is `Background`, `Foreground`, `BorderBrush`, `BorderThickness` and `CornerRadius`, and
  `ButtonsPanelBackground` paints the buttons panel.

The default of each is the one its toolkit has always had: a WPF box is compact with system icons, and an
Avalonia box has wider buttons. `HasInput` is a state and no setting: a WPF style triggers on it and an
Avalonia theme selects `:has-input`, as the default theme does to put the icon at the top.

A host that needs another structure retemplates: WPF sets `Template` of the content, and Avalonia sets `Theme` to a
`ControlTheme` that declares its own template. The remarks of `MessageBoxContent` list the parts that the default
template names, and [the theming guide](ThemingGuide.md#include-a-theme) says what a template that lacks a part does.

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
- **A native owner has no overlay.** The overlay lives in a WPF window, so a box with a handle shows in a window.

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

## Migrating from the original libraries

The settings of `CMessageBox` (CustomMessageBox.WPF) and `MessageBox` (CustomMessageBox.Avalonia) were static members
and instance properties. Each has a home in this package: an option for what a box says and does, a key or a property of
the content for its look, or the `ConfigureContent` hook for one box. A static default becomes the
`MessageBoxWindow.DefaultOptions` of the host for an option, and a key in the application resources for a look.

| Original | Now |
| --- | --- |
| `OKText`, `YesText`, `NoText`, `AbortText`, `RetryText`, `IgnoreText`, `CancelText`, `TryAgainText`, `ContinueText` | The option `Labels` |
| `QuestionPathIconGeometry`, `ErrorPathIconGeometry`, `WarningPathIconGeometry`, `InformationPathIconGeometry` | The keys `MessageBoxContentQuestionIconGeometry`, `MessageBoxContentErrorIconGeometry`, `MessageBoxContentWarningIconGeometry`, `MessageBoxContentInformationIconGeometry` |
| `QuestionPathIconBrush`, `ErrorPathIconBrush`, `WarningPathIconBrush`, `InformationPathIconBrush` | The keys `MessageBoxContentQuestionIconBrush`, `MessageBoxContentErrorIconBrush`, `MessageBoxContentWarningIconBrush`, `MessageBoxContentInformationIconBrush` |
| `QuestionIconOverride`, `ErrorIconOverride`, `WarningIconOverride`, `InformationIconOverride` | The options of the same names |
| `Show` with an image as the icon | The option `CustomIcon` |
| `PlaySoundsByDefault`, `SoundOverride` | The options `PlaysSound`, `SoundOverride` |
| `UsePathIconsByDefault`, `ShowTitleBarIconByDefault`, `ShowInTaskbarByDefault`, `TopmostByDefault` | The options `UsePathIcons`, `ShowTitleBarIcon`, `ShowInTaskbar`, `Topmost` |
| `DefaultWindowStartupLocation` | The option `WindowStartupLocation` |
| `DefaultPadding` | The property `Padding` of the content |
| `DefaultMessagePanelPadding`, `DefaultButtonsPanelPadding` | The properties `MessagePanelPadding`, `ButtonsPanelPadding` |
| `DefaultButtonsPanelBackground` | The key `MessageBoxContentButtonsPanelBackground`, or the property `ButtonsPanelBackground` |
| `DefaultMaxIconWidth`, `DefaultMaxIconHeight`, `DefaultMinButtonWidth`, `DefaultMinButtonHeight` | The properties `MaxIconWidth`, `MaxIconHeight`, `MinButtonWidth`, `MinButtonHeight` |
| `DefaultIconToMessageSpacing`, `DefaultButtonSpacing`, `DefaultMessagePanelToButtonsPanelSpacing` | The properties of the same names without `Default` |
| `DefaultHorizontalButtonContentAlignment`, `DefaultVerticalButtonContentAlignment` | The properties `HorizontalButtonContentAlignment`, `VerticalButtonContentAlignment` |
| `DefaultDialogContentOrientation`, `DefaultMessagePanelOrientation`, `DefaultButtonsPanelOrientation` | The properties `DialogContentOrientation`, `MessagePanelOrientation`, `ButtonsPanelOrientation` |
| `DefaultHorizontal...Alignment` and `DefaultVertical...Alignment` of the message panel, buttons panel, icon and message | The properties of the same names without `Default` |
| `WindowStyleOverride`, a `Style` | The option `WindowStyleOverrideKey`, the key of a style the host owns |
| `ButtonStyleOverride`, a `Style` | A style under the key `MessageBoxContentButtonStyle` |
| `WINDOW_STYLE_KEY` (`WINDOW_STYLE_CLASS`) | The key `MessageBoxWindowStyle` (WPF) or the class `MessageBoxWindowStyleClass` (Avalonia) |
| `BUTTON_STYLE_KEY` (`BUTTON_STYLE_CLASS`) | The key `MessageBoxContentButtonStyle` (WPF) or the class `MessageBoxContentButtonStyleClass` (Avalonia) |
| `defaultButtonClassNames` | The `IsDefault` state of the button that answers Enter, which a button style selects |
| `CMessageBoxButton.SpecialRole`, `StyleKey` (`MessageBoxButton.ClassNames`) | `MessageBoxButton<TOutcome>.Roles`, `StyleKey` |
| A property set on an instance before `Show` | `ConfigureContent`, which receives the `MessageBoxContent` of that box |
| `Show`, which blocks in WPF and returns a task in Avalonia | `Show` in WPF, `ShowAsync` in both |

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
  box closes without a choice; give one button `MessageBoxButtonRoles.Cancel` to answer Escape.

## What stays out

- The package ships no file picker, progress window or any other dialog, and its form is a control of the host. A
  window that asks several questions or needs commands of its own is the host's.
- `Nickelony.Toolkit.MessageBox` has no UI dependency, so a host can map and test its answers without a window.
- A style or a theme is never passed to one call, because it would replace the whole look and needs a type of one engine;
  `ConfigureContent` sets the property that differs.
