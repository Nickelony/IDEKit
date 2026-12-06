# Nickelony.Toolkit.Dialogs

**The contract of dialogs that a view model opens** in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: a service that shows a view model and returns its typed result, a view-model base with accept, cancel, validation and a busy state, and the options of the open, save and folder pickers.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Dialogs.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Dialogs)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package has no UI dependency and references only [`Nickelony.Toolkit.Modal`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Modal/Nickelony.Toolkit.Modal/README.md) and [`Nickelony.Toolkit.Windowing`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Windowing/Nickelony.Toolkit.Windowing/README.md), which names the native owner of a dialog, so a view model and its tests name these types with no engine reference. [`Nickelony.Toolkit.Dialogs.Wpf`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Dialogs/Nickelony.Toolkit.Dialogs.Wpf/README.md) and [`Nickelony.Toolkit.Dialogs.Avalonia`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Dialogs/Nickelony.Toolkit.Dialogs.Avalonia/README.md) implement the service.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Dialogs --prerelease
```

```csharp
using Nickelony.Toolkit.Dialogs;

// A dialog view model derives from the base, states what an accepted dialog yields, and reports errors that disable accept.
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

// The view model that opens the dialog shows it through the service, and awaits the typed result.
string? name = await dialogs.ShowDialogAsync(owner: this, new RenameViewModel());
```

## Remarks

- **The view model names no view.** The service locates the view of the view model, shows it over the window of the owner, and returns the result when the dialog ends.
- **A result is typed.** `IDialogViewModel<TResult>` raises `CloseRequested` with the result, and a dialog that the user closes by another way ends with `DismissedResult`.
- **Accept follows validation.** `AcceptCommand` is disabled while `HasErrors`, `CanAcceptCore` or `IsBusy` says so, and a busy view model keeps only cancel live.
- **A view model that cannot derive from the base** implements `IDialogViewModel<TResult>`, whose other members have defaults.
- **The pickers return local paths.** `PickOpenFilesAsync`, `PickSaveFileAsync` and `PickFolderAsync` take records and return a `PickerResult`, which holds no path when the user canceled.

The [dialogs guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DialogsGuide.md) owns the rest.

## License

MIT © 2018-2026 Kewin Kupilas.
