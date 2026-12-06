namespace Nickelony.Toolkit.MessageBox;

/// <summary>Names which preset button answers the Enter key.</summary>
/// <remarks>The set is closed because a preset button set has at most three buttons.</remarks>
public enum MessageBoxDefaultButton
{
	/// <summary>No button answers Enter.</summary>
	None = -1,

	/// <summary>The first button.</summary>
	Button1 = 0,

	/// <summary>The second button, or no button when the set has only one.</summary>
	Button2 = 1,

	/// <summary>The third button, or no button when the set has fewer.</summary>
	Button3 = 2,
}
