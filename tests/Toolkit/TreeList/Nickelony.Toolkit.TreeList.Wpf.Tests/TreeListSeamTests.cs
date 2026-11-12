using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

[STATestClass]
public sealed class TreeListSeamTests
{
	private static void Raise(TextBox box, RoutedEvent routedEvent, string compositionText)
	{
		FakeComposition composition = new(box, compositionText);
		box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, composition) { RoutedEvent = routedEvent });
	}

	[TestMethod]
	public void ACompositionOfAnInputMethodEditor_IsReportedFromItsFirstTextToTheFinishedText()
	{
		TextBox box = TreeListSeam.CreateEditBox();
		List<bool> states = [];

		TreeListSeam.AttachEditBox(box, changed: _ => { }, key: _ => true, lostFocus: () => { }, compositionChanged: states.Add);

		Raise(box, TextCompositionManager.PreviewTextInputStartEvent, "n");
		Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent, "ni");

		CollectionAssert.AreEqual(new[] { true, true }, states);

		Raise(box, TextCompositionManager.TextInputEvent, string.Empty);

		CollectionAssert.AreEqual(new[] { true, true, false }, states);
	}

	[TestMethod]
	public void ACompositionThatTheUserEmptiesWithoutFinishing_EndsWithoutAFinishedText()
	{
		TextBox box = TreeListSeam.CreateEditBox();
		List<bool> states = [];

		TreeListSeam.AttachEditBox(box, changed: _ => { }, key: _ => true, lostFocus: () => { }, compositionChanged: states.Add);

		Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent, "ni");
		Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent, string.Empty);

		CollectionAssert.AreEqual(new[] { true, false }, states);
	}

	[TestMethod]
	public void TheFinishedText_EndsTheCompositionEvenWhenTheBoxMarkedTheEventHandled()
	{
		TextBox box = TreeListSeam.CreateEditBox();
		List<bool> states = [];

		box.AddHandler(TextCompositionManager.TextInputEvent, new TextCompositionEventHandler((_, e) => e.Handled = true));
		TreeListSeam.AttachEditBox(box, changed: _ => { }, key: _ => true, lostFocus: () => { }, compositionChanged: states.Add);

		Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent, "ni");
		Raise(box, TextCompositionManager.TextInputEvent, string.Empty);

		CollectionAssert.AreEqual(new[] { true, false }, states);
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void MovePreview_OpensAWindowThatTakesNoFocusAndNoPointerEvent_AtTheFirstPositionAndFollowsFromThere()
	{
		object handle = TreeListSeam.CreatePreview(owner: new Border(), text: "2 items", background: Brushes.Black, foreground: Brushes.White);
		Window preview = (Window)handle;

		try
		{
			Assert.IsFalse(preview.IsVisible, "A preview with no position yet stays hidden instead of flashing at the corner of the screen.");

			TreeListSeam.MovePreview(handle, screenX: 300.0, screenY: 200.0);

			IntPtr native = new WindowInteropHelper(preview).Handle;

			Assert.IsTrue(preview.IsVisible);
			Assert.AreEqual((316, 216), ReadCorner(native), "The window stands beside the pointer in physical pixels, whatever the scale of the monitor.");
			Assert.AreEqual(1.0, preview.Opacity);

			int style = GetWindowLong(native, -20);

			Assert.AreEqual(0x08000000, style & 0x08000000, "The window is never activated.");
			Assert.AreEqual(0x00000020, style & 0x00000020, "The window lets a pointer event through to the window under it.");

			TreeListSeam.MovePreview(handle, screenX: 10.0, screenY: 20.0);

			Assert.AreEqual((26, 36), ReadCorner(native));
		}
		finally
		{
			TreeListSeam.ClosePreview(handle);
		}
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

	private sealed class FakeComposition : TextComposition
	{
		public FakeComposition(UIElement source, string compositionText)
			: base(InputManager.Current, source, string.Empty)
		{
			CompositionText = compositionText;
		}
	}
}
