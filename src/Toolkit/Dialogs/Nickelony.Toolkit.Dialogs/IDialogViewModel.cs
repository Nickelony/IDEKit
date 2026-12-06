using System.ComponentModel;
using System.Windows.Input;

namespace Nickelony.Toolkit.Dialogs;

/// <summary>
/// What a dialog shows of its view model before it knows the type of the result: the title, the accept and cancel
/// commands, the busy state, and the hooks of its life.
/// </summary>
/// <remarks>
/// <para>
/// Every member but <see cref="INotifyPropertyChanged.PropertyChanged"/> has a default, so a view model that only needs a
/// result implements <see cref="IDialogViewModel{TResult}"/> and nothing more. A host that raises
/// <see cref="INotifyPropertyChanged.PropertyChanged"/> for a member that it implements refreshes the frame of the dialog.
/// </para>
/// <para>
/// <see cref="DialogViewModelBase{TResult}"/> implements the whole contract, including the validation that disables
/// the accept command.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a view model that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IDialogViewModel : INotifyPropertyChanged
{
	/// <summary>
	/// The title of the dialog window, and the caption of its overlay, which follow a change while the dialog is shown;
	/// defaults to <see langword="null"/>, which shows none.
	/// </summary>
	string? Title => null;

	/// <summary>
	/// The command of the accept button of the dialog frame, or <see langword="null"/> when the frame shows no such button;
	/// defaults to <see langword="null"/>.
	/// </summary>
	ICommand? AcceptCommand => null;

	/// <summary>
	/// The command of the cancel button of the dialog frame, which stays enabled while <see cref="IsBusy"/> holds, or
	/// <see langword="null"/> when the frame shows no such button; defaults to <see langword="null"/>.
	/// </summary>
	ICommand? CancelCommand => null;

	/// <summary>
	/// The text of the accept button, or <see langword="null"/> for the text of the <see cref="DialogLabels"/> of the
	/// service; defaults to <see langword="null"/>.
	/// </summary>
	string? AcceptText => null;

	/// <summary>
	/// The text of the cancel button, or <see langword="null"/> for the text of the <see cref="DialogLabels"/> of the
	/// service; defaults to <see langword="null"/>.
	/// </summary>
	string? CancelText => null;

	/// <summary>Whether the dialog works on something that only the cancel button may interrupt; defaults to <see langword="false"/>.</summary>
	bool IsBusy => false;

	/// <summary>
	/// Asks whether the user may dismiss the dialog, which the service calls when the user closes its window with the close
	/// button or Alt+F4, and which a view model calls before it closes by a cancel.
	/// </summary>
	/// <returns>
	/// <see langword="false"/> to keep the dialog open, such as while it asks about unsaved changes; defaults to
	/// <see langword="true"/>.
	/// </returns>
	/// <remarks>
	/// The call runs on the UI thread, and the dialog is never asked once it ended. A close that the view model requests with
	/// a result, a call of <see cref="IDialogService.Close"/> and an owner that closes do not ask.
	/// <para>
	/// The call is the close attempt, so an implementation may act on it, and a caller that is not the service must not
	/// make it only to learn the answer: while it is busy, <see cref="DialogViewModelBase{TResult}"/> cancels its busy work
	/// and answers <see langword="false"/> through this member. A caller that only wants the answer reads the public
	/// <see cref="DialogViewModelBase{TResult}.CanClose"/> of the base, which changes nothing.
	/// </para>
	/// </remarks>
	bool CanClose() => true;

	/// <summary>Invoked on the UI thread once the dialog is on screen; the default does nothing.</summary>
	void OnOpened() { }

	/// <summary>Invoked once the dialog has closed, whatever the way, and before the call that showed it returns its result; the default does nothing.</summary>
	void OnClosed() { }
}

/// <summary>A dialog view model whose dialog ends with a typed result, which the service returns.</summary>
/// <typeparam name="TResult">The type of the result.</typeparam>
/// <remarks>
/// The view model ends its dialog by raising <see cref="CloseRequested"/> with the result, and a dialog that the user closes
/// by another way ends with <see cref="DismissedResult"/>. A view model that completes with a bool is the common case,
/// and a dialog that picks a value completes with the value.
/// Members added after 1.0 arrive as default interface members, so a view model that the host wrote keeps compiling.
/// </remarks>
public interface IDialogViewModel<TResult> : IDialogViewModel
{
	/// <summary>
	/// Raised when the view model asks the service to close its dialog with a result; the service ends the dialog and
	/// returns the result from the call that showed it.
	/// </summary>
	/// <remarks>
	/// The view model raises the event on the thread that calls it, and the dialog service accepts the request from any
	/// thread, because the session of the dialog is thread-safe and the presenter marshals the close to the UI thread.
	/// </remarks>
	event EventHandler<CloseRequestedEventArgs<TResult>>? CloseRequested;

	/// <summary>
	/// The result of a dialog that ends without a request of the view model, such as a window that the user closes or a
	/// call of <see cref="IDialogService.Close"/>.
	/// </summary>
	TResult DismissedResult { get; }
}
