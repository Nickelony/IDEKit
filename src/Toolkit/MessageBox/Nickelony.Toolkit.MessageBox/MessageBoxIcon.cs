namespace Nickelony.Toolkit.MessageBox;

/// <summary>The icon a message box shows beside its message, named as the Windows message box names them.</summary>
/// <remarks>The set is closed because it mirrors the icons of the Windows message box.</remarks>
public enum MessageBoxIcon
{
	/// <summary>No icon, and the message takes the room.</summary>
	None = 0,

	/// <summary>A question mark, for a message that asks.</summary>
	Question = 1,

	/// <summary>A cross, for a failure.</summary>
	Error = 2,

	/// <summary>An exclamation mark, for a risk.</summary>
	Warning = 3,

	/// <summary>An "i", for a fact.</summary>
	Information = 4,
}
