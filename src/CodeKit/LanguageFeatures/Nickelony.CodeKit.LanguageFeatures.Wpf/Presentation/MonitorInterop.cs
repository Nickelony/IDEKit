using System.Runtime.InteropServices;
using System.Windows;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf;

/// <summary>Reads the work area of the monitor that holds a point on the screen.</summary>
/// <remarks>
/// A popup that must stay clear of the taskbar needs the work area, and the toolkit's own placement
/// keeps a popup inside the whole monitor. The coordinates are device pixels of the virtual screen, so they follow
/// each monitor's scaling.
/// </remarks>
internal static class MonitorInterop
{
	private const uint MonitorDefaultToNearest = 2;

	// The native monitor information is passed as integers: its size, the rectangle of the monitor, the rectangle of the work area and its flags,
	// where a rectangle is its left, top, right and bottom.
	private const int InfoLength = 10;
	private const int InfoWorkAreaIndex = 5;

	// The area that stands for a screen with no known limit, so a placement against it never flips or shifts.
	private static readonly Rect s_unbounded = new(x: -1.0e7, y: -1.0e7, width: 2.0e7, height: 2.0e7);

	/// <summary>
	/// Returns the work area of the monitor that holds <paramref name="screenPoint"/>, or the nearest monitor
	/// when none holds it.
	/// </summary>
	/// <param name="screenPoint">A point in device pixels of the virtual screen.</param>
	/// <returns>The work area in device pixels, or an area without limit when the system reports no monitor.</returns>
	internal static Rect GetWorkingArea(Point screenPoint)
	{
		int x = (int)Math.Round(screenPoint.X);
		int y = (int)Math.Round(screenPoint.Y);

		IntPtr monitor = MonitorFromRect([x, y, x + 1, y + 1], MonitorDefaultToNearest);
		int[] info = new int[InfoLength];

		info[0] = InfoLength * sizeof(int);

		if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, info))
			return s_unbounded;

		int left = info[InfoWorkAreaIndex];
		int top = info[InfoWorkAreaIndex + 1];

		return new Rect(x: left, y: top, width: info[InfoWorkAreaIndex + 2] - left, height: info[InfoWorkAreaIndex + 3] - top);
	}

	[DllImport("user32.dll")]
	private static extern IntPtr MonitorFromRect([In] int[] rectangle, uint flags);

	[DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetMonitorInfo(IntPtr monitor, [In, Out] int[] info);
}
