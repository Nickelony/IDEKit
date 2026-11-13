using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Nickelony.Toolkit.DragDrop.Wpf.Tests;

[STATestClass]
public sealed class DragDropSeamTests
{
	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void MovePreview_OpensAWindowThatTakesNoFocusAndNoPointerEvent_AtTheFirstPositionAndFollowsFromThere()
	{
		object handle = DragDropSeam.CreatePreview(owner: new Border(), text: "2 items", background: Brushes.Black, foreground: Brushes.White);
		Window preview = (Window)handle;

		try
		{
			Assert.IsFalse(preview.IsVisible, "A preview with no position yet stays hidden instead of flashing at the corner of the screen.");

			DragDropSeam.MovePreview(handle, screenX: 300.0, screenY: 200.0);

			IntPtr native = new WindowInteropHelper(preview).Handle;

			Assert.IsTrue(preview.IsVisible);
			Assert.AreEqual((316, 216), ReadCorner(native), "The window stands beside the pointer in physical pixels, whatever the scale of the monitor.");
			Assert.AreEqual(1.0, preview.Opacity);

			int style = GetWindowLong(native, -20);

			Assert.AreEqual(0x08000000, style & 0x08000000, "The window is never activated.");
			Assert.AreEqual(0x00000020, style & 0x00000020, "The window lets a pointer event through to the window under it.");

			DragDropSeam.MovePreview(handle, screenX: 10.0, screenY: 20.0);

			Assert.AreEqual((26, 36), ReadCorner(native));
		}
		finally
		{
			DragDropSeam.ClosePreview(handle);
		}
	}

	[TestMethod]
	public void TrackPointer_FollowsNothing_BecauseTheCursorOfTheSystemIsRead()
	{
		IDisposable tracking = DragDropSeam.TrackPointer(new Border(), (_, _) => { });
		tracking.Dispose();
	}

	private static (int X, int Y) ReadCorner(IntPtr window)
	{
		Assert.IsTrue(GetWindowRect(window, out NativeRect rect));
		return (rect.Left, rect.Top);
	}

	[DllImport("user32.dll")]
	private static extern int GetWindowLong(IntPtr handle, int index);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetWindowRect(IntPtr handle, out NativeRect rect);

	[StructLayout(LayoutKind.Sequential)]
	private struct NativeRect
	{
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}
}
