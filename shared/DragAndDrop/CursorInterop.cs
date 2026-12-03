using System.Runtime.InteropServices;

#if AVALONIA
namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif

/// <summary>
/// Reads the position of the cursor on the screen, which no toolkit reports while the operating system runs a drag.
/// </summary>
internal static class CursorInterop
{
	/// <summary>
	/// Returns the cursor position on the screen, in the unit that the windows of the toolkit are placed in.
	/// </summary>
	/// <param name="x">The horizontal position when the call returns <see langword="true"/>.</param>
	/// <param name="y">The vertical position when the call returns <see langword="true"/>.</param>
	/// <returns>
	/// <see langword="true"/> on Windows, and in the Avalonia
	/// package on macOS and under X11; otherwise, <see langword="false"/>, because no other system tells an application
	/// where the pointer is outside its own windows.
	/// </returns>
	/// <remarks>
	/// The unit is the physical pixel on Windows and under X11, and the point on macOS, where Avalonia places a window
	/// in points.
	/// </remarks>
	internal static bool TryGetPosition(out double x, out double y)
	{
		x = 0.0;
		y = 0.0;

#if AVALONIA
		if (OperatingSystem.IsMacOS())
			return MacOSCursorInterop.TryGetPosition(out x, out y);

		if (OperatingSystem.IsLinux())
			return X11CursorInterop.TryGetPosition(out x, out y);
#endif // AVALONIA

		if (!OperatingSystem.IsWindows() || !GetCursorPos(out NativePoint point))
			return false;

		x = point.X;
		y = point.Y;

		return true;
	}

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
