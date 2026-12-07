# Dialogs guide

`Nickelony.Toolkit.Dialogs` is the contract of the dialogs that a view model opens: a service that shows the dialog of a
view model and returns its typed result, a base class for the view model of a dialog, and the options and results of the
open, save and folder pickers. It has no UI dependency, so a view model and its tests name these types with no engine
reference. The [modal guide](ModalGuide.md) owns the window, the overlay, the owner and the keys that every dialog uses.

A dialog is the view model that a host shows, never a window that it creates. The view model that opens a dialog calls the
service with itself as the owner and with the view model of the dialog, and awaits the result. Nothing in the call names a
view, a window or a UI framework.

## Example

```csharp
using Nickelony.Toolkit.Dialogs;

public sealed class RenameViewModel : DialogViewModelBase<string?>
{
    private string _name = string.Empty;

    public RenameViewModel() : base(dismissedResult: null) => Title = "Rename";

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
                SetErrors(nameof(Name), value.Length == 0 ? ["Enter a name."] : null);
        }
    }

    protected override string? GetAcceptedResult() => Name;
}

string? name = await dialogs.ShowDialogAsync(owner: this, new RenameViewModel());
```

The service is an `IDialogService`, which a view model takes as a constructor parameter, so a test hands it a fake.

## The view model of a dialog

`IDialogViewModel<TResult>` is what the service shows. A view model that must derive from another base, such as an
observable object of a framework, implements it and nothing more.

| Member | What it does |
| --- | --- |
| `CloseRequested` | The view model raises it, with the result in `CloseRequestedEventArgs`, to end its dialog. Required. |
| `DismissedResult` | The result of a dialog that ends without a request of the view model. Required. |
| `Title` | The title of the window and the caption of the overlay; `null` shows none. |
| `AcceptCommand`, `CancelCommand` | The commands of the buttons of the dialog frame; `null` shows no such button. |
| `AcceptText`, `CancelText` | The texts of those buttons; `null` takes the text of `DialogLabels`. |
| `IsBusy` | Whether only the cancel button may act. |
| `CanClose()` | Asks whether the user may dismiss the dialog. |
| `OnOpened()`, `OnClosed()` | Hooks that run once the dialog is on screen and once it has closed. |

Every member but the two required ones has a default, so a view model implements only what it uses. A member that a
view model implements and changes raises `PropertyChanged`, which refreshes the frame.

## The base class

`DialogViewModelBase<TResult>` implements the whole contract:

- **Accept ends the dialog with the accepted result.** `AcceptCommand` runs while `CanAccept` holds, and ends the dialog
  with `GetAcceptedResult()`, which a derived class overrides to read the result from its fields.
- **Validation disables accept.** The view model reports an error with `SetErrors(propertyName, messages)`, and
  `CanAccept` is `false` while any error stands. `CanAcceptCore()` states a rule that an error does not hold, and
  `RaiseCanAcceptChanged()` refreshes the command after a change that `SetProperty` did not announce. The view
  model implements `INotifyDataErrorInfo`, so a view can show an error beside its field.
- **Cancel asks first.** `CancelCommand` calls `CanClose()` and ends the dialog with `DismissedResult` unless it returns
  `false`. A derived class overrides `CanClose()` to keep the dialog open, such as while it asks about unsaved changes, and
  needs no busy check, because the base answers the busy state before it asks.
- **Accept does not ask.** An accepted dialog is a decision of the user, so `Accept` never calls `CanClose()`.
- **A busy view model keeps only cancel live.** `BeginBusy()` disables accept until the returned scope is disposed. While
  the view model is busy, cancel and a close of the window cancel `BusyCancellationToken` and keep the dialog open, so
  the work ends first and a second cancel closes the dialog. Only one busy scope is open at a time.
