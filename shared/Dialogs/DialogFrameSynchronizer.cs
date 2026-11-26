using System.ComponentModel;

#if AVALONIA
namespace Nickelony.Toolkit.Dialogs.Avalonia;

#else
namespace Nickelony.Toolkit.Dialogs.Wpf;

#endif // AVALONIA

/// <summary>Keeps the buttons and the busy state of a dialog frame in step with the view model of the dialog.</summary>
/// <remarks>
/// The binding reads the members of <see cref="IDialogViewModel"/> through the interface, so a view model that implements
/// only some of them still drives the frame, which a binding by property name could not do for a default member. The view
/// model may raise <see cref="INotifyPropertyChanged.PropertyChanged"/> on any thread, and the frame changes on its own.
/// </remarks>
internal sealed class DialogFrameSynchronizer : IDisposable
{
	private readonly DialogFrame _frame;
	private readonly IDialogViewModel _viewModel;
	private readonly DialogLabels _labels;

	internal DialogFrameSynchronizer(DialogFrame frame, IDialogViewModel viewModel, DialogLabels labels)
	{
		_frame = frame;
		_viewModel = viewModel;
		_labels = labels;

		viewModel.PropertyChanged += HandlePropertyChanged;

		Refresh();
	}

	public void Dispose() => _viewModel.PropertyChanged -= HandlePropertyChanged;

	private void HandlePropertyChanged(object? sender, PropertyChangedEventArgs e) => DialogSeam.RunOnUiThread(_frame, Refresh);

	private void Refresh()
	{
		_frame.AcceptCommand = _viewModel.AcceptCommand;
		_frame.CancelCommand = _viewModel.CancelCommand;
		_frame.AcceptText = _viewModel.AcceptText ?? _labels.Accept;
		_frame.CancelText = _viewModel.CancelText ?? _labels.Cancel;
		_frame.IsBusy = _viewModel.IsBusy;
	}
}
