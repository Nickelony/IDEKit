namespace Nickelony.Toolkit.TextFiles;

/// <summary>Identifies the line terminator that a file ends its lines with.</summary>
public enum EndOfLineStyle
{
	/// <summary>A line feed.</summary>
	Lf = 0,

	/// <summary>A carriage return followed by a line feed.</summary>
	CrLf = 1,

	/// <summary>A carriage return.</summary>
	Cr = 2,
}