- **A dialog that ends from outside stops the work.** A call of `IDialogService.Close` and an owner that closes end the dialog
  without asking, and the base cancels `BusyCancellationToken` when the service reports the close, before `OnClosedCore()`
  runs. A derived class overrides `OnClosedCore()` for its own cleanup, and the base keeps `OnClosed()` for the service.
- **Another thread may change the view model.** The base raises `PropertyChanged`, `ErrorsChanged` and the `CanExecuteChanged`
  of its commands on the thread that created it, through the `SynchronizationContext` that was current there, so a worker
  can set a property or end a busy scope without touching the UI thread. Create the view model on the UI thread, where an
  application normally does; a view model that no context served raises on the calling thread.
- **A close of the window ends the dialog with `DismissedResult`.** The service asks `CanClose()` first, so a view model
  that is busy or has unsaved changes refuses the close.

## Pickers

`IDialogService` opens the pickers of the system from a view model:

```csharp
PickerResult result = await dialogs.PickOpenFilesAsync(
    owner: this,
    OpenFilePickerOptions.Default with
    {
        Title = "Choose samples",
        Filters = FilePickerFilter.Parse("Waveform audio|*.wav"),
        AllowMultiple = true,
    });

foreach (string path in result.Paths)
    Add(path);
```

- **`PickOpenFilesAsync`, `PickSaveFileAsync` and `PickFolderAsync` take a record.** `OpenFilePickerOptions`,
  `SaveFilePickerOptions` and `FolderPickerOptions` start from `Default` and change an option with a `with` expression, and the
  folder is named `InitialFolderPath`.
- **A result holds local paths.** `PickerResult.Paths` is empty when the user canceled, `WasAccepted` tells the two apart,
  and `FirstPath` is the path of a single selection.
- **A filter is a name and its patterns.** `FilePickerFilter.Parse` reads the filter string of the Windows file dialog, and
  `ToNativeFilter()` writes it back. WPF shows the name as it is and Avalonia shows the name alone, so a name that wants its
  patterns in view includes them, such as `Images (*.png)`. A filter is valid when it is created: a name is not blank and
  holds no vertical bar, there is at least one pattern, and no pattern holds a vertical bar or a semicolon. `Parse` throws
  `ArgumentException` for a string whose segments do not pair up, such as one with a trailing separator, and for a pair with
  no name or no pattern, so a typo shows when the options are built and not as a missing entry in the picker. A `null` or
  blank string is no filter.
- **One option belongs to WPF.** `CheckFileExists` applies to the Windows dialog only, because the Avalonia picker lists
  existing files only. `OverwritePrompt` reaches the WPF dialog as `OverwritePrompt` and the Avalonia picker as
  `ShowOverwritePrompt`, which the platform may ignore.

## Owner

A dialog belongs to the window that shows its owner view model. `IDialogOwnerResolver<TOwner>` is the contract that maps a
view model to that window: `Resolve` returns the window, or `null` when no window shows the view model, and the service then
uses the active window. A host whose views live in a place the standard resolver does not search implements it.

## Options

`DialogOptions` carries what one dialog decides for itself: `Presentation` (a window or an overlay, as
`ModalPresentationMode` says), `CanResize`, `MinWidth` and `MinHeight`. The sizes apply to a window only, and an overlay
sizes itself to its content.

A host that shows every dialog the same way sets `DialogServiceOptions.Dialog` once, such as a window for every dialog. A call
that passes no options uses it, and a call that passes options uses those whole, so they replace it and never mix with it.

## Showing dialogs in WPF and Avalonia

`Nickelony.Toolkit.Dialogs.Wpf` and `Nickelony.Toolkit.Dialogs.Avalonia` implement `IDialogService` from one shared source, so
a dialog opens and ends the same way in both. `DialogService` shows each dialog through the
[modal host](ModalGuide.md), so the window, the overlay, the keys and the focus are the ones that guide describes.

