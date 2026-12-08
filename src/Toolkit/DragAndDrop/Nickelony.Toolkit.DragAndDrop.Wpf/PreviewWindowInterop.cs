using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

/// <summary>
/// Places the window of the drag preview in physical pixels, and keeps it from taking the focus or a pointer event.
/// </summary>
/// <remarks>
/// A WPF <c>Popup</c> converts its offsets with the DPI of the monitor it opened on, so it lands in the wrong
/// place on a monitor with another scale. A window that <c>SetWindowPos</c> places goes where the cursor position
/// of the same process says, whatever scale each monitor has.
/// </remarks>
internal static class PreviewWindowInterop
{
	private const int ExtendedStyleIndex = -20;
	private const int NoActivateStyle = 0x08000000;
	private const int ToolWindowStyle = 0x00000080;
	private const int TransparentStyle = 0x00000020;

	private const uint NoSize = 0x0001;
	private const uint NoMove = 0x0002;
	private const uint NoZOrder = 0x0004;
	private const uint NoActivate = 0x0010;

	private static readonly IntPtr s_topmost = new(-1);

	/// <summary>
	/// Makes a window click-through, keeps it out of the activation order, and leaves it out of the Alt+Tab list.
	/// </summary>
	/// <param name="handle">The handle of the window.</param>
	internal static void MakeClickThrough(IntPtr handle)
	{
		int style = GetWindowLong(handle, ExtendedStyleIndex);
		_ = SetWindowLong(handle, ExtendedStyleIndex, style | NoActivateStyle | ToolWindowStyle | TransparentStyle);
	}

	/// <summary>Resizes a window that is not shown yet, so that WPF reads its minimum tracking size again.</summary>
	/// <param name="handle">The handle of the window, after its styles are final.</param>
	/// <remarks>
	/// WPF floors the size of a window that sizes to its content at the minimum tracking size that it reads while the
	/// handle is created. That is the minimum of the system (136 by 39 pixels at 100 percent) for a window with no
	/// position or in a Per-Monitor-V2 thread. A resize after the styles are final makes it read the real minimum, which
	/// is a few pixels.
	/// </remarks>
	internal static void RereadMinimumSize(IntPtr handle) =>
		_ = SetWindowPos(handle, insertAfter: IntPtr.Zero, x: 0, y: 0, cx: 1, cy: 1, flags: NoMove | NoZOrder | NoActivate);

	/// <summary>Moves a window to a position on the screen, above the other windows, without activating it.</summary>
	/// <param name="handle">The handle of the window.</param>
	/// <param name="x">The horizontal position of its top left corner, in the physical pixels of the screen.</param>
	/// <param name="y">The vertical position of its top left corner, in the physical pixels of the screen.</param>
	internal static void MoveTo(IntPtr handle, int x, int y) =>
		_ = SetWindowPos(handle, insertAfter: s_topmost, x, y, cx: 0, cy: 0, flags: NoSize | NoActivate);

	[DllImport("user32.dll")]
	private static extern int GetWindowLong(IntPtr handle, int index);

	[DllImport("user32.dll")]
	private static extern int SetWindowLong(IntPtr handle, int index, int newLong);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
}
