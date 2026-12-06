namespace Nickelony.Toolkit.MessageBox;

/// <summary>What the user answered: the outcome of the preset button the user chose.</summary>
/// <remarks>
/// <para>
/// <see cref="None"/> is the answer of a message box that closed without a choice, such as one whose preset buttons
/// include no cancel button.
/// </para>
/// <para>
/// The enum can grow as the package learns another preset button, so a host that switches over it keeps a default
/// branch.
/// </para>
/// </remarks>
public enum MessageBoxOutcome
{
	/// <summary>The box closed without a choice.</summary>
	None = 0,

	/// <summary>The OK button.</summary>
	OK = 1,

	/// <summary>The Cancel button, or the Escape key and the close button where the set has one.</summary>
	Cancel = 2,

	/// <summary>The Abort button.</summary>
	Abort = 3,

	/// <summary>The Retry button.</summary>
	Retry = 4,

	/// <summary>The Ignore button.</summary>
	Ignore = 5,

	/// <summary>The Yes button.</summary>
	Yes = 6,

	/// <summary>The No button.</summary>
	No = 7,

	/// <summary>The Try Again button.</summary>
	TryAgain = 8,

	/// <summary>The Continue button.</summary>
	Continue = 9,
}
