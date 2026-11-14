namespace Nickelony.CodeKit.Editor.LineEditing;

/// <summary>Selects the line command that <see cref="LineEditPlanner"/> plans.</summary>
/// <remarks>
/// The enum can grow as the editor gains line commands, such as starting a new line above or below, or sorting lines, so a host that switches
/// over it keeps a default branch. A member keeps its value, and a command that a host does not know is the host's to ignore or to report.
/// </remarks>
public enum LineEditKind
{
	/// <summary>Copies the lines of the selection above themselves; the selection stays on the upper copy.</summary>
	DuplicateUp = 0,

	/// <summary>Copies the lines of the selection below themselves; the selection moves to the lower copy.</summary>
	DuplicateDown = 1,

	/// <summary>Swaps the lines of the selection with the line above them.</summary>
	MoveUp = 2,

	/// <summary>Swaps the lines of the selection with the line below them.</summary>
	MoveDown = 3,

	/// <summary>Joins the lines of the selection into one line, or the caret's line with the next line when the selection spans one line.</summary>
	Join = 4,

	/// <summary>Deletes the lines of the selection together with their terminators.</summary>
	Delete = 5,

	/// <summary>Starts a new line below the lines of the selection and puts the caret on it, at the indentation that the request asks for.</summary>
	InsertLineBelow = 6,

	/// <summary>Starts a new line above the lines of the selection and puts the caret on it, at the indentation that the request asks for.</summary>
	InsertLineAbove = 7,

	/// <summary>
	/// Deletes the text from the caret to the end of its line, or the line break when the caret is at the end of the line, so the next line joins it.
	/// </summary>
	DeleteToLineEnd = 8,

	/// <summary>Turns the selected text, or the word at the caret, into upper case, or into lower case when it is upper case already.</summary>
	ToggleCase = 9,
}
