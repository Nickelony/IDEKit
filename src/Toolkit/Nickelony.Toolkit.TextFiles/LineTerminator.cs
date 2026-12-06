namespace Nickelony.Toolkit.TextFiles;

/// <summary>Names a line terminator that an operation or a setting writes.</summary>
/// <remarks>
/// The set is closed: it holds the three terminators that a line of text can end in. <see cref="LineTerminatorStyle"/>
/// describes a text that was read, so it can also say that the text mixes terminators or holds none, which no terminator to
/// write can: <see cref="LineTerminatorStyleExtensions.ToTerminator"/> turns a style into a terminator when it names one.
/// </remarks>
public enum LineTerminator
{
	/// <summary>A carriage return followed by a line feed.</summary>
	CrLf = 0,

	/// <summary>A line feed.</summary>
	Lf = 1,

	/// <summary>A carriage return.</summary>
	Cr = 2,
}
