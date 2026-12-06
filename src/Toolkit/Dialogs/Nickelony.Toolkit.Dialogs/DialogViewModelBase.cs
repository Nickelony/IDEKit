using System.Collections;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Nickelony.Toolkit.Dialogs;

/// <summary>
/// The base of a dialog view model: a title, accept and cancel commands, the validation that disables accept, a busy state
/// in which only cancel is live, and the request to close with a result.
/// </summary>
/// <typeparam name="TResult">The type of the result of the dialog.</typeparam>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="AcceptCommand"/> runs while <see cref="CanAccept"/> holds, and it ends the dialog with
/// <see cref="GetAcceptedResult"/>. <see cref="CancelCommand"/> asks <see cref="CanClose"/> and then ends the dialog with
/// <see cref="IDialogViewModel{TResult}.DismissedResult"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="CanAccept"/> is <see langword="false"/> while the view model is busy or has errors. A property that the view
/// model sets through <see cref="SetProperty{T}"/> refreshes it, and <see cref="RaiseCanAcceptChanged"/> refreshes it after
/// any other change.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="BeginBusy"/> disables accept, and <see cref="CancelCommand"/> or a close of the window then cancels
/// <see cref="BusyCancellationToken"/> and keeps the dialog open, so the work ends first and a second cancel closes. A
/// dialog that ends another way, such as a call of <see cref="IDialogService.Close"/> or an owner that closes, cancels the
/// token when the service reports the close, before <see cref="OnClosedCore"/> runs.
/// </description>
/// </item>
/// <item>
/// <description>
/// The view model reports a validation error with <see cref="SetErrors"/>, and <see cref="INotifyDataErrorInfo"/> lets a
/// view show it beside the field.
/// </description>
/// </item>
/// <item>
/// <description>
/// A change from another thread, such as the end of a busy scope that a worker disposes, changes the state at once and raises
/// <see cref="INotifyPropertyChanged.PropertyChanged"/>, <see cref="INotifyDataErrorInfo.ErrorsChanged"/> and the
/// <see cref="ICommand.CanExecuteChanged"/> of the commands on the thread that created the view model, through the
/// <see cref="SynchronizationContext"/> that was current there. A view model that no context served raises them on the
/// calling thread. <see cref="CloseRequested"/> is the one event that is not marshaled: <see cref="RequestClose"/> raises
/// it on the calling thread, and the dialog service accepts it from any thread.
/// </description>
/// </item>
/// </list>
/// A view model that cannot derive from this class implements <see cref="IDialogViewModel{TResult}"/> itself.
/// </remarks>
public abstract class DialogViewModelBase<TResult> : IDialogViewModel<TResult>, INotifyDataErrorInfo
{
	private readonly DialogCommand _acceptCommand;
	private readonly DialogCommand _cancelCommand;
	private readonly Dictionary<string, string[]> _errors = [];

	private readonly SynchronizationContext? _context = SynchronizationContext.Current;
	private readonly int _ownerThreadId = Environment.CurrentManagedThreadId;

	private PropertyChangedEventHandler? _propertyChanged;
	private EventHandler<DataErrorsChangedEventArgs>? _errorsChanged;
	private string? _title;
	private string? _acceptText;
	private string? _cancelText;
	private CancellationTokenSource? _busy;
	private CancellationToken _busyToken;

	/// <summary>Creates a view model that has no errors and is not busy.</summary>
	/// <param name="dismissedResult">
	/// The result of a dialog that ends with no request of the view model, or <see langword="default"/> when the type has no
	/// value for it.
	/// </param>
	protected DialogViewModelBase(TResult dismissedResult)
	{
		DismissedResult = dismissedResult;

		_acceptCommand = new DialogCommand(Accept, () => CanAccept);
		_cancelCommand = new DialogCommand(Cancel, () => true);
	}

	/// <inheritdoc/>
	public event EventHandler<CloseRequestedEventArgs<TResult>>? CloseRequested;

	event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
	{
		add => _propertyChanged += value;
		remove => _propertyChanged -= value;
	}

	event EventHandler<DataErrorsChangedEventArgs>? INotifyDataErrorInfo.ErrorsChanged
	{
		add => _errorsChanged += value;
		remove => _errorsChanged -= value;
	}

	/// <inheritdoc/>
	public TResult DismissedResult { get; }

	/// <inheritdoc/>
	public string? Title
	{
		get => _title;
		set => SetProperty(ref _title, value);
	}

	/// <inheritdoc/>
	public string? AcceptText
	{
		get => _acceptText;
		set => SetProperty(ref _acceptText, value);
	}

