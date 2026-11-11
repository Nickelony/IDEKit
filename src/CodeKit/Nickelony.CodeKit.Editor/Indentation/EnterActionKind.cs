namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>Identifies how the indentation of a new line differs from the indentation of the line above it.</summary>
public enum EnterActionKind
{
	/// <summary>The new line keeps the indentation of the line above; the default value.</summary>
	None = 0,

	/// <summary>The new line is indented one unit deeper than the line above.</summary>
	Indent = 1,

	/// <summary>
	/// The new line is indented one unit deeper than the line above, and the text after the caret moves to a further line with the indentation
	/// of the line above.
	/// </summary>
	IndentOutdent = 2,

	/// <summary>The new line is indented one unit shallower than the line above.</summary>
	Outdent = 3,
}
