namespace Nickelony.Toolkit.Dialogs;

/// <summary>The texts of the buttons of the dialog frame, which a host replaces to translate them.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned. A view model overrides a text for its own dialog with
/// <see cref="IDialogViewModel.AcceptText"/> and <see cref="IDialogViewModel.CancelText"/>.
/// </remarks>
public sealed record DialogLabels
{
	private string _accept = "OK";
	private string _cancel = "Cancel";

	/// <summary>The English texts.</summary>
	public static DialogLabels Default { get; } = new();

	/// <summary>The text of the accept button; defaults to <c>OK</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Accept
	{
		get => _accept;
		init => _accept = value ?? throw new ArgumentNullException(nameof(Accept));
	}

	/// <summary>The text of the cancel button; defaults to <c>Cancel</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Cancel
	{
		get => _cancel;
		init => _cancel = value ?? throw new ArgumentNullException(nameof(Cancel));
	}
}
