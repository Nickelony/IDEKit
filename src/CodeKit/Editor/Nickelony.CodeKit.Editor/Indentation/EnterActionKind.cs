namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>
/// Identifies how the indentation of a line differs from the indentation of the line above it, or that the line
/// is left alone.
/// </summary>
/// <remarks>
/// The enum can grow as the indentation strategy learns another way to treat a new line, and an existing value keeps
/// its meaning.
/// </remarks>
public enum EnterActionKind
{
	/// <summary>The new line keeps the indentation of the line above; the default value.</summary>
	None = 0,

	/// <summary>The new line is indented one unit deeper than the line above.</summary>
	Indent = 1,

	/// <summary>
	/// The new line is indented one unit deeper than the line above, and the text after the caret moves
	/// to a further line with the indentation of the line above.
	/// </summary>
	IndentOutdent = 2,

	/// <summary>The new line is indented one unit shallower than the line above.</summary>
	Outdent = 3,

	/// <summary>
	/// The line is left as it is: no indentation edit and no appended text, as inside a multi-line literal.
	/// </summary>
	LeaveUnchanged = 4,
}
