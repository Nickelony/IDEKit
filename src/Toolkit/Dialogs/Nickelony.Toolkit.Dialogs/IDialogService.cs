using System.ComponentModel;

namespace Nickelony.Toolkit.Dialogs;

/// <summary>
/// Shows the dialog of a view model and returns its typed result, shows a tool window beside its owner, and opens the file
/// and folder pickers of the system, all from a view model that names no view.
/// </summary>
/// <remarks>
/// <para>
/// A view model is the owner of the dialogs it opens: the service finds the window that shows the owner and shows the dialog
/// over it, and a dialog in an overlay lives in that window. A view model that is not on screen, or <see langword="null"/>,
/// gets the active window.
/// </para>
/// <para>
/// Every call must come from the thread of the UI. A task that a call returns completes on the context that the caller had,
/// after the dialog closed and the view model was told through <see cref="IDialogViewModel.OnClosed"/>.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </para>
/// </remarks>
public interface IDialogService
{
	/// <summary>Shows a view model as a modal dialog over its owner and returns the result when the dialog ends.</summary>
	/// <typeparam name="TResult">The type of the result of the dialog.</typeparam>
	/// <param name="owner">The view model that opens the dialog, or <see langword="null"/> for the active window.</param>
	/// <param name="dialog">The view model of the dialog, which the located view shows.</param>
	/// <param name="options">
	/// How the dialog shows, or <see langword="null"/> for the options of the service, which are
	/// <see cref="DialogOptions.Default"/> unless the host chose others.
	/// </param>
	/// <returns>
	/// The result that <paramref name="dialog"/> asked to close with, or its
	/// <see cref="IDialogViewModel{TResult}.DismissedResult"/> when the dialog ended another way.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="dialog"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The view model has a dialog open already, or no view is registered for it.</exception>
	/// <remarks>The call returns a pending task at once, so a caller that must wait awaits it.</remarks>
	Task<TResult> ShowDialogAsync<TResult>(
		INotifyPropertyChanged? owner,
		IDialogViewModel<TResult> dialog,
		DialogOptions? options = null
	);

	/// <summary>
	/// Shows a view model in a window beside its owner, which leaves the owner usable, and returns the result when the window
	/// closes.
	/// </summary>
	/// <typeparam name="TResult">The type of the result of the window.</typeparam>
	/// <param name="owner">The view model that opens the window, or <see langword="null"/> for the active window.</param>
	/// <param name="dialog">The view model of the window, which the located view shows.</param>
	/// <param name="options">
	/// How the window shows, or <see langword="null"/> for the options of the service, which are
	/// <see cref="DialogOptions.Default"/> unless the host chose others.
	/// </param>
	/// <returns>The result of the window, as <see cref="ShowDialogAsync{TResult}"/> gives it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="dialog"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The view model has a dialog open already, or no view is registered for it.</exception>
	/// <remarks>
	/// The window ignores the presentation of <paramref name="options"/>, because a tool window is always a window of its
	/// own. <see cref="Activate"/> brings it forward and <see cref="Close"/> closes it.
	/// </remarks>
	Task<TResult> ShowAsync<TResult>(INotifyPropertyChanged? owner, IDialogViewModel<TResult> dialog, DialogOptions? options = null);

	/// <summary>Brings the window of a view model that is shown forward.</summary>
	/// <param name="viewModel">The view model of a dialog or a tool window that this service showed.</param>
	/// <returns>
	/// <see langword="false"/> when the service shows no dialog for the view model, as for a window that the host opened itself.
	/// </returns>
	bool Activate(INotifyPropertyChanged viewModel);

	/// <summary>
	/// Ends the dialog of a view model with its <see cref="IDialogViewModel{TResult}.DismissedResult"/>, which is how a view
	/// model other than the one of the dialog closes it.
	/// </summary>
	/// <param name="viewModel">The view model of a dialog or a tool window that this service showed.</param>
	/// <returns>
	/// <see langword="false"/> when the service shows no dialog for the view model, as for a window that the host opened itself.
	/// </returns>
	/// <remarks>The call does not ask <see cref="IDialogViewModel.CanClose"/>, because the caller decided to close the dialog.</remarks>
	bool Close(INotifyPropertyChanged viewModel);

	/// <summary>
	/// Ends every dialog that a view model opened, with the <see cref="IDialogViewModel{TResult}.DismissedResult"/> of each,
	/// which is how a session closes the dialogs it still shows when it ends.
	/// </summary>
	/// <param name="owner">The view model that opened the dialogs, such as the one of a project session that ends.</param>
	/// <returns>The number of dialogs that the call ended.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The call ends a dialog that another dialog of <paramref name="owner"/> opened as well, and a tool window of it, and it
	/// leaves the dialogs of other owners alone. A dialog that the service shows with no owner is no one's.
	/// </para>
	/// <para>
	/// The call asks no <see cref="IDialogViewModel.CanClose"/>, because the session is going away, and a view model that
	/// derives from <see cref="DialogViewModelBase{TResult}"/> cancels its busy work when the service reports the close.
	/// </para>
	/// </remarks>
	int CloseAll(INotifyPropertyChanged owner);

	/// <summary>Shows the picker of the system that opens files.</summary>
	/// <param name="owner">The view model that opens the picker, or <see langword="null"/> for the active window.</param>
	/// <param name="options">What the picker starts with, or <see langword="null"/> for <see cref="OpenFilePickerOptions.Default"/>.</param>
	/// <returns>The selected paths, or <see cref="PickerResult.Canceled"/> when the user canceled.</returns>
	/// <exception cref="InvalidOperationException">The application has no window or top level to show the picker over (Avalonia).</exception>
	/// <remarks>
	/// A selected item that has no local path is dropped, so an accepted pick with none local reads as
	/// <see cref="PickerResult.Canceled"/> on Avalonia.
	/// </remarks>
	Task<PickerResult> PickOpenFilesAsync(INotifyPropertyChanged? owner, OpenFilePickerOptions? options = null);

	/// <summary>Shows the picker of the system that names a file to write.</summary>
	/// <param name="owner">The view model that opens the picker, or <see langword="null"/> for the active window.</param>
	/// <param name="options">What the picker starts with, or <see langword="null"/> for <see cref="SaveFilePickerOptions.Default"/>.</param>
	/// <returns>The path of the file, or <see cref="PickerResult.Canceled"/> when the user canceled.</returns>
	/// <exception cref="InvalidOperationException">The application has no window or top level to show the picker over (Avalonia).</exception>
	/// <remarks>
	/// A selected file that has no local path is dropped, so an accepted pick with none local reads as
	/// <see cref="PickerResult.Canceled"/> on Avalonia.
	/// </remarks>
	Task<PickerResult> PickSaveFileAsync(INotifyPropertyChanged? owner, SaveFilePickerOptions? options = null);

	/// <summary>Shows the picker of the system that selects a folder.</summary>
	/// <param name="owner">The view model that opens the picker, or <see langword="null"/> for the active window.</param>
	/// <param name="options">What the picker starts with, or <see langword="null"/> for <see cref="FolderPickerOptions.Default"/>.</param>
	/// <returns>The path of the folder, or <see cref="PickerResult.Canceled"/> when the user canceled.</returns>
	/// <exception cref="InvalidOperationException">The application has no window or top level to show the picker over (Avalonia).</exception>
	/// <remarks>
	/// A selected folder that has no local path is dropped, so an accepted pick with none local reads as
	/// <see cref="PickerResult.Canceled"/> on Avalonia.
	/// </remarks>
	Task<PickerResult> PickFolderAsync(INotifyPropertyChanged? owner, FolderPickerOptions? options = null);
}
