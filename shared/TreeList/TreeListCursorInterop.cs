using System.Runtime.InteropServices;

#if AVALONIATREELIST
namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif

/// <summary>Reads the position of the cursor on the screen, which no toolkit reports while the operating system runs a drag.</summary>
internal static class TreeListCursorInterop
{
	/// <summary>Gets the cursor position in physical pixels of the screen.</summary>
	/// <param name="x">The horizontal position when the call returns <see langword="true"/>.</param>
	/// <param name="y">The vertical position when the call returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> on Windows; otherwise, <see langword="false"/>.</returns>
	internal static bool TryGetPosition(out double x, out double y)
	{
		x = 0.0;
		y = 0.0;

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
