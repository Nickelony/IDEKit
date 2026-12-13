# Modal guide

`Nickelony.Toolkit.Modal` is the contract of a modal surface: the keys a button answers, where a modal shows, the
session that carries its answer, and how the modal ended. It has no UI dependency, so a view model or a service
names these types with no engine reference. `Nickelony.Toolkit.Modal.Wpf` and `Nickelony.Toolkit.Modal.Avalonia` show
any content as a modal from one shared source, so both answer the same way, and the [message box](MessageBoxGuide.md)
is one content that they show.

A modal asks the user to answer before anything else in the window continues. The host that shows it, `ModalPresenter`,
knows nothing about message boxes or view models: the content is any object, and the content decides what the answer is.

## Example

```csharp
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Wpf;

// The content answers through the session, and its buttons carry the keys they answer.
var session = new ModalSession<bool>(dismissedResult: false);

var accept = new Button { Content = "Delete" };
var cancel = new Button { Content = "Cancel" };

ModalButtonBehavior.SetRoles(accept, ModalButtonRoles.Default);
ModalButtonBehavior.SetRoles(cancel, ModalButtonRoles.Cancel);

accept.Click += (_, _) => session.TryComplete(true);
cancel.Click += (_, _) => session.TryComplete(false);

bool confirmed = await ModalPresenter.ShowAsync(
    owner: this,
    content: new StackPanel { Children = { new TextBlock { Text = "Delete the file?" }, accept, cancel } },
    session,
    caption: "Delete");
```

The Avalonia call is the same with `using Nickelony.Toolkit.Modal.Avalonia;`, and an Avalonia host adds the theme of the
package to its styles once, as the [theming guide](ThemingGuide.md) shows. The owner is the window the modal belongs to;
`null` means the active window of the application, then its main window when it is shown, and a modal with neither
centers on the screen. An Avalonia owner may be any `TopLevel`: a `Window` owns a dialog, and a top level that is no
window, such as the view of a single-view application, shows the modal as an overlay in its overlay layer.

## One session, one answer

A `ModalSession<TResult>` ends once. The first call of `TryComplete` or `TryDismiss` sets `Completion` and `Outcome`,
raises `Ended` and wins over every later call.

- **The content completes the session.** `TryComplete` carries the answer of a button, or of any other control of
  the content, and returns `false` when the session had ended already.
- **The host dismisses the session.** `TryDismiss` ends it with the `dismissedResult` that the session was created
  with, which is the answer of a window closed by its close button before the content answered.
- **`Ended` closes the surface.** `ModalPresenter` closes the window or removes the layer when the event is raised, so
  a button that completes the session needs no reference to the surface. It does the work on the UI thread, so the
  content may complete the session from any thread, such as the continuation of a background task.
- **An owner that closes dismisses an overlay.** The overlay lives in its owner window, so the session of an overlay
  ends as dismissed when the owner closes, and the task of `ShowAsync` completes instead of waiting forever.
- **`Outcome` tells an answer from a close.** `ModalOutcome.Completed` means the content answered, and
  `ModalOutcome.Dismissed` means the surface closed first. The value is `ModalOutcome.Unknown` while the session is open.
