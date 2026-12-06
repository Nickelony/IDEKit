namespace Nickelony.Toolkit.MessageBox;

/// <summary>
/// What a text prompt asks for: the text its field starts with, the hint of an empty field and the check of the text.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only what is needed with a <c>with</c> expression. The record belongs
/// to one call, so it is not part of <c>MessageBoxPresenter.DefaultOptions</c>. The texts of the prompt, such as the name of
/// the clear button of its field, are <see cref="MessageBoxLabels"/> of the presentation options.
/// </remarks>
public sealed record MessageBoxPromptOptions
{
	private string _initialValue = string.Empty;

	/// <summary>The options with the default of every option: an empty field with no hint and no check.</summary>
	public static MessageBoxPromptOptions Default { get; } = new();

	/// <summary>
	/// The text that the field starts with, selected so typing replaces it; defaults to an empty string.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string InitialValue
	{
		get => _initialValue;
		init => _initialValue = value ?? throw new ArgumentNullException(nameof(InitialValue));
	}

	/// <summary>The hint that an empty field shows; defaults to <see langword="null"/>, which shows none.</summary>
	public string? Placeholder { get; init; }

	/// <summary>
	/// The check of the text, which returns <see langword="null"/> when the text
	/// is acceptable and otherwise the message that shows below the field; defaults to <see langword="null"/>,
	/// which accepts every text.
	/// </summary>
	/// <remarks>
	/// While the check returns a message, the accept button stays disabled and Enter answers nothing. An empty string
	/// refuses the text and shows no message, so an empty field can stay quiet. The check runs on the UI thread
	/// after each change of the text and must not throw.
	/// </remarks>
	public Func<string, string?>? Validate { get; init; }
}
