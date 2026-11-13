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
}
