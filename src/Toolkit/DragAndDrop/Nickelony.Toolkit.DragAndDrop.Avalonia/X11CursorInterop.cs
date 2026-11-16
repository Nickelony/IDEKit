using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

/// <summary>
/// Reads the position of the pointer under X11 with <c>XQueryPointer</c>, which answers for the whole screen
/// during a drag of the system.
/// </summary>
/// <remarks>
/// <para>
/// The position is in pixels from the top left corner of the root window, the unit and the origin in which Avalonia
/// places a window under X11. The query goes over a connection of its own to the display that <c>DISPLAY</c> names,
/// opened on first use and kept for the life of the process. A system with no X server, as a session
/// of native Wayland has, gives no connection, and the caller falls back to what the window saw.
/// </para>
/// <para>
/// Under XWayland the server knows the pointer only while it is over a window of X11, so the position stays
/// where the pointer left them. The presenter calls this type from the UI thread alone.
/// </para>
/// </remarks>
internal static class X11CursorInterop
{
	private const string LibX11 = "libX11.so.6";

	private static readonly Lazy<IntPtr> s_display = new(OpenDisplay);

	/// <summary>Reads the position of the pointer from the X server.</summary>
	/// <param name="x">The horizontal position when the call returns <see langword="true"/>.</param>
	/// <param name="y">The vertical position when the call returns <see langword="true"/>.</param>
	/// <returns>
	/// <see langword="false"/> when no X server answers, so the caller falls back to what the window saw.
	/// </returns>
	internal static bool TryGetPosition(out double x, out double y)
	{
		x = 0.0;
		y = 0.0;

		IntPtr display = s_display.Value;

		if (display == IntPtr.Zero)
			return false;

		// The query returns false when the pointer is on another screen of the display than the root window it names.
		int isOnTheScreen = XQueryPointer(
			display,
			window: XDefaultRootWindow(display),
			rootReturn: out _,
			childReturn: out _,
			out int rootX,
			out int rootY,
			windowX: out _,
			windowY: out _,
			maskReturn: out _
		);

		if (isOnTheScreen == 0)
			return false;

		x = rootX;
		y = rootY;

		return true;
	}

	// The first call decides, so a system with no X server or no library gives up once and not on every tick of the timer that follows the pointer.
	private static IntPtr OpenDisplay()
	{
		try
		{
			return XOpenDisplay(IntPtr.Zero);
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return IntPtr.Zero;
		}
	}

	[DllImport(LibX11)]
	private static extern IntPtr XOpenDisplay(IntPtr displayName);

	[DllImport(LibX11)]
	private static extern IntPtr XDefaultRootWindow(IntPtr display);

	[DllImport(LibX11)]
	private static extern int XQueryPointer(
		IntPtr display,
		IntPtr window,
		out IntPtr rootReturn,
		out IntPtr childReturn,
		out int rootX,
		out int rootY,
		out int windowX,
		out int windowY,
		out uint maskReturn
	);
}
