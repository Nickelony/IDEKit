namespace Nickelony.CodeKit.Editor.LineEditing;

/// <summary>Selects the command that <see cref="LineEditPlanner"/> plans.</summary>
/// <remarks>
/// The enum can grow as the editor gains commands, so a host that switches over it keeps a default branch.
/// A member keeps its value, and a command that a host does not know is the host's to ignore or to report.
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

	/// <summary>
	/// Joins the lines of the selection into one line, or the caret's line with the next line when the selection spans
	/// one line.
	/// </summary>
	Join = 4,

	/// <summary>Deletes the lines of the selection together with their terminators.</summary>
	Delete = 5,

	/// <summary>
	/// Starts a new line below the lines of the selection and puts the caret on it, at the indentation that the request
	/// asks for.
	/// </summary>
	InsertLineBelow = 6,

	/// <summary>
	/// Starts a new line above the lines of the selection and puts the caret on it, at the indentation that the request
	/// asks for.
	/// </summary>
	InsertLineAbove = 7,

	/// <summary>
	/// Deletes the text from the caret to the end of its line, or the line break when the caret is at the end
	/// of the line, so the next line joins it.
	/// </summary>
	DeleteToLineEnd = 8,

	/// <summary>
	/// Turns the selected text, or the word at the caret, into upper case, or into lower case when it is upper
	/// case already.
	/// </summary>
	ToggleCase = 9,

	/// <summary>Sorts the lines of the selection in code point order, and keeps equal lines in their order.</summary>
	SortLinesAscending = 10,

	/// <summary>
	/// Sorts the lines of the selection in descending code point order, and keeps equal lines in their order.
	/// </summary>
	SortLinesDescending = 11,

	/// <summary>Reverses the order of the lines of the selection.</summary>
	ReverseLines = 12,

	/// <summary>Removes every line of the selection whose text an earlier line of the selection already has.</summary>
	RemoveDuplicateLines = 13,

	/// <summary>Removes the spaces and tabs that end each line of the selection.</summary>
	TrimTrailingWhitespace = 14,

	/// <summary>
	/// Converts the selected text, or the word at the caret, to Title Case: capitalized words with a space
	/// between them.
	/// </summary>
	ConvertToTitleCase = 15,

	/// <summary>
	/// Converts the selected text, or the word at the caret, to camelCase: joined words,
	/// each but the first capitalized.
	/// </summary>
	ConvertToCamelCase = 16,

	/// <summary>
	/// Converts the selected text, or the word at the caret, to snake_case: lower case words joined with underscores.
	/// </summary>
	ConvertToSnakeCase = 17,

	/// <summary>
	/// Converts the selected text, or the word at the caret, to kebab-case: lower case words joined with hyphens.
	/// </summary>
	ConvertToKebabCase = 18,

	/// <summary>
	/// Swaps the characters before and after the caret, or the last two characters of the line when the caret
	/// is at its end.
	/// </summary>
	SwapCharacters = 19,

	/// <summary>
	/// Swaps the word at the caret with the next word of the line, or the last two words when no word follows.
	/// </summary>
	SwapWords = 20,
}