	/// <inheritdoc/>
	public string? CancelText
	{
		get => _cancelText;
		set => SetProperty(ref _cancelText, value);
	}

	/// <summary>The command of the accept button of the dialog frame; it is never <see langword="null"/>.</summary>
	/// <remarks>
	/// A derived view model that shows no accept button lists <see cref="IDialogViewModel"/> and re-implements the
	/// <see cref="IDialogViewModel.AcceptCommand"/> member to return <see langword="null"/>, because this member is not
	/// virtual and a nullable command here would weaken the annotation that every caller reads.
	/// </remarks>
	public ICommand AcceptCommand => _acceptCommand;

	/// <summary>
	/// The command of the cancel button of the dialog frame, which stays enabled while <see cref="IsBusy"/> holds; it is
	/// never <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// A derived view model that shows no cancel button lists <see cref="IDialogViewModel"/> and re-implements the
	/// <see cref="IDialogViewModel.CancelCommand"/> member to return <see langword="null"/>, because this member is not
	/// virtual and a nullable command here would weaken the annotation that every caller reads.
	/// </remarks>
	public ICommand CancelCommand => _cancelCommand;

	/// <inheritdoc/>
	public bool IsBusy => _busy is not null;

	/// <summary>
	/// Whether the accept command can run: the view model is not busy, has no validation error and
	/// <see cref="CanAcceptCore"/> holds.
	/// </summary>
	public bool CanAccept => !IsBusy && !HasErrors && CanAcceptCore();

	/// <inheritdoc/>
	public bool HasErrors => _errors.Count > 0;

	/// <summary>
	/// The token that <see cref="CancelCommand"/> and a close of the window cancel while the view model is busy, or a token
	/// that never cancels while it is not. A worker may end the busy scope while another thread reads the token.
	/// </summary>
	protected CancellationToken BusyCancellationToken => _busyToken;

	/// <summary>Gets the validation errors of a property, or every error of the view model.</summary>
	/// <param name="propertyName">
	/// The name of the property, or <see langword="null"/> or an empty string for every error of the view model.
	/// </param>
	/// <returns>
	/// The messages of the property, or for a <see langword="null"/> or empty name the messages of the whole view model
	/// (those that <see cref="SetErrors"/> stored with an empty name) and of each property together, as the
	/// <c>ObservableValidator</c> of CommunityToolkit does; an empty sequence when there are none.
	/// </returns>
	public IEnumerable GetErrors(string? propertyName)
	{
		if (string.IsNullOrEmpty(propertyName))
			return _errors.Values.SelectMany(messages => messages).ToArray();

		return _errors.TryGetValue(propertyName, out string[]? errors) ? errors : Array.Empty<string>();
	}

	/// <summary>Ends the dialog with <see cref="GetAcceptedResult"/> when <see cref="CanAccept"/> holds.</summary>
	public void Accept()
	{
		if (CanAccept)
			RequestClose(GetAcceptedResult());
	}

	/// <summary>
	/// Ends the dialog with <see cref="IDialogViewModel{TResult}.DismissedResult"/> when <see cref="CanClose"/> allows it;
	/// while the view model is busy, it cancels <see cref="BusyCancellationToken"/> and keeps the dialog open.
	/// </summary>
	public void Cancel()
	{
		if (TryCancelBusy())
			return;

		if (CanClose())
			RequestClose(DismissedResult);
	}

	/// <summary>
	/// Whether the user may dismiss the dialog, which a derived class overrides to keep it open, such as while it asks about
	/// unsaved changes; defaults to <see langword="true"/>.
	/// </summary>
	/// <returns><see langword="false"/> to keep the dialog open.</returns>
	/// <remarks>
	/// The call comes after the busy state: while the view model is busy, <see cref="CancelCommand"/> and a close of the window
	/// cancel <see cref="BusyCancellationToken"/> and keep the dialog open without asking, so an override needs no busy check
	/// and never has to call the base.
	/// </remarks>
	public virtual bool CanClose() => true;

	/// <inheritdoc/>
	public virtual void OnOpened() { }

	/// <summary>
	/// Invoked once the dialog has closed, whatever the way, after the base has canceled the work of a busy view model; the
	/// default does nothing.
	/// </summary>
	protected virtual void OnClosedCore() { }

	/// <summary>Asks the service to end the dialog with a result, which does not ask <see cref="CanClose"/>.</summary>
	/// <param name="result">The result of the dialog.</param>
	/// <remarks>
	/// The call raises <see cref="CloseRequested"/> on the calling thread, which is not marshaled to the thread that created
	/// the view model, and the dialog service accepts the request from any thread.
	/// </remarks>
	protected void RequestClose(TResult result) => CloseRequested?.Invoke(this, new CloseRequestedEventArgs<TResult>(result));