```csharp
var locator = new DialogViewLocator()
    .Register<RenameViewModel, RenameView>()
    .Register<ColorViewModel>(() => new ColorView(), framed: false);

IDialogService dialogs = new DialogService(locator, options: DialogServiceOptions.Default with
{
    Labels = DialogLabels.Default with { Accept = "_Save", Cancel = "Cancel" },
});
```

The service takes its collaborators as constructor parameters, never from a container, so a host registers one instance with
its own container or passes it by hand. An Avalonia host adds the theme of the package once, and a WPF host merges the Dark
dictionary for a dark look, as the [theming guide](ThemingGuide.md) shows.

### Resolving the view

`DialogViewLocator` maps the type of a view model to a factory of its view. The lookup takes the registration of the exact
type, then of the nearest base type, then of an interface, so one registration serves the view models that share a base.

- **A view is the content of the dialog.** The factory creates it for each dialog, and the service sets the view model as
  its data context. A view that is no control, or a view model with no registration, is shown through the data template
  that the application defines for the type of the view model. A view is never a window or a top level, because the dialog
  supplies the window or the overlay, so a factory that returns one fails with `InvalidOperationException`; a view that a
  host has as a window turns its body into a `UserControl`.
- **A missing view fails early.** A type with neither a registration nor a template makes the call throw
  `InvalidOperationException` before anything opens, and `CanLocate` asks the same question without showing anything. An
  Avalonia host defines such a template in XAML for the type, because the check has no instance to match. A factory that
  returns `null` fails the same way.
- **The frame is the default.** A registration states `framed: false` for a view that has buttons of its own, and the
  dialog then shows the view as it is.

### The frame

`DialogFrame` is the lookless content that a framed dialog shows: the view above a row of the accept and cancel buttons.
The service keeps the frame in step with the view model, so a change that the view model announces reaches the buttons.

- **The buttons answer by role.** The accept button carries the default role and the cancel button the cancel role, so
  Enter and Escape answer in a window and in an overlay, and the buttons run the commands of the view model.
- **A button with no command is hidden.** The row is hidden when both are, which is the frame of a view model that
  implements only `IDialogViewModel<TResult>`.
- **A busy view model disables the content.** `IsBusy` disables the content of the frame, so only the cancel button is live,
  and a theme that wants the content live styles the part `PART_Content` in its own template.
- **The frame starts the focus.** It asks the view first, when the view implements `IModalContent`, and else focuses
  the first control of the content. In WPF it also writes the text field that has the focus to the view model before
  Enter accepts, so the accept button reads what the user sees.
- **The look is a theme.** `DialogsResourceKeys` holds the background, the foreground and the button row of the frame in
  Light, Dark and high contrast. The frame has no corner radius and no shadow; `DialogFrame.CornerRadius` sets the radius, and
  a retemplated frame sets a shadow.

### Window or overlay

`DialogOptions.Presentation` selects where one dialog shows, with the modes of `ModalPresentationMode`, and the window
settings that belong to the application, such as the startup location, are the `Modal` options of `DialogServiceOptions`.

- **`ShowDialogAsync` is modal.** The owner stays disabled until the dialog ends, and the call returns a pending task.
- **`ShowAsync` is a tool window.** It shows a window beside its owner and ignores the presentation, because an overlay would
  block its owner. `Activate` brings the window forward and `Close` ends it. It is not the `ShowAsync` of `ModalPresenter`,
  which shows a modal and returns at once with the task of its session (see the [modal guide](ModalGuide.md)).
- **A WPF call site that cannot await has `ShowDialog`.** It is a method of the WPF `DialogService` and not of
  `IDialogService`. It shows the dialog in a window, runs a nested message loop on the thread of the caller until the dialog
  ends, and returns the result after `OnClosed()`. An overlay returns at once and cannot block, so the call throws
  `InvalidOperationException` for it, whether the options of the call or the default options of the service select it.
  Prefer `ShowDialogAsync`, which blocks nothing and shows in either presentation; use `ShowDialog` where the code cannot
  be asynchronous yet.
