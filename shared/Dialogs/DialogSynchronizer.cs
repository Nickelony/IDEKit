using System.ComponentModel;

#if AVALONIA
namespace Nickelony.Toolkit.Dialogs.Avalonia;

#else
namespace Nickelony.Toolkit.Dialogs.Wpf;

#endif // AVALONIA

/// <summary>
/// Keeps the buttons and the busy state of a dialog frame, and the title of the dialog window or overlay, in step with the view
/// model of the dialog.
/// </summary>
/// <remarks>
/// The binding reads the members of <see cref="IDialogViewModel"/> through the interface, so a view model that implements
/// only some of them still drives the frame, which a binding by property name could not do for a default member. The view
/// model may raise <see cref="INotifyPropertyChanged.PropertyChanged"/> on any thread, and the dialog refreshes on the thread
/// of the UI. A view that is not framed has no buttons to keep, so only its title follows.
/// </remarks>
internal sealed class DialogSynchronizer : IDisposable
{
	private readonly object _root;
	private readonly DialogFrame? _frame;
	private readonly IDialogViewModel _viewModel;
	private readonly DialogLabels _labels;

	private bool _isDisposed;

	internal DialogSynchronizer(object root, DialogFrame? frame, IDialogViewModel viewModel, DialogLabels labels)
	{
		_root = root;
		_frame = frame;
		_viewModel = viewModel;
		_labels = labels;

		viewModel.PropertyChanged += HandlePropertyChanged;

		Refresh();
	}

	public void Dispose()
	{
		_isDisposed = true;

		_viewModel.PropertyChanged -= HandlePropertyChanged;
	}

	private void HandlePropertyChanged(object? sender, PropertyChangedEventArgs e) => DialogSeam.RunOnUiThread(_root, Refresh);

	private void Refresh()
	{
		if (_isDisposed)
			return;

		if (_frame is { } frame)
		{
			frame.AcceptCommand = _viewModel.AcceptCommand;
			frame.CancelCommand = _viewModel.CancelCommand;
			frame.AcceptText = _viewModel.AcceptText ?? _labels.Accept;
			frame.CancelText = _viewModel.CancelText ?? _labels.Cancel;
			frame.IsBusy = _viewModel.IsBusy;
		}

		DialogSeam.SetTitle(_root, _viewModel.Title);
	}
}
