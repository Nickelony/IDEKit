# Message box guide

`Nickelony.Toolkit.MessageBox` models a message box: the preset button sets, icons and outcomes of the Windows
message box, the host's own buttons, and the keys each button answers. `Nickelony.Toolkit.MessageBox.Wpf` and
`Nickelony.Toolkit.MessageBox.Avalonia` build it from one shared source, so both answer the same way.

A box has one lookless content control, `MessageBoxContent`, which `Nickelony.Toolkit.Modal` shows in a window of its own
or as an overlay inside the window of its owner. The [modal guide](ModalGuide.md) owns the window, the overlay, the owner
and the keys, and this guide owns what a box answers and how a host customizes it.

A message box asks one question and returns one answer. It can carry one line of text or a small form of the
host below its message, but it is not a dialog service: a window with several panes, a progress bar or a file
picker is the host's own.

## Example

```csharp
using Nickelony.Toolkit.MessageBox;
using Nickelony.Toolkit.MessageBox.Wpf;

MessageBoxOutcome answer = await MessageBoxPresenter.ShowAsync(
    owner: this,
    message: "Save the changes to Sample.cs?",
    caption: "Unsaved changes",
    buttons: MessageBoxButtons.YesNoCancel,
    icon: MessageBoxIcon.Question);

if (answer == MessageBoxOutcome.Yes)
    Save();
```

Enter answers the first button unless the call names another with `defaultButton`; `MessageBoxDefaultButton.None` leaves Enter
without an answer, and a question that is risky to confirm names the second button.

The Avalonia call is the same with `using Nickelony.Toolkit.MessageBox.Avalonia;`. The owner is the window the box belongs
to; `null` means the active window of the application, then its main window, and a box with neither centers on the screen.
An Avalonia owner may be any `TopLevel`: a `Window` owns a dialog, and a top level that is no window, such as the view
of a single-view application, shows the box as an overlay in its overlay layer. An Avalonia host adds the theme of the
package to its styles once, as the [theming guide](ThemingGuide.md) shows.

## Asking from a view model

A view model that has no window at hand asks through `IMessageBoxService` of `Nickelony.Toolkit.MessageBox`, which names no
owner. `MessageBoxService` of each engine implements it over `MessageBoxPresenter`, and asks an optional
`IMessageBoxOwnerResolver<TOwner>` for the window of each box; with no resolver the box belongs to the active window, and
without one the main window.

```csharp
IMessageBoxService messageBoxes = new MessageBoxService(ownerResolver: new ShellOwnerResolver());

MessageBoxOutcome answer = await messageBoxes.ShowAsync("Delete the file?", "Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
```

- **The service shows one look.** Its constructor takes the `MessageBoxPresentationOptions` of every box, or reads
  `MessageBoxPresenter.DefaultOptions` for each box when it takes none.
- **The calls are the asynchronous ones.** The preset `ShowAsync`, the generic `ShowAsync` with the buttons of the host, and
  `PromptAsync` each take a `CancellationToken`, and answer as the presenter does. The blocking `Show`, the `MessageBoxInput`
  and the options of one call stay with the static presenter, for a host that has the window at hand.

## Blocking and asynchronous calls

A WPF message box in a window is modal, as `System.Windows.MessageBox` is, so the WPF `MessageBoxPresenter` also has `Show`
overloads with the shapes of `ShowAsync`. `Show` blocks until the user closes the box and returns the outcome itself,
for code that is not asynchronous:

```csharp
MessageBoxOutcome answer = MessageBoxPresenter.Show(
    owner: this,
    message: "Delete the file?",
    buttons: MessageBoxButtons.YesNo,
    icon: MessageBoxIcon.Warning);
```

- **`Show` and `ShowAsync` answer the same.** `Show` returns the result of the task of `ShowAsync`, which is complete
  when the dialog returns, so the owner rule, the options, the roles and the argument checks cannot differ between the two.
- **`Show` shows a window only.** A window can run a modal loop on the thread of its caller and an overlay cannot, so
  `Show` throws `InvalidOperationException` for options whose `Modal` selects `ModalPresentationMode.Overlay`.