	/// <summary>Returns the result of an accepted dialog, which the view model reads from its fields.</summary>
	protected abstract TResult GetAcceptedResult();

	/// <summary>
	/// Whether the state of the view model lets the dialog accept, which a derived class overrides to state a rule that
	/// the errors do not hold; defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>The view model calls <see cref="RaiseCanAcceptChanged"/> when the answer changes.</remarks>
	protected virtual bool CanAcceptCore() => true;

	/// <summary>Raises <see cref="INotifyPropertyChanged.PropertyChanged"/> for a property of the view model.</summary>
	/// <param name="propertyName">The name of the property, which defaults to the name of the caller.</param>
	protected void RaisePropertyChanged([CallerMemberName] string? propertyName = null)
	{
		RunOnOwnerThread(() =>
		{
			_propertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
			_acceptCommand.RaiseCanExecuteChanged();
		});
	}

	/// <summary>Sets a field and raises <see cref="INotifyPropertyChanged.PropertyChanged"/> when the value changed.</summary>
	/// <typeparam name="T">The type of the property.</typeparam>
	/// <param name="field">The field that holds the value.</param>
	/// <param name="value">The new value.</param>
	/// <param name="propertyName">The name of the property, which defaults to the name of the caller.</param>
	/// <returns><see langword="true"/> when the value differed from the field.</returns>
	protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
	{
		if (EqualityComparer<T>.Default.Equals(field, value))
			return false;

		field = value;

		RaisePropertyChanged(propertyName);

		return true;
	}

	/// <summary>Refreshes <see cref="AcceptCommand"/> after a change that no <see cref="SetProperty{T}"/> call announced.</summary>
	protected void RaiseCanAcceptChanged() => RunOnOwnerThread(_acceptCommand.RaiseCanExecuteChanged);

	/// <summary>Marks the view model busy, which disables accept until the returned scope is disposed.</summary>
	/// <returns>The scope that ends the busy state when it is disposed.</returns>
	/// <exception cref="InvalidOperationException">The view model is busy already.</exception>
	protected IDisposable BeginBusy()
	{
		if (_busy is not null)
			throw new InvalidOperationException("The view model is busy already.");

		var source = new CancellationTokenSource();

		_busyToken = source.Token;
		_busy = source;

		RaisePropertyChanged(nameof(IsBusy));

		return new BusyScope(this, source);
	}

	/// <summary>Replaces the validation errors of a property, and clears them with <see langword="null"/> or an empty list.</summary>
	/// <param name="propertyName">The property, or an empty string for an error of the whole view model.</param>
	/// <param name="errors">The messages of the property.</param>
	protected void SetErrors(string propertyName, IEnumerable<string>? errors)
	{
		ArgumentNullException.ThrowIfNull(propertyName);

		string[] messages = errors?.ToArray() ?? [];

		if (messages.Length > 0)
			_errors[propertyName] = messages;
		else if (!_errors.Remove(propertyName))
			return;

		RunOnOwnerThread(() => _errorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName)));

		RaisePropertyChanged(nameof(HasErrors));
	}

	/// <summary>Clears the validation errors of every property.</summary>
	protected void ClearErrors()
	{
		foreach (string propertyName in _errors.Keys.ToArray())
			SetErrors(propertyName, errors: null);
	}

	void IDialogViewModel.OnClosed()
	{
		_ = TryCancelBusy();

		OnClosedCore();
	}

	bool IDialogViewModel.CanClose() => !TryCancelBusy() && CanClose();

	// Cancels the work of a busy view model, and tells whether there was any.
	private bool TryCancelBusy()
	{
		CancellationTokenSource? busy = _busy;

		if (busy is null)
			return false;

		try
		{
			busy.Cancel();
		}
		catch (ObjectDisposedException)
		{
			// A worker on another thread ended its scope in the same moment, so no work is left to cancel.
		}

		return true;
	}

	// Runs the action at once on the thread that created the view model, and posts it there from another thread.
	private void RunOnOwnerThread(Action action)
	{
		if (_context is null || Environment.CurrentManagedThreadId == _ownerThreadId)
			action();
		else
			_context.Post(_ => action(), state: null);
	}

	private void EndBusy(CancellationTokenSource source)
	{
		if (!ReferenceEquals(_busy, source))
			return;

		_busy = null;
		_busyToken = CancellationToken.None;

		source.Dispose();

		RaisePropertyChanged(nameof(IsBusy));
	}

	private sealed class BusyScope(DialogViewModelBase<TResult> owner, CancellationTokenSource source) : IDisposable
	{
		public void Dispose() => owner.EndBusy(source);
	}
}
