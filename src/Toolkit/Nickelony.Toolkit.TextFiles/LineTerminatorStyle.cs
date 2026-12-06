namespace Nickelony.Toolkit.TextFiles;

/// <summary>Identifies the line terminator that a text or a file uses.</summary>
/// <remarks>
/// <see cref="LineTerminatorDetector"/> reports it, and <see cref="TextFileFormat"/> holds it. The style describes the text and
/// does not rewrite its terminators. <see cref="Mixed"/> and <see cref="None"/> describe a text that was read, so a member that
/// names the terminator to write, such as the <c>end_of_line</c> of an <c>.editorconfig</c> file, takes a
/// <see cref="LineTerminator"/> and not a style, and <see cref="LineTerminatorStyleExtensions.ToTerminator"/> converts a style
/// that names one. In a <see cref="TextFileFormat"/> of a new file, <see cref="None"/> also means that no terminator is chosen
/// yet, so the platform default applies.
/// The set is closed because a text ends its lines in CRLF, LF, or CR, mixes them, or holds no line end, so a
/// <see langword="switch"/> over it needs no default branch.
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
