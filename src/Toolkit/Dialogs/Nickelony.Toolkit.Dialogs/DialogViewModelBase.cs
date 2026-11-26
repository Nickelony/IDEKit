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
/// <see cref="BusyCancellationToken"/> and keeps the dialog open, so the work ends first and a second cancel closes.
/// </description>
/// </item>
/// <item>
/// <description>
/// The view model reports a validation error with <see cref="SetErrors"/>, and <see cref="INotifyDataErrorInfo"/> lets a
/// view show it beside the field.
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

	private PropertyChangedEventHandler? _propertyChanged;
	private EventHandler<DataErrorsChangedEventArgs>? _errorsChanged;
	private string? _title;
	private string? _acceptText;
	private string? _cancelText;
	private CancellationTokenSource? _busy;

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

	/// <inheritdoc/>
	public ICommand AcceptCommand => _acceptCommand;

	/// <inheritdoc/>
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
	/// that never cancels while it is not.
	/// </summary>
	protected CancellationToken BusyCancellationToken => _busy?.Token ?? CancellationToken.None;

	/// <inheritdoc/>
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
		if (CanClose())
			RequestClose(DismissedResult);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// While the view model is busy, the call cancels <see cref="BusyCancellationToken"/> and returns
	/// <see langword="false"/>, so the user stops the work first and closes the dialog with a second cancel. Otherwise, it
	/// returns <see langword="true"/>, which a derived class overrides to keep the dialog open.
	/// </remarks>
	public virtual bool CanClose()
	{
		if (_busy is null)
			return true;

		_busy.Cancel();

		return false;
	}

	/// <inheritdoc/>
	public virtual void OnOpened() { }

	/// <inheritdoc/>
	public virtual void OnClosed() { }

	/// <summary>Asks the service to end the dialog with a result, which does not ask <see cref="CanClose"/>.</summary>
	/// <param name="result">The result of the dialog.</param>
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
		_propertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

		RaiseCanAcceptChanged();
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
	protected void RaiseCanAcceptChanged() => _acceptCommand.RaiseCanExecuteChanged();

	/// <summary>Marks the view model busy, which disables accept until the returned scope is disposed.</summary>
	/// <returns>The scope that ends the busy state when it is disposed.</returns>
	/// <exception cref="InvalidOperationException">The view model is busy already.</exception>
	protected IDisposable BeginBusy()
	{
		if (_busy is not null)
			throw new InvalidOperationException("The view model is busy already.");

		var source = new CancellationTokenSource();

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

		_errorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propertyName));

		RaisePropertyChanged(nameof(HasErrors));
	}

	/// <summary>Clears the validation errors of every property.</summary>
	protected void ClearErrors()
	{
		foreach (string propertyName in _errors.Keys.ToArray())
			SetErrors(propertyName, errors: null);
	}

	private void EndBusy(CancellationTokenSource source)
	{
		if (!ReferenceEquals(_busy, source))
			return;

		_busy = null;

		source.Dispose();

		RaisePropertyChanged(nameof(IsBusy));
	}

	private sealed class BusyScope(DialogViewModelBase<TResult> owner, CancellationTokenSource source) : IDisposable
	{
		public void Dispose() => owner.EndBusy(source);
	}
}
