using System.Buffers;

namespace Nickelony.Toolkit.TextFiles;

/// <summary>
/// Owns the line-terminator rules that text primitives share: LF, CRLF, and lone CR are line terminators,
/// and CRLF counts as one.
/// </summary>
/// <remarks>
/// A scan that needs the terminator's index may use <c>IndexOfAny('\r', '\n')</c>
/// directly for vectorization. A scan that counts the Unicode line and paragraph separators as well
/// passes <see cref="LineTerminatorMode.Unicode"/>.
/// </remarks>
public static class LineTerminatorOperations
{
	private static readonly SearchValues<char> s_unicodeTerminators = SearchValues.Create("\r\n\x0085\x2028\x2029");

	/// <summary>
	/// The style of <see cref="Environment.NewLine"/>, which the display name
	/// of <see cref="LineTerminatorStyle.None"/> shows.
	/// </summary>
	internal static LineTerminatorStyle PlatformStyle { get; } = Environment.NewLine == "\r\n" ? LineTerminatorStyle.CrLf : LineTerminatorStyle.Lf;

	/// <summary>Returns the text of a terminator.</summary>
	/// <param name="terminator">The terminator to look up.</param>
	/// <returns>LF, CRLF or CR as text.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="terminator"/> is not a defined terminator.</exception>
	public static string GetText(LineTerminator terminator)
	{
		return terminator switch
		{
			LineTerminator.Lf => "\n",
			LineTerminator.CrLf => "\r\n",
			LineTerminator.Cr => "\r",
			_ => throw new ArgumentOutOfRangeException(nameof(terminator), terminator, "The terminator is not defined."),
		};
	}

	/// <summary>Determines whether the characters form a CRLF pair, which counts as one line terminator.</summary>
	/// <param name="before">The character before the boundary.</param>
	/// <param name="after">The character after the boundary.</param>
	/// <returns><see langword="true"/> when the pair is <c>\r\n</c>.</returns>
	public static bool IsCrLfPair(char before, char after) => before == '\r' && after == '\n';

	/// <summary>Returns the index of the first line terminator of a mode in the text.</summary>
	/// <param name="text">The text to scan.</param>
	/// <param name="mode">The mode whose terminators end a line; the standard terminators CR and LF by default.</param>
	/// <returns>
	/// The zero-based index of the first terminator character, or <c>-1</c> when the text holds none.
	/// </returns>
	public static int IndexOfTerminator(ReadOnlySpan<char> text, LineTerminatorMode mode = LineTerminatorMode.Standard) =>
		mode == LineTerminatorMode.Unicode ? text.IndexOfAny(s_unicodeTerminators) : text.IndexOfAny('\r', '\n');

	/// <summary>Determines whether the character ends a line in a mode.</summary>
	/// <param name="character">The character to inspect.</param>
	/// <param name="mode">The mode whose terminators end a line; the standard terminators CR and LF by default.</param>
	/// <returns><see langword="true"/> when the character is a terminator of the mode.</returns>
	public static bool IsTerminator(char character, LineTerminatorMode mode = LineTerminatorMode.Standard) =>
		character is '\r' or '\n' || (mode == LineTerminatorMode.Unicode && character is '\u0085' or '\u2028' or '\u2029');

	/// <summary>
	/// Returns the length of the line terminator of a mode that starts at an index: 2 for CRLF,
	/// 1 for another terminator character, and 0 when none starts there.
	/// </summary>
	/// <param name="text">The text to inspect.</param>
	/// <param name="index">The zero-based index to inspect.</param>
	/// <param name="mode">The mode whose terminators end a line; the standard terminators CR and LF by default.</param>
	/// <returns>The terminator length in UTF-16 code units.</returns>
	public static int GetTerminatorLength(ReadOnlySpan<char> text, int index, LineTerminatorMode mode = LineTerminatorMode.Standard)
	{
		if ((uint)index >= (uint)text.Length || !IsTerminator(text[index], mode))
			return 0;

		return index + 1 < text.Length && IsCrLfPair(text[index], text[index + 1]) ? 2 : 1;
	}

	/// <summary>Determines whether the text contains a line terminator.</summary>
	/// <param name="text">The text to inspect.</param>
	/// <returns><see langword="true"/> when the text contains CR or LF.</returns>
	public static bool ContainsTerminator(ReadOnlySpan<char> text) => text.IndexOfAny('\r', '\n') >= 0;
}
