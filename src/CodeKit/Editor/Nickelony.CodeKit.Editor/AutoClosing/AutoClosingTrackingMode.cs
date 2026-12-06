namespace Nickelony.CodeKit.Editor.AutoClosing;

/// <summary>
/// Determines when existing closing text is skipped (overtyped) or an auto-closing pair is removed on Backspace.
/// </summary>
/// <remarks>The enum can grow as the tracking learns another rule, and an existing value keeps its meaning.</remarks>
public enum AutoClosingTrackingMode
{
	/// <summary>
	/// Applies only when the closing text was inserted and tracked by an auto-closing service; content loaded or typed
	/// through other paths is never skipped or removed as a pair.
	/// </summary>
	TrackedOnly = 0,

	/// <summary>Applies whenever the surrounding text matches the pair, regardless of which path produced it.</summary>
	Always = 1,

	/// <summary>
	/// Never applies: typing the closing text is normal text input, and Backspace is left to the editor.
	/// </summary>
	Never = 2,
}
