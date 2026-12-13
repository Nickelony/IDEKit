using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.Windowing.Wpf;

/// <summary>
/// Reads and sets the bounds of a window and lists the monitors through the Win32 calls that report pixels
/// of the virtual desktop.
/// </summary>
internal static class WindowsInterop
{
	private const int ExtendedFrameBounds = 9;
	private const nint PerMonitorAwareV2 = -4;
	private const uint MonitorInfoPrimary = 1;
	private const uint NoSize = 0x0001;
	private const uint NoZOrder = 0x0004;
	private const uint NoActivate = 0x0010;

	private const uint MonitorDefaultToNearest = 2;

	private delegate bool MonitorEnumProc(nint monitor, nint context, ref NativeBounds area, nint data);

	internal static WindowBounds GetWindowBounds(nint window)
	{
		if (!GetWindowRect(window, out NativeBounds rect))
			throw new InvalidOperationException("Windows did not report the bounds of the window.");

		return new WindowBounds(X: rect._left, Y: rect._top, Width: rect._right - rect._left, Height: rect._bottom - rect._top);
	}

	// Reports the frame that the user sees of a window that is visible and not minimized, which is what a dialog centers over; a maximized
	// window reports the part of its screen that it fills.
	internal static WindowBounds? GetVisibleWindowBounds(nint window)
	{
		if (window == 0 || !IsWindowVisible(window) || IsIconic(window) || !GetWindowRect(window, out NativeBounds rect))
			return null;

		return ToVisibleFrame(window, rect);
	}

	// Reports the frame that the user sees of a window, which leaves out the invisible resize borders that the rectangle of a window with the
	// system frame counts on its left, right and bottom edges, and on all four edges when it is maximized.
	internal static WindowBounds GetVisibleFrame(nint window)
	{
		if (!GetWindowRect(window, out NativeBounds rect))
			throw new InvalidOperationException("Windows did not report the bounds of the window.");

		return ToVisibleFrame(window, rect);
	}

	// The compositor reports the frame in physical pixels and the rectangle in those of the awareness of the process, which differ in a process
	// that is not per-monitor aware. A frame that does not lie inside the rectangle is in other pixels than the rectangle, so the rectangle
	// stands in for it, as it does for a window that the compositor does not know.
	private static WindowBounds ToVisibleFrame(nint window, NativeBounds rect)
	{
		NativeBounds visible =
			DwmGetWindowAttribute(window, ExtendedFrameBounds, out NativeBounds frame, Marshal.SizeOf<NativeBounds>()) == 0
			&& frame._right > frame._left
			&& frame._bottom > frame._top
			&& frame._left >= rect._left
			&& frame._top >= rect._top
			&& frame._right <= rect._right
			&& frame._bottom <= rect._bottom
				? frame
				: rect;

		return new WindowBounds(X: visible._left, Y: visible._top, Width: visible._right - visible._left, Height: visible._bottom - visible._top);
	}

	internal static bool IsVisible(nint window) => window != 0 && IsWindowVisible(window);

	internal static WindowBounds? GetCursorScreenWorkingArea() =>
		GetCursorPos(out NativePoint cursor) ? GetWorkingArea(MonitorFromPoint(cursor, MonitorDefaultToNearest)) : null;

	// The monitor that holds most of the window, or the nearest one for a window that is minimized or lies on none.
	internal static WindowBounds? GetWindowScreenWorkingArea(nint window) =>
		window == 0 ? null : GetWorkingArea(MonitorFromWindow(window, MonitorDefaultToNearest));

	// The window system reads and writes the pixels of the awareness of the calling thread, and the compositor always reports physical pixels. A
	// thread that is per-monitor aware for the span of one centering sees the pixels of the virtual desktop for every window, whatever the
	// awareness of the process, so the rectangle, the frame, the monitors and the move agree.
	internal static PhysicalPixelsScope EnterPhysicalPixels() => EnterPhysicalPixels(SetThreadDpiAwarenessContext);

	// Windows before 10 version 1607 has no such call, and the work then runs in the pixels of the process, as it did before the scope.
	internal static PhysicalPixelsScope EnterPhysicalPixels(Func<nint, nint> setAwareness)
	{
		try
		{
			return new PhysicalPixelsScope(setAwareness(PerMonitorAwareV2), setAwareness);
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return default;
		}
	}

	private static WindowBounds? GetWorkingArea(nint monitor)
	{
		var info = new MonitorInfo { _size = (uint)Marshal.SizeOf<MonitorInfo>() };

		if (monitor == 0 || !GetMonitorInfo(monitor, ref info))
			return null;

		NativeBounds work = info._work;

		return new WindowBounds(X: work._left, Y: work._top, Width: work._right - work._left, Height: work._bottom - work._top);
	}

	// A move that keeps the size passes no size, so a window that lands on a monitor of another scale is scaled by Windows for it, as a
	// window that the user drags there is, and a process that is not per-monitor aware keeps the logical size of the window.
	internal static void SetWindowBounds(nint window, WindowBounds bounds, bool keepsSize = false)
	{
		uint flags = keepsSize ? NoZOrder | NoActivate | NoSize : NoZOrder | NoActivate;

		if (!SetWindowPos(window, insertAfter: 0, x: bounds.X, y: bounds.Y, width: bounds.Width, height: bounds.Height, flags))
			throw new InvalidOperationException("Windows did not move the window.");
	}

	internal static IReadOnlyList<ScreenDescriptor> GetScreens()
	{
		List<ScreenDescriptor> screens = [];

		bool enumerated = EnumDisplayMonitors(
			context: 0,
			clip: 0,

			callback: (nint monitor, nint context, ref NativeBounds area, nint data) =>
			{
				var info = new MonitorInfo { _size = (uint)Marshal.SizeOf<MonitorInfo>() };

				if (GetMonitorInfo(monitor, ref info))
				{
					NativeBounds work = info._work;

					screens.Add(
						new ScreenDescriptor(
							new WindowBounds(X: work._left, Y: work._top, Width: work._right - work._left, Height: work._bottom - work._top),
							(info._flags & MonitorInfoPrimary) != 0
						)
					);
				}

				return true;
			},

			data: 0
		);

		return enumerated && screens.Count > 0 ? screens : throw new InvalidOperationException("Windows did not list the monitors.");
	}

	/// <summary>Puts the thread back to the awareness it had before <see cref="EnterPhysicalPixels()"/>.</summary>
	internal readonly struct PhysicalPixelsScope(nint previous, Func<nint, nint>? setAwareness) : IDisposable
	{
		/// <inheritdoc/>
		public void Dispose()
		{
			if (previous != 0)
				_ = setAwareness?.Invoke(previous);
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct NativeBounds
	{
		internal int _left;
		internal int _top;
		internal int _right;
		internal int _bottom;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct NativePoint
	{
		internal int _x;
		internal int _y;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct MonitorInfo
	{
		internal uint _size;

		internal NativeBounds _monitor;
		internal NativeBounds _work;

		internal uint _flags;
	}

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetWindowRect(nint window, out NativeBounds rect);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool EnumDisplayMonitors(nint context, nint clip, MonitorEnumProc callback, nint data);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsIconic(nint window);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindowVisible(nint window);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetCursorPos(out NativePoint point);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromPoint(NativePoint point, uint flags);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint window, uint flags);

	[DllImport("user32.dll")]
	private static extern nint SetThreadDpiAwarenessContext(nint context);

	[DllImport("dwmapi.dll")]
	private static extern int DwmGetWindowAttribute(nint window, int attribute, out NativeBounds value, int size);
}
