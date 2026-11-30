namespace Nickelony.Toolkit.TextFiles;

/// <summary>Identifies the line terminator that a text or a file uses.</summary>
/// <remarks>
/// <see cref="LineTerminatorDetector"/> reports it. The style describes the text and does not rewrite its terminators.
/// <see cref="Mixed"/> and <see cref="None"/> describe a text that was read, so a setting that names
/// the terminator to write, such as the <c>end_of_line</c> of an <c>.editorconfig</c> file, accepts only <see cref="CrLf"/>,
/// <see cref="Lf"/> and <see cref="Cr"/>.
/// </remarks>
public enum LineTerminatorStyle
{
	/// <summary>A carriage return followed by a line feed.</summary>
	CrLf = 0,

	/// <summary>A line feed.</summary>
	Lf = 1,

	/// <summary>A carriage return.</summary>
	Cr = 2,

	/// <summary>More than one line terminator style.</summary>
	Mixed = 3,

	/// <summary>No line terminators.</summary>
	None = 4,
}
