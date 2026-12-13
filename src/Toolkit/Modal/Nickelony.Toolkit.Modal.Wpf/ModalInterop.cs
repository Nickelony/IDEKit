using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Nickelony.Toolkit.Modal.Wpf;

/// <summary>Hides the title bar icon of a modal window and checks a window handle, through the Win32 calls WPF does not wrap.</summary>
internal static class ModalInterop
{
	private const int ExtendedStyleIndex = -20;
	private const int DialogModalFrameStyle = 0x0001;

	private const uint SetWindowPositionFrameChanged = 0x0020;
	private const uint SetWindowPositionNoActivate = 0x0010;
	private const uint SetWindowPositionNoMove = 0x0002;
	private const uint SetWindowPositionNoSize = 0x0001;
	private const uint SetWindowPositionNoZOrder = 0x0004;

	/// <summary>Returns whether the handle names an existing window.</summary>
	internal static bool IsWindow(nint handle) => IsWindowNative(handle);

	/// <summary>Hides the icon in the title bar of the window, which the dialog frame style leaves out.</summary>
	internal static void HideTitleBarIcon(Window window)
	{
		IntPtr handle = new WindowInteropHelper(window).Handle;
		int style = GetWindowLong(handle, ExtendedStyleIndex);

		_ = SetWindowLong(handle, ExtendedStyleIndex, style | DialogModalFrameStyle);

		_ = SetWindowPos(
			window: handle,
			insertAfter: IntPtr.Zero,
			x: 0,
			y: 0,
			width: 0,
			height: 0,
			flags: SetWindowPositionNoMove
				| SetWindowPositionNoSize
				| SetWindowPositionNoZOrder
				| SetWindowPositionNoActivate
				| SetWindowPositionFrameChanged
		);
	}

	[DllImport("user32.dll", EntryPoint = "IsWindow")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindowNative(IntPtr window);

	[DllImport("user32.dll")]
	private static extern int GetWindowLong(IntPtr window, int index);

	[DllImport("user32.dll")]
	private static extern int SetWindowLong(IntPtr window, int index, int value);

	[DllImport("user32.dll")]
	private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