- **A window that the user closes asks `CanClose()`.** The window stays open while the view model refuses, and the task
  completes with `DismissedResult` once it closes.
- **One dialog for each view model.** A second call for a view model that is shown throws `InvalidOperationException`, so a
  view model never shows two windows for one state.
- **`CloseAll` ends the dialogs of a session.** `CloseAll(owner)` ends every dialog that the view model `owner` opened, a dialog
  that one of those dialogs opened, and a tool window of the owner, each with its `DismissedResult`, and returns how many it
  ended. It asks no `CanClose()`, so a dialog that refuses the user still ends when the session goes away, and the base class
  cancels the busy work of each. A dialog that was shown with no owner is no one's, and the dialogs of other owners stay open.
- **`Activate` and `Close` know only what the service shows.** Both return `false` for a view model whose window the host
  opened itself, because the service keeps no entry for it. A host that still owns such windows closes them itself.
- **`OnOpened()` and `OnClosed()` bracket the dialog.** The first runs once it is on screen, and the second runs after it
  closed and before the awaiting code resumes, on the context of the caller. A dialog that fails to show, because its view
  cannot show or `OnOpened()` throws, reaches the caller as an exception, and the view model is never told that it closed and
  can show a dialog again.
- **The title follows the view model.** A change of `Title` while the dialog is shown sets the title of its window or the
  caption of its overlay, for a framed view and for one that is not framed. The title of the owner window never changes.

### The owner

A call names the view model that opens the dialog, and the owner of the dialog is the window that shows it.
`DialogOwnerResolver` searches the visual tree of each window of the application for an element whose data context is the
view model, so a docked panel finds its window and a dialog that another dialog opens finds the window of the first.
A view model that no tree holds, or `null`, gets the active window. A host passes its own `IDialogOwnerResolver<TOwner>` to the
service, such as one that keeps the window of each project of a studio.

A host whose owner is a window with no view model behind it, such as a WPF window that a Windows Forms application opens
and whose content has no view model, passes a `DialogWindowOwner` that wraps the window (in Avalonia, the window or top
level) where a view model goes, and `DialogOwnerResolver` answers that window with no search. A host keeps one carrier for a
window, because the service tells owners by reference, and a resolver of its own recognizes the carrier itself. A view that a
Windows Forms form hosts through `ElementHost` has no WPF window to wrap, because a `Window` cannot be hosted; the next
paragraph names the native owner for that case.

A WPF dialog inside a host built on WinForms or Win32 can be owned by a native window instead. `DialogOptions.NativeOwner`
names that window, as a `NativeWindow`, for one dialog, and the `NativeOwner` of the `Modal` options of the service names it for
every dialog that names none. The native owner applies to a dialog with no WPF owner, which shows in a window because an overlay
lives in a WPF window; a WPF owner wins over it. A `NativeWindow` is an owner whatever its handle: a handle of 0 or of a
closed window skips the search of the application's windows and opens the dialog unowned, so a host passes `null` for none.
Avalonia has no such owner and ignores it.

## Pickers in WPF and Avalonia

WPF opens the dialogs of Windows from `Microsoft.Win32`, including `OpenFolderDialog`, so the package references no Windows
Forms. The dialog runs its loop on the thread of the caller, and the task it returns is complete. Avalonia calls the storage
provider of the owner, which is asynchronous, and returns the local paths of the items that have one.

- **A path that is no file is dropped.** A storage item with no local path, as a browser or a mobile platform returns,
  gives no entry of `Paths`.
- **An application with no window fails.** An Avalonia picker needs a top level, and it throws `InvalidOperationException`
  instead of waiting for one.
- **A name comes from `FilePickerFilter`.** WPF joins the name and the patterns in the filter string, and Avalonia gives the
  name and the patterns to a file type, with `*` for the pattern `*.*`.
