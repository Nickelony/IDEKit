using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Text;

/// <summary>
/// Reads the line terminator at an offset of a text snapshot by the rules of <see cref="LineTerminatorOperations"/>.
/// </summary>
public static class LineTerminatorProbe
{
	/// <summary>
	/// Returns the length of the line terminator of a mode that starts at the supplied offset in a snapshot:
	/// 2 for CRLF, 1 for another terminator character, and 0 when no terminator starts there.
	/// </summary>
	/// <param name="snapshot">The snapshot to inspect.</param>
	/// <param name="offset">The zero-based offset to inspect.</param>
	/// <param name="mode">The mode whose terminators end a line; the standard terminators CR and LF by default.</param>
	/// <returns>The terminator length in UTF-16 code units.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	public static int GetTerminatorLength(ITextSnapshot snapshot, int offset, LineTerminatorMode mode = LineTerminatorMode.Standard)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		if ((uint)offset >= (uint)snapshot.TextLength || !LineTerminatorOperations.IsTerminator(snapshot.GetCharAt(offset), mode))
			return 0;

		return offset + 1 < snapshot.TextLength && LineTerminatorOperations.IsCrLfPair(snapshot.GetCharAt(offset), snapshot.GetCharAt(offset + 1))
			? 2
			: 1;
	}
}
