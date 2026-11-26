namespace Nickelony.Toolkit.Dialogs;

/// <summary>The result with which a view model asks the service to close its dialog.</summary>
/// <typeparam name="TResult">The type of the result.</typeparam>
public sealed class CloseRequestedEventArgs<TResult> : EventArgs
{
	/// <summary>Creates the arguments of a request to close.</summary>
	/// <param name="result">The result that the dialog ends with.</param>
	public CloseRequestedEventArgs(TResult result) => Result = result;

	/// <summary>The result that the dialog ends with.</summary>
	public TResult Result { get; }
}