- **Avalonia has `ShowAsync` only.** An Avalonia dialog runs no loop of its own on the thread of its caller, so a call
  that blocked on its task would wait forever, and a caller awaits the task.
- **A window that is not modal cannot be waited for.** `Show` also throws `InvalidOperationException` for options whose
  `Modal` clears `IsModal`, because such a window returns before the user answers. `ShowAsync` shows it.
- **The owner is a WPF `Window`, or a native window.** A host whose owner is not a WPF window, such as a WinForms
  form, sets `NativeOwner` in `Modal` of the options and passes `null` as the owner (see "A native window as the owner").

## What a close answers

The user can answer with a button, with Enter, with Escape or by closing the window. `MessageBoxButtonFactory.Create`
gives each preset button the keys it answers, and the box answers by those roles:

| Set | Enter | Escape and the close button |
| --- | --- | --- |
| `OK` | The button chosen by `defaultButton`, which is the first button unless set. | `OK` |
| `OKCancel`, `YesNoCancel`, `RetryCancel`, `CancelTryContinue` | The button chosen by `defaultButton`, which is the first button unless set. | `Cancel` |
| `YesNo`, `AbortRetryIgnore` | The button chosen by `defaultButton`, which is the first button unless set. | Escape does nothing, because no button has the cancel role. Only the close button of the window dismisses the box, with `MessageBoxOutcome.None`. |

- **A default button the set lacks gives no button the default role.** `Button3` over an `OKCancel` set leaves Enter unanswered,
  and so does `MessageBoxDefaultButton.None`, which is an explicit opt-out.
- **A host's own buttons name their roles.** `MessageBoxButton<TOutcome>` takes the content, an outcome of any
  struct, usually an enum, the `ModalButtonRoles` of `Nickelony.Toolkit.Modal` and an optional style key.
- **A box that closes without a choice answers the cancel button's outcome.** That is the outcome of the
  button with the cancel role, or `default` when no button has that role (`MessageBoxOutcome.None` for the Yes and No set and
  the Abort, Retry and Ignore set). A host enum whose zero member is a real answer, such as `Save`, gives one button the
  cancel role.
- **A host's own buttons need at least one button.** `ShowAsync` and `Show` throw `ArgumentException` for an empty list,
  because the user could not answer. The generic overloads take their arguments in the order of the preset overload: the
  caption, the buttons, then the icon.

- **The outcome type is the host's.** A save question that answers `Save`, `Discard` or `Keep` is clearer than `Yes`, `No` or
  `Cancel`, and the same box answers both.
- **The window and the overlay answer by one path.** `MessageBoxContent` turns a button, Enter or Escape into one
  outcome and raises it once, so the table holds for both presentations.

## Canceling a box

The preset calls, the prompt and the generic call that takes an input take a `CancellationToken` as their last argument. Canceling it closes the box, and the task, or the blocking
`Show`, then throws `OperationCanceledException`, as the framework members that take a token do. A token that is canceled
before the call shows nothing. A user who answered first keeps the answer, so the token never replaces a choice.

- **The box throws and the modal does not.** The outcome type of a box names the answer of the user, so it has no member for
  a box that ended another way, and a host enum of its own could not hold one either. `ModalPresenter` of the
  [modal guide](ModalGuide.md) answers with the dismissed result of its session, which the host chose, so it cancels through
  `ModalSession.TryDismiss` and does not throw.
## Two presentations

