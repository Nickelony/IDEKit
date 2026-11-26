using System.ComponentModel;

#if AVALONIA
namespace Nickelony.Toolkit.Dialogs.Avalonia.Tests;

#else
namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// A dialog view model that implements the result contract and nothing more, as a view model does that derives from the base
/// of another framework: it has no commands, no title and no hooks.
/// </summary>
internal sealed class StubDialogViewModel : IDialogViewModel<int>
{
	internal const int DismissedNumber = -1;

	event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
	{
		add { }
		remove { }
	}

	public event EventHandler<CloseRequestedEventArgs<int>>? CloseRequested;

	public int DismissedResult => DismissedNumber;

	/// <summary>Asks the service to end the dialog with a number, as a command of the view model would.</summary>
	internal void Finish(int number) => CloseRequested?.Invoke(this, new CloseRequestedEventArgs<int>(number));
}
