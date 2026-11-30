using System.Runtime.InteropServices;
using System.Windows;

namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>Moves the cursor of the system, which WPF has no call for.</summary>
internal static class CursorPositionInterop
{
	/// <summary>Puts the cursor at a position of the screen and reads it back.</summary>
	/// <param name="screenX">The horizontal position, in physical pixels of the virtual screen.</param>
	/// <param name="screenY">The vertical position, in physical pixels of the virtual screen.</param>
	/// <returns>
	/// Where the cursor stands afterwards, in the same pixels, or <see langword="null"/> when the system refused. The system answers
	/// success for a position that lies off every monitor and moves the cursor to the nearest point instead, so the answer alone
	/// proves nothing.
	/// </returns>
	internal static Point? SetPosition(int screenX, int screenY)
	{
		if (!SetCursorPos(screenX, screenY) || !GetCursorPos(out NativePoint landed))
			return null;

		return new Point(landed.X, landed.Y);
	}

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetCursorPos(int x, int y);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetCursorPos(out NativePoint point);

	[StructLayout(LayoutKind.Sequential)]
	private struct NativePoint
	{
		internal int X;
		internal int Y;
	}
}
