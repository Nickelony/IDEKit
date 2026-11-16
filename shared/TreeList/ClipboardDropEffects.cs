#if AVALONIA
namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif

/// <summary>
/// Reads and writes the preferred drop effect that Windows file managers put beside the files on the clipboard,
/// which tells a cut from a copy.
/// </summary>
/// <remarks>
/// The value is a 32-bit set of drop effects. A file manager writes copy and link for a copy and move for a cut,
/// and a paste moves the files only when the value asks for a move and not for a copy.
/// </remarks>
internal static class ClipboardDropEffects
{
	private const int CopyEffect = 1;
	private const int MoveEffect = 2;
	private const int LinkEffect = 4;

	/// <summary>Returns the value to put on the clipboard: a move for a cut, and copy and link otherwise.</summary>
	/// <param name="isCut">Whether the files were cut.</param>
	internal static byte[] ToBytes(bool isCut) => BitConverter.GetBytes(isCut ? MoveEffect : CopyEffect | LinkEffect);

	/// <summary>Tells whether the value on the clipboard asks for a move.</summary>
	/// <param name="bytes">
	/// The bytes of the value on the clipboard, of which the first four hold the drop effects.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the value asks for a move and allows no copy; otherwise, <see langword="false"/>,
	/// which includes a value that is too short.
	/// </returns>
	internal static bool IsCut(ReadOnlySpan<byte> bytes)
	{
		if (bytes.Length < sizeof(int))
			return false;

		int effects = BitConverter.ToInt32(bytes);
		return (effects & MoveEffect) != 0 && (effects & CopyEffect) == 0;
	}
}
