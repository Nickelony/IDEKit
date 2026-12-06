namespace Nickelony.Toolkit.TextFiles;

/// <summary>
/// Names a <see cref="LineTerminatorStyle"/> the way an editor's status bar shows it, and converts it to the
/// <see cref="LineTerminator"/> that it names.
/// </summary>
public static class LineTerminatorStyleExtensions
{
	/// <summary>Returns the label of a style: "LF", "CRLF", "CR" or "Mixed".</summary>
	/// <param name="style">The style to name.</param>
	/// <returns>
	/// The label; for <see cref="LineTerminatorStyle.None"/>, the label of the terminator that an editor inserts
	/// for a new line.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not a defined style.</exception>
	/// <remarks>
	/// A text without a line terminator has no style of its own, and the editor engines insert the platform's
	/// terminator (<see cref="Environment.NewLine"/>) for its first new line, so that terminator names the style.
	/// </remarks>
	public static string GetDisplayName(this LineTerminatorStyle style)
	{
		return style switch
		{
			LineTerminatorStyle.Lf => "LF",
			LineTerminatorStyle.CrLf => "CRLF",
			LineTerminatorStyle.Cr => "CR",
			LineTerminatorStyle.Mixed => "Mixed",
			LineTerminatorStyle.None => LineTerminatorOperations.PlatformStyle.GetDisplayName(),
			_ => throw new ArgumentOutOfRangeException(nameof(style), style, "The style is not defined."),
		};
	}

	/// <summary>Returns the terminator that a style names.</summary>
	/// <param name="style">The style to convert.</param>
	/// <returns>
	/// <see cref="LineTerminator.CrLf"/>, <see cref="LineTerminator.Lf"/> or <see cref="LineTerminator.Cr"/> for the style of that
	/// name; <see langword="null"/> for <see cref="LineTerminatorStyle.Mixed"/> and <see cref="LineTerminatorStyle.None"/>, which name no
	/// single terminator.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not a defined style.</exception>
	/// <remarks>
	/// A host that detects the style of a text and then writes a terminator converts it here, and decides for itself what
	/// <see langword="null"/> means, such as the terminator that the file used before or the one of the platform.
	/// </remarks>
	public static LineTerminator? ToTerminator(this LineTerminatorStyle style)
	{
		return style switch
		{
			LineTerminatorStyle.CrLf => LineTerminator.CrLf,
			LineTerminatorStyle.Lf => LineTerminator.Lf,
			LineTerminatorStyle.Cr => LineTerminator.Cr,
			LineTerminatorStyle.Mixed or LineTerminatorStyle.None => null,
			_ => throw new ArgumentOutOfRangeException(nameof(style), style, "The style is not defined."),
		};
	}
}