- **A session that has ended shows nothing.** `ShowAsync` returns the result of such a session without opening a surface.
- **A host cancels a modal through the session.** `ModalPresenter` takes no token: the host that wants to cancel calls
  `TryDismiss`, often from a registration on its own token, and the task completes with the dismissed result that the host
  chose. The `MessageBoxPresenter` of the [message box guide](MessageBoxGuide.md#canceling-a-box) differs, because the
  answer of a box is the choice of the user: it takes the token itself and throws `OperationCanceledException`.
- **Show a session once.** A session that is shown a second time opens a second surface over the same answer, and the first
  answer closes both. Nothing refuses the second call, so a host that wants one surface per question creates one session
  for each.

## Roles

`ModalButtonRoles` names the keys that a button answers, and a modal answers by those roles whether it shows in a
window or as a layer. A host sets them with `ModalButtonBehavior.SetRoles` on a button of the content.

| Role | The button answers |
| --- | --- |
| `Default` | Enter. |
| `Cancel` | Escape and the close button of the window. |
| `Default` and `Cancel` | Both, as the only button of a notice does. |
| `None` | No key; the button answers a click only. |

- **A window answers through its buttons.** The roles set `IsDefault` and `IsCancel` of a button, so the window answers
  Enter and Escape as any window with a default and a cancel button does. Before Enter reaches the button, the window
  calls `IModalContent.OnAccepting` of the content, as the overlay does.
- **An overlay answers for the window it has none of.** Enter clicks the focused button, or the first enabled button with
  the default role, and Escape clicks the first enabled button with the cancel role. A click raises the click event and
  then runs the command of the button, as a press does, so a button that carries its answer as a command answers too.
  A button that is disabled or hidden answers no key, and a text box that accepts Return keeps its Enter.
- **A modal with no cancel button stays open on Escape.** The overlay still keeps the key, so it never reaches the owner.
- **The close button of a window dismisses the session.** The window has no role to click, so the session gives the
  `dismissedResult` it was created with.

## Presentation

`ModalOptions.Presentation` selects where the modal shows.

| Mode | The modal shows | Notes |
| --- | --- | --- |
| `Automatic` | In a window where the application has windows, and as an overlay where it has none. | The default. WPF always has windows. An Avalonia desktop lifetime has them, and a single-view lifetime, as on mobile or in a browser, has none. |
| `Window` | In a window of the operating system. | Where no window can open, the modal shows as an overlay instead, so a modal can always ask its question. |
| `Overlay` | In the overlay layer of the owner window: the adorner layer in WPF, the `OverlayLayer` in Avalonia. | The owner is the given owner, the active window, then the main window when it is shown, or the single view. An Avalonia owner that is no window gets an overlay in every mode, unless it has no overlay layer. An overlay with no owner, or with an owner that has no adorner or overlay layer, shows a window instead. |

- **`ShowAsync` never blocks.** (`IDialogService.ShowAsync` of the [dialogs guide](DialogsGuide.md) is another call: it shows a tool window beside its owner.) It returns at once with the task of the session in every presentation, and the task
  completes when the session ends. A WPF window opens as a modal dialog from the dispatcher after the call returns, so the
  caller continues first. An Avalonia dialog opens in the call, because Avalonia runs no loop of its own for it.
- **`IsModal` set to `false` shows a window beside its owner.** The owner stays usable, and the window is not a dialog.
- **An Avalonia dialog needs an owner window.** `IsModal` opens a dialog over the owner, and a window with no owner,
  because the application has no window that could own it, opens beside the others and blocks nothing.
- **WPF can block on purpose.** `ModalPresenter.Show` opens the modal dialog and returns the answer when the window
  closes, for code that is not asynchronous. It refuses the overlay and a window that is not modal, because neither could
  make the caller wait.
- **The settings that name a window apply to `Window` only.** They are `WindowStartupLocation`, `ShowActivated`,
  `ShowInTaskbar`, `Topmost`, `ShowTitleBarIcon`, `IsModal`, `CanResize`, `MinWidth`, `MinHeight`, `CanClose`, `NativeOwner` and
  `WindowStyleKey` (WPF) or `WindowStyleClasses` (Avalonia). The overlay centers itself in its owner.
- **`Opened` runs once the modal is on screen.** A window runs it as it first becomes visible, before its final placement,
  and an overlay right after it is laid out, so a host plays a sound or announces the modal there. A position that a host sets
  there holds only under `WindowStartupLocation.Manual`, because the toolkit centers a window that opens in the center
  once it has its size.
- **A modal that fails to show leaves nothing behind.** The exception of the window or of the `Opened` hook reaches the
  caller, through the returned task for a WPF dialog that opens after the call. The window closes or the overlay goes, the
  content behind it is enabled again, and the session stays open, so the caller may handle the exception and show again.

## The overlay

The overlay is a lookless layer over the owner, and it does four things to keep the modal modal:

- **It dims the owner and swallows the pointer.** The key `ModalOverlayBackground` paints the dimming layer, which is
  translucent so the owner stays readable.
- **It disables what is behind it.** An automation client then cannot invoke a command behind the modal. A content that
  the host had disabled stays disabled afterwards. Overlays of one owner stack: only the top overlay takes input, the one
  below it is disabled, and the content comes back only when the last overlay closes.
- **It keeps the focus inside.** Tab cycles within the content, and the arrow keys and Control+Tab cycle there too in WPF.
  A key that no element used never reaches the owner, except the keys that type text and move the focus.
- **It gives the focus back.** When an overlay closes, the focus returns to the element of the owner that had it when the
  overlay opened, or to the overlay that is on top again. The overlays may close in any order, and the focus still ends on
  the element that had it before the first one. An element that left the owner or is no longer shown gets no focus, and
  the start of the overlay that is on top again, or else the first control of the content, takes it instead.
- **It reports a dialog to automation.** Its name is the caption.

The focus starts in the content. A content that implements `IModalContent` starts it where it asks, such as the first field
of a form, and one that does not gets the focus on its default button. A modal with no default button starts with the focus
on the modal itself, the window or the overlay, because a focused button answers Enter. `OnAccepting` tells the content
that Enter is about to click the default button, so it brings the enabled state of that button up to date. Every member of
`IModalContent` has a default (`TryFocusInitial` answers `false` and `OnAccepting` does nothing), so a content implements only
the members it needs, and a member added after 1.0 arrives with a default too.

## Change the look

The look is a theme. `ModalOverlay` holds the caption and the frame around the content, and its theme gives the colors,
in Light, Dark and high contrast. The [theming guide](ThemingGuide.md) owns how a key reaches the controls.

- **A key.** `ModalResourceKeys` declares the keys of the theme: `ModalOverlayBackground` for the dimming layer, and
  `ModalOverlayFrameBackground`, `ModalOverlayFrameBorderBrush` and `ModalOverlayCaptionForeground` for the frame and the
  caption. A host sets a key in the resources of the application, the window or a dictionary of its own.
- **The corner radius and the shadow.** The frame has no corner radius and no shadow by default. A theme sets `CornerRadius`
  of the overlay for the radius, and retemplates the overlay for a shadow, because a shadow is the look of one theme and
  not a setting of the host.
- **A style of the window.** The theme leaves `ModalResourceKeys.ModalWindowStyle` undefined. A WPF host defines a `Style`
  for `Window` under it, and an Avalonia host styles the class `ModalWindowStyleClass`. `WindowStyleKey` (WPF) and `WindowStyleClasses` (Avalonia) name a
  style of the host in its place, because an implicit style for `Window` never reaches a derived type in WPF.
- **Another structure.** WPF sets `Template` of the overlay, and Avalonia sets `Theme` to a `ControlTheme` that declares its
  own template.

## The window and the screens

A window sizes itself to its content when it first shows. The host then fits it to the screens that exist with
`Nickelony.Toolkit.Windowing`: a window that grew past an edge, or opened on a screen that is gone, comes back onto
one. A WPF window that is bigger than the screens is resized to fit them, whereas an Avalonia window only moves back onto a
screen and keeps its size, so a content that is larger than the screen has to size itself.

A WPF window is centered once its size is known, because WPF centers with the size the window has before it is shown, misses
a native owner and reads the bounds that a maximized owner returns to. The frame that the user sees of the window is
centered on the frame of the owner as it is on screen, and the window stays on the working area of the monitor, so a dialog
that is larger than its owner still opens inside the monitor:

- **A WPF owner, a native owner and a maximized owner** are all centered on. A maximized owner counts as the part of its
  screen that it fills, and the invisible resize borders of a window with the system frame are left out on both sides.
- **`CenterScreen`** centers on the working area of the monitor of the visible owner, as WPF does, and on the working area
  of the monitor under the mouse cursor only when the window has no visible owner.
- **A hidden owner, or none,** leaves nothing to center on under `CenterOwner`, so the window centers on the monitor under the
  mouse cursor. A minimized owner is still visible to the window system, so the window centers on its monitor.
- **A monitor of another scale** needs no conversion: the work is done in pixels of the virtual desktop. When Windows resizes
  the window on its way to such a monitor, the window is centered again with the size it has there.
- **`WindowStartupLocation.Manual`** only keeps the window on a monitor, and the position the host chose stays.

## Open without taking the focus

A host that opens a window while the user works in another window clears `ShowActivated`, and the window opens in front of its
owner without taking the focus. The option is meant for a window that is not modal (`IsModal` set to `false`).

- **The window that was active stays active.** For a window that is not modal, the keyboard keeps writing where it did, and the
  window is inactive until the user clicks it, switches to it with the keyboard or uses its taskbar button, when it has one.
- **The initial focus waits for the activation.** The default button, or the place that an `IModalContent` asks for, takes the
  focus the first time the user activates the dialog, because moving the focus into a window activates it.
- **A modal dialog loses the keyboard.** A modal dialog disables its owner and the other windows of the thread, and Windows
  takes the keyboard focus from a window it disables, so keys go nowhere until the user activates the dialog. A host that must
  not interrupt typing sets `IsModal` to `false` with `ShowActivated`; the message box and the dialogs of the toolkit carry
  `ModalOptions`, so they reach both options too.
- **Avalonia sets the same property of its window,** which the platform honors as it does for any window; the focus rules
  above are those of the WPF window, which is the one that the toolkit measures.

## Resize and close

A window cannot be resized by default: it opens at the size of its content and keeps it.

- **`CanResize` lets the user resize the window.** The window still opens at the size of its content, and `MinWidth` and
  `MinHeight` set the smallest size in device-independent units, which is `0.0` for no minimum.
- **`CanClose` lets the host keep a window open.** The call runs on the UI thread each time the user closes the window with
  its close button or Alt+F4 before the content answered, and the window stays open when the call returns `false`. It is
  never asked once the session ended, so a content that completes the session, a host that dismisses it, and an owner that
  closes still close the window. A cancel button that completes the session is the answer of the content, not a close.

## A native window as the owner

A WPF modal inside a host built on WinForms or Win32 names its owner as a `NativeWindow` with `ModalOptions.NativeOwner`, and
passes `null` as the owner.

- **The window owns the modal.** The modal stays above it, and the startup location `CenterOwner` centers the modal on it.
- **A WPF owner wins.** A call with an `owner` window ignores the native owner.
- **A native owner that is no live Win32 window owns nothing.** A handle of 0 or of a closed window opens the modal
  unowned, centered on the screen, and still skips the search for the active window, so a host with no native owner
  passes `null`.
- **A native owner has no overlay.** The overlay lives in a WPF window, so a modal with a native owner shows in a window.
