using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>Moves the cursor of the system, which WPF has no call for.</summary>
internal static class CursorPositionInterop
{
	/// <summary>Puts the cursor at a position of the screen.</summary>
	/// <param name="screenX">The horizontal position, in physical pixels of the virtual screen.</param>
	/// <param name="screenY">The vertical position, in physical pixels of the virtual screen.</param>
	/// <returns><see langword="true"/> when the system moved the cursor.</returns>
	internal static bool TrySetPosition(int screenX, int screenY) => SetCursorPos(screenX, screenY);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetCursorPos(int x, int y);
}
