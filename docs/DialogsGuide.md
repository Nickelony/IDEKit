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
  `false`. A derived class overrides `CanClose()` to keep the dialog open, such as while it asks about unsaved changes.
- **Accept does not ask.** An accepted dialog is a decision of the user, so `Accept` never calls `CanClose()`.
- **A busy view model keeps only cancel live.** `BeginBusy()` disables accept until the returned scope is disposed. While
  the view model is busy, cancel and a close of the window cancel `BusyCancellationToken` and keep the dialog open, so
  the work ends first and a second cancel closes the dialog. Only one busy scope is open at a time.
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
  patterns in view includes them, such as `Images (*.png)`.
- **Two options belong to WPF.** `CheckFileExists` and `OverwritePrompt` apply to the Windows dialogs only, because the
  Avalonia pickers list existing files and leave the overwrite question to the system.

## Owner

A dialog belongs to the window that shows its owner view model. `IDialogOwnerResolver<TOwner>` is the contract that maps a
view model to that window: `Find` returns the window, or `null` when no window shows the view model, and the service then
uses the active window. A host whose views live in a place the standard resolver does not search implements it.

## Options

`DialogOptions` carries what one dialog decides for itself: `Presentation` (a window or an overlay, as
`ModalPresentationMode` says), `CanResize`, `MinWidth` and `MinHeight`. The sizes apply to a window only, and an overlay
sizes itself to its content.
