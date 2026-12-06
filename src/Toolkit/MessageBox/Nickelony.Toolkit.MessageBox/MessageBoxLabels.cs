namespace Nickelony.Toolkit.MessageBox;

/// <summary>
/// The texts of the box, which a host replaces to translate them: the preset buttons and the name of the clear button of a
/// prompt field.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned. The text of a button may mark an access key with an underscore.
/// </remarks>
public sealed record MessageBoxLabels
{
	private string _ok = "OK";
	private string _yes = "Yes";
	private string _no = "No";
	private string _abort = "Abort";
	private string _retry = "Retry";
	private string _ignore = "Ignore";
	private string _cancel = "Cancel";
	private string _tryAgain = "Try Again";
	private string _continue = "Continue";
	private string _clear = "Clear";

	/// <summary>The English texts.</summary>
	public static MessageBoxLabels Default { get; } = new();

	/// <summary>The text of the OK button; defaults to <c>OK</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string OK
	{
		get => _ok;
		init => _ok = value ?? throw new ArgumentNullException(nameof(OK));
	}

	/// <summary>The text of the Yes button; defaults to <c>Yes</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Yes
	{
		get => _yes;
		init => _yes = value ?? throw new ArgumentNullException(nameof(Yes));
	}

	/// <summary>The text of the No button; defaults to <c>No</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string No
	{
		get => _no;
		init => _no = value ?? throw new ArgumentNullException(nameof(No));
	}

	/// <summary>The text of the Abort button; defaults to <c>Abort</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Abort
	{
		get => _abort;
		init => _abort = value ?? throw new ArgumentNullException(nameof(Abort));
	}

	/// <summary>The text of the Retry button; defaults to <c>Retry</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Retry
	{
		get => _retry;
		init => _retry = value ?? throw new ArgumentNullException(nameof(Retry));
	}

	/// <summary>The text of the Ignore button; defaults to <c>Ignore</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Ignore
	{
		get => _ignore;
		init => _ignore = value ?? throw new ArgumentNullException(nameof(Ignore));
	}

	/// <summary>The text of the Cancel button; defaults to <c>Cancel</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Cancel
	{
		get => _cancel;
		init => _cancel = value ?? throw new ArgumentNullException(nameof(Cancel));
	}

	/// <summary>The text of the Try Again button; defaults to <c>Try Again</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string TryAgain
	{
		get => _tryAgain;
		init => _tryAgain = value ?? throw new ArgumentNullException(nameof(TryAgain));
	}

	/// <summary>The text of the Continue button; defaults to <c>Continue</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Continue
	{
		get => _continue;
		init => _continue = value ?? throw new ArgumentNullException(nameof(Continue));
	}

	/// <summary>
	/// The name that assistive technology reads for a template button of the field of a text prompt, such as the button that
	/// clears the text in a modern theme; defaults to <c>Clear</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Clear
	{
		get => _clear;
		init => _clear = value ?? throw new ArgumentNullException(nameof(Clear));
	}
}
