using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

/// <summary>Lets the window of the drag preview be as small as its content on Windows.</summary>
/// <remarks>
/// Windows keeps a window that is not a pop-up window at least as large as the minimum tracking size of the system, which is 136 by 39
/// pixels at 100 percent, however small its content is.
/// </remarks>
internal static class PreviewWindowInterop
{
	private const string HandleDescriptor = "HWND";

	private const int StyleIndex = -16;
	private const int PopupStyle = unchecked((int)0x80000000);

	private const uint NoMove = 0x0002;
	private const uint NoZOrder = 0x0004;
	private const uint NoActivate = 0x0010;

	/// <summary>Makes a window that was shown a pop-up window, which has no minimum size, and sizes it to its content again.</summary>
	/// <param name="window">A window that was shown.</param>
	/// <remarks>
	/// Avalonia sets the style of the window when it shows it, so the style is set after the first show. The window then keeps it when it moves to a
	/// monitor with another scale. Where the window has no Win32 handle, nothing changes.
	/// </remarks>
	internal static void FitToContent(Window window)
	{
		if (!OperatingSystem.IsWindows() || window.TryGetPlatformHandle() is not { HandleDescriptor: HandleDescriptor } platform)
			return;

		IntPtr handle = platform.Handle;

		_ = SetWindowLong(handle, StyleIndex, GetWindowLong(handle, StyleIndex) | PopupStyle);
		_ = SetWindowPos(handle, insertAfter: IntPtr.Zero, x: 0, y: 0, cx: 1, cy: 1, flags: NoMove | NoZOrder | NoActivate);
	}

	[DllImport("user32.dll")]
	private static extern int GetWindowLong(IntPtr handle, int index);

	[DllImport("user32.dll")]
	private static extern int SetWindowLong(IntPtr handle, int index, int newLong);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
}
