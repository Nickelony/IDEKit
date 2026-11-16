namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>
/// Selects where the caret and the selection go when a conversion replaces the indentation they sit in.
/// </summary>
public enum IndentationCaretMode
{
	/// <summary>
	/// The editor's anchors place a position inside a replaced indentation, at an end of the new indentation.
	/// </summary>
	Anchored = 0,

	/// <summary>
	/// A position inside a replaced indentation keeps its visual column, clamped to the width of the new indentation.
	/// </summary>
	/// <remarks>
	/// A column inside a tab of the new indentation places the position before that tab.
	/// </remarks>
	VisualColumn = 1,
}
