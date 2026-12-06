namespace Nickelony.CodeKit.Editor.Navigation;

/// <summary>Specifies whether applying a navigation location focuses the editor.</summary>
/// <remarks>
/// The zero value is <see cref="Focus"/>, the most common choice, so a <see langword="default"/> value
/// focuses the editor; the Framework Design Guidelines give zero to the most common default when no inert member fits.
/// The set is closed because applying a location either focuses the editor or leaves the focus alone.
/// </remarks>
public enum EditorFocusMode
{
	/// <summary>Focuses the editor before the location is applied.</summary>
	Focus = 0,
	/// <summary>Leaves the focus where it is.</summary>
	LeaveUnchanged = 1,
}
