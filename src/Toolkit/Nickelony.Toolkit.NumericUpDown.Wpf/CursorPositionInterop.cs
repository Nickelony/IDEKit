using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>Moves the cursor of the system, which WPF has no call for.</summary>
internal static class CursorPositionInterop
{
	/// <summary>Puts the cursor at a position of the screen and reads it back.</summary>
	/// <param name="screenX">The horizontal position, in physical pixels of the virtual screen.</param>
	/// <param name="screenY">The vertical position, in physical pixels of the virtual screen.</param>
	/// <returns>
	/// <see langword="true"/> when the cursor stands within a pixel of the position afterwards. The system answers success for a
	/// position that lies off every monitor and moves the cursor to the nearest point instead, so the answer alone proves nothing.
	/// </returns>
	internal static bool TrySetPosition(int screenX, int screenY)
	{
		if (!SetCursorPos(screenX, screenY) || !GetCursorPos(out NativePoint landed))
			return false;

		return LandedNear(screenX, screenY, landed.X, landed.Y);
	}

	/// <summary>Whether the cursor landed within a pixel of the position it was sent to.</summary>
	internal static bool LandedNear(int targetX, int targetY, int landedX, int landedY) =>
		Math.Abs(landedX - targetX) <= 1 && Math.Abs(landedY - targetY) <= 1;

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