`MessageBoxPresentationOptions.Modal` holds the `ModalOptions` of the box, and its `Presentation` selects where the box shows:
`Automatic`, `Window` or `Overlay`. The [modal guide](ModalGuide.md#presentation) says what each mode does, which owner the
box takes, and how the overlay dims the owner, keeps the focus and answers Enter and Escape. This guide adds what is
specific to a box:

- **The box answers the same in both presentations.** The window and the overlay close when the session of the box ends, so
  the table of what a close answers holds for both.
- **`Overlay` is `ShowAsync` only.** A window can run a modal loop on the thread of its caller and an overlay cannot, so
  `Show` throws for `ModalPresentationMode.Overlay`.
- **The settings that name a window apply to `Window` only.** They are the window members of `ModalOptions`:
  `WindowStartupLocation`, `ShowInTaskbar`, `Topmost`, `ShowTitleBarIcon`, `IsModal`, `NativeOwner` and
  `WindowStyleKey` (WPF) or `WindowStyleClasses` (Avalonia).
- **The sound of a WPF box plays in both presentations.** The box plays it from the `Opened` hook of the modal options,
  after any hook of the host.

## Ask for text

`MessageBoxPresenter.PromptAsync` asks for one line of text. It shows a text field below the message, an OK button and a
Cancel button, and answers a `MessageBoxPromptResult`:

```csharp
MessageBoxPromptResult result = await MessageBoxPresenter.PromptAsync(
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
  takes `Labels.Clear` of the presentation options, which defaults to `Clear`.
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

MessageBoxOutcome answer = await MessageBoxPresenter.ShowAsync(
    owner: this,
    message: "Sign in to the server.",
    caption: "Sign in",
    buttons: MessageBoxButtons.OKCancel,
    icon: MessageBoxIcon.Information,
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

`MessageBoxPresenter.DefaultOptions` holds the options that every box without options of its own reads. A host assigns it
once at startup, and a change for one box is a `with` expression over it:

```csharp
// At startup: the texts of the buttons, for every box.
MessageBoxPresenter.DefaultOptions = MessageBoxPresenter.DefaultOptions with
{
    Labels = MessageBoxLabels.Default with { Yes = "_Ja", No = "_Nein" },
};

// For one box: an overlay in the owner window.
MessageBoxOutcome answer = await MessageBoxPresenter.ShowAsync(
    owner: this,
    message: "Delete the file?",
    buttons: MessageBoxButtons.YesNo,
    icon: MessageBoxIcon.Warning,
    options: MessageBoxPresenter.DefaultOptions with
    {
        Modal = ModalOptions.Default with { Presentation = ModalPresentationMode.Overlay },
    });
```

- **The record is immutable.** A `with` expression copies it, so a box that is open keeps the options it started with and
  a box in construction never sees a half-changed default.
- **A box reads the default once**, when it is created, and an argument of `null` means `DefaultOptions`.
- **Each option validates itself when assigned**, so a `null` label set or an undefined enum value fails at the
  object initializer and not when the box opens.

`MessageBoxPresentationOptions` holds what a box says and does, and no look:

- **Texts.** `Labels` replaces the texts of the preset buttons, and an underscore before a letter marks the access key. Automation
  reads the name of a button without the underscore.
- **Images.** `CustomIcon` shows an image for any box, also one without an icon. `QuestionIconOverride`,
  `ErrorIconOverride`, `WarningIconOverride` and `InformationIconOverride` replace the icon of one kind.
- **Glyphs.** A WPF box draws the glyphs when `UsePathIcons` is set. Otherwise it loads the modern system
  icons only when the application manifest depends on `Microsoft.Windows.Common-Controls` version 6, because
  the scaling call that loads them lives there, and without it the box falls back to the classic system icons.
- **Window.** `Modal` holds the presentation, the startup location, the taskbar button, the stacking, the title bar icon,
  the style of the window and the native owner of a WPF box (see below).
- **Sound.** A WPF box plays the system sound of its icon; `PlaySound` turns it off and `SoundOverride` replaces it.
- **Content.** `ConfigureContent` receives the content before the box shows.

## Change the look

The look of a box is a theme. `MessageBoxContent` holds the icon, the message and the buttons, and its theme
gives the colors and the glyphs, in Light, Dark and high contrast. A host changes the look in the ways below,
and the [theming guide](ThemingGuide.md) owns how a key reaches the controls.

- **A key.** `MessageBoxResourceKeys` declares the keys of the theme, such as `MessageBoxContentBackground`
  and `MessageBoxContentInputErrorForeground` for the message of a failed input check, and
  `MessageBoxContentButtonsPanelBackground` for the bar behind the buttons. The overlay and the window that show the box
  take their keys from `ModalResourceKeys`, such as `ModalOverlayBackground` for the dimming layer. A host sets a key in the resources of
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
- **A style of the window.** The window belongs to the modal, so a WPF host defines a `Style` under
  `ModalResourceKeys.ModalWindowStyle`, and an Avalonia host styles the class `ModalWindowStyleClass`.
- **`WindowStyleKey` (WPF) and `WindowStyleClasses` (Avalonia) name a style of the host.** They are options of `Modal`. A WPF implicit style for `Window` never
  reaches the derived type, so the key names a style the host owns in its place.
- **A property for one box.** `ConfigureContent` runs on the UI thread before the box shows, in both presentations, and
  receives the `MessageBoxContent`:

```csharp
MessageBoxOutcome answer = await MessageBoxPresenter.ShowAsync(
    owner: this,
    message: "Delete the file?",
    buttons: MessageBoxButtons.YesNo,
    options: MessageBoxPresenter.DefaultOptions with
    {
        ConfigureContent = content =>
        {
            content.MinButtonWidth = 110;
            content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left;
        },
    });
```

The properties of `MessageBoxContent` are grouped as follows.

- The sizes are `IconWidth`, `IconHeight`, `MinButtonWidth`, `MinButtonHeight`, `MaxTextWidth` and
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

A WPF box inside a host built on WinForms or Win32 names its owner as a `NativeWindow`:

```csharp
MessageBoxOutcome answer = MessageBoxPresenter.Show(
    owner: null,
    message: "Close without saving?",
    buttons: MessageBoxButtons.YesNo,
    options: MessageBoxPresenter.DefaultOptions with
    {
        Modal = ModalOptions.Default with { NativeOwner = new NativeWindow(form.Handle, NativeWindowKind.Win32) },
    });
```

- **The window owns the box.** The box stays above it, and the startup location `CenterOwner` centers the box on it.
- **A WPF owner wins.** A call with an `owner` window ignores the native owner.
- **A native owner skips the search for an owner.** Without a WPF owner the box does not fall back to the active WPF window.
- **A native owner that is no live Win32 window is ignored.** The box opens unowned and centers on the screen.
- **A native owner has no overlay.** The overlay lives in a WPF window, so a box with a native owner shows in a window.

## Translating the buttons

`MessageBoxLabels` holds the text of each preset button and the name of the clear button of a prompt field (`Clear`).
A host replaces the texts it needs and assigns them in
`MessageBoxPresentationOptions.Labels`. To translate from `Nickelony.Toolkit.Localization`, read the texts from the localizer
when the application starts or when its language changes:

```csharp
MessageBoxPresenter.DefaultOptions = MessageBoxPresenter.DefaultOptions with
{
    Labels = MessageBoxLabels.Default with { Yes = localizer["Common.Yes"], No = localizer["Common.No"], Cancel = localizer["Common.Cancel"] },
};
```

## Migrating from the original libraries

The settings of `CMessageBox` (CustomMessageBox.WPF) and `MessageBox` (CustomMessageBox.Avalonia) were static members
and instance properties. Each has a home in this package: an option for what a box says and does, a key or a property of
the content for its look, or the `ConfigureContent` hook for one box. A static default becomes the
`MessageBoxPresenter.DefaultOptions` of the host for an option, and a key in the application resources for a look.

| Original | Now |
| --- | --- |
| `OKText`, `YesText`, `NoText`, `AbortText`, `RetryText`, `IgnoreText`, `CancelText`, `TryAgainText`, `ContinueText` | The option `Labels` |
| `QuestionPathIconGeometry`, `ErrorPathIconGeometry`, `WarningPathIconGeometry`, `InformationPathIconGeometry` | The keys `MessageBoxContentQuestionIconGeometry`, `MessageBoxContentErrorIconGeometry`, `MessageBoxContentWarningIconGeometry`, `MessageBoxContentInformationIconGeometry` |
| `QuestionPathIconBrush`, `ErrorPathIconBrush`, `WarningPathIconBrush`, `InformationPathIconBrush` | The keys `MessageBoxContentQuestionIconBrush`, `MessageBoxContentErrorIconBrush`, `MessageBoxContentWarningIconBrush`, `MessageBoxContentInformationIconBrush` |
| `QuestionIconOverride`, `ErrorIconOverride`, `WarningIconOverride`, `InformationIconOverride` | The options of the same names |
| `Show` with an image as the icon | The option `CustomIcon` |
| `PlaySoundsByDefault`, `SoundOverride` | The options `PlaySound`, `SoundOverride` |
| `UsePathIconsByDefault`, `ShowTitleBarIconByDefault`, `ShowInTaskbarByDefault`, `TopmostByDefault` | The options `UsePathIcons`, `ShowTitleBarIcon`, `ShowInTaskbar`, `Topmost` |
| `DefaultWindowStartupLocation` | The option `WindowStartupLocation` |
| `DefaultPadding` | The property `Padding` of the content |
| `DefaultMessagePanelPadding`, `DefaultButtonsPanelPadding` | The properties `MessagePanelPadding`, `ButtonsPanelPadding` |
| `DefaultButtonsPanelBackground` | The key `MessageBoxContentButtonsPanelBackground`, or the property `ButtonsPanelBackground` |
| `DefaultMaxIconWidth`, `DefaultMaxIconHeight`, `DefaultMinButtonWidth`, `DefaultMinButtonHeight` | The properties `IconWidth`, `IconHeight`, `MinButtonWidth`, `MinButtonHeight` |
| `DefaultIconToMessageSpacing`, `DefaultButtonSpacing`, `DefaultMessagePanelToButtonsPanelSpacing` | The properties of the same names without `Default` |
| `DefaultHorizontalButtonContentAlignment`, `DefaultVerticalButtonContentAlignment` | The properties `HorizontalButtonContentAlignment`, `VerticalButtonContentAlignment` |
| `DefaultDialogContentOrientation`, `DefaultMessagePanelOrientation`, `DefaultButtonsPanelOrientation` | The properties `DialogContentOrientation`, `MessagePanelOrientation`, `ButtonsPanelOrientation` |
| `DefaultHorizontal...Alignment` and `DefaultVertical...Alignment` of the message panel, buttons panel, icon and message | The properties of the same names without `Default` |
| `WindowStyleOverride`, a `Style` | The option `WindowStyleKey` (WPF) or `WindowStyleClasses` (Avalonia) of `Modal`, the key of a style the host owns |
| `ButtonStyleOverride`, a `Style` | A style under the key `MessageBoxContentButtonStyle` |
| `WINDOW_STYLE_KEY` (`WINDOW_STYLE_CLASS`) | The key `ModalWindowStyle` (WPF) or the class `ModalWindowStyleClass` (Avalonia) of `ModalResourceKeys` |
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
MessageBoxOutcome result = MessageBoxPresenter.Show(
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
    options: MessageBoxPresenter.DefaultOptions with
    {
        Modal = ModalOptions.Default with { NativeOwner = new NativeWindow(dialogOwner.Handle, NativeWindowKind.Win32) },
    });
```

- **The owner moves into the options.** `dialogOwner` is a WinForms window here. The original set its handle through
  `WindowInteropHelper`, and `NativeOwner` of `Modal` takes that handle as a `NativeWindow`; a host whose owner is a WPF `Window` passes it as `owner`.
- **The outcome type is a choice.** `MessageBoxOutcome` has `Yes`, `No` and `Continue`, and a host that prefers its own
  enum passes it as the outcome type of the buttons.
- **Roles are optional.** A set of buttons without a cancel role answers the default value of the outcome type when the
  box closes without a choice; give one button `ModalButtonRoles.Cancel` to answer Escape.

## What stays out

- The package ships no file picker, progress window or any other dialog, and its form is a control of the host. A
  window that asks several questions or needs commands of its own is the host's.
- `Nickelony.Toolkit.MessageBox` has no UI dependency, so a host can map and test its answers without a window.
- A style or a theme is never passed to one call, because it would replace the whole look and needs a type of one engine;
  `ConfigureContent` sets the property that differs.
