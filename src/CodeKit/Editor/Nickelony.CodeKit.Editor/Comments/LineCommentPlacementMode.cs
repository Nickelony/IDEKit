namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>
/// Specifies where the line-comment delimiter goes on each line that a comment transformation touches.
/// </summary>
/// <remarks>
/// The placement only affects commenting: uncommenting finds the delimiter after the indentation of each line,
/// wherever the placement put it.
/// </remarks>
public enum LineCommentPlacementMode
{
	/// <summary>
	/// Puts the delimiter after the indentation of its own line, and leaves a line of whitespace only as it is.
	/// </summary>
	AtLineIndentation = 0,

	/// <summary>
	/// Puts the delimiter on every line after the indentation that all the lines share,
	/// so the delimiters line up, and leaves a line of whitespace only as it is unless every selected line is blank,
	/// in which case each gets the delimiter.
	/// </summary>
	/// <remarks>
	/// The shared indentation is the longest leading run of spaces and tabs that every non-blank
	/// line begins with, as the line comment command of VS Code aligns the delimiters.
	/// </remarks>
	AtMinimumIndentation = 1,
}
