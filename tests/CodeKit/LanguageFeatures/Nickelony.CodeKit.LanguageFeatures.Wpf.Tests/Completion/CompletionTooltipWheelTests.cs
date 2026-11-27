using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPopupTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers the wheel over the tooltip of the completion popup: the platform makes the window of a tooltip transparent to the pointer, so a wheel turn over it goes
/// to the window below, and the documentation of the tooltip, which is taller than the tooltip, could not be scrolled.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class CompletionTooltipWheelTests
{
	[DllImport("user32.dll")]
	private static extern bool SetCursorPos(int x, int y);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetCursorPos(out Point32 point);

	[StructLayout(LayoutKind.Sequential)]
	private struct Point32
	{
		public int X;
		public int Y;
	}

	private Point32 _pointerBefore;

	// The tests place the real pointer over the tooltip, so the pointer goes back where it was: a menu that a later test opens would otherwise be under it.
	[TestInitialize]
	public void RememberThePointer() => _ = GetCursorPos(out _pointerBefore);

	[TestCleanup]
	public void RestoreThePointer() => _ = SetCursorPos(_pointerBefore.X, _pointerBefore.Y);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetWindowRect(IntPtr window, out Rect32 rect);

	[StructLayout(LayoutKind.Sequential)]
	private struct Rect32
	{
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}

	// A documentation that is much taller than its tooltip, in a tooltip that is open next to the list.
	private static (ShownPopup Shown, ScrollViewer Documentation) ShowWithATallDocumentation()
	{
		ShownPopup shown = Show();

		var documentation = new ScrollViewer
		{
			Height = 100,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Content = new Border { Width = 100, Height = 1000, Background = Brushes.Red },
		};

		shown.Popup.Tooltip.Content = documentation;
		shown.Popup.IsTooltipOpen = true;

		WpfTestHost.PumpDispatcher(shown.Editor.Dispatcher, DispatcherPriority.Background);

		return (shown, documentation);
	}

	private static void PlacePointerOver(UIElement tooltip, double dx = 0.0)
	{
		var source = (HwndSource)PresentationSource.FromVisual(tooltip)!;

		_ = GetWindowRect(source.Handle, out Rect32 bounds);
		_ = SetCursorPos(((bounds.Left + bounds.Right) / 2) + (int)dx, (bounds.Top + bounds.Bottom) / 2);
	}

	// The wheel turn of a user, which the window of the editor receives from the window below the tooltip.
	private static bool TurnTheWheel(ShownPopup shown, int delta)
	{
		var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent, Source = shown.Editor.TextArea };

		shown.Editor.TextArea.RaiseEvent(args);
		WpfTestHost.PumpDispatcher(shown.Editor.Dispatcher, DispatcherPriority.Background);

		return args.Handled;
	}

	[TestMethod]
	public void TheWheelOverTheTooltip_ScrollsItsDocumentation()
	{
		(ShownPopup shown, ScrollViewer documentation) = ShowWithATallDocumentation();

		using (shown)
		{
			PlacePointerOver(shown.Popup.Tooltip);

			Assert.IsTrue(TurnTheWheel(shown, -240), "The tooltip takes the wheel.");
			Assert.IsGreaterThan(0.0, documentation.VerticalOffset, "The documentation scrolls down.");

			double offset = documentation.VerticalOffset;

			Assert.IsTrue(TurnTheWheel(shown, 120));
			Assert.IsLessThan(offset, documentation.VerticalOffset, "The documentation scrolls back up.");
		}
	}

	[TestMethod]
	public void TheWheelOverTheTooltip_ScrollsADocumentationThatScrollsThroughItsTemplate()
	{
		ShownPopup shown = Show();

		var paragraphs = new FlowDocument();

		for (int i = 0; i < 100; i++)
			paragraphs.Blocks.Add(new Paragraph(new Run("Line " + i)));

		var documentation = new FlowDocumentScrollViewer { Width = 200, Height = 100, Document = paragraphs };

		using (shown)
		{
			shown.Popup.Tooltip.Content = documentation;
			shown.Popup.IsTooltipOpen = true;
			WpfTestHost.PumpDispatcher(shown.Editor.Dispatcher, DispatcherPriority.Background);

			// The viewer scrolls through the scroll viewer of its template, which a wheel raised on the viewer does not reach.
			var inner = (ScrollViewer)documentation.Template.FindName("PART_ContentHost", documentation);

			PlacePointerOver(shown.Popup.Tooltip);

			Assert.IsTrue(TurnTheWheel(shown, -240));
			Assert.IsGreaterThan(0.0, inner.VerticalOffset, "The documentation scrolls down.");
		}
	}

	[TestMethod]
	public void TheWheelAwayFromTheTooltip_LeavesItsDocumentationAlone()
	{
		(ShownPopup shown, ScrollViewer documentation) = ShowWithATallDocumentation();

		using (shown)
		{
			// Far to the left of the tooltip, over the editor, where the wheel scrolls the list instead.
			PlacePointerOver(shown.Popup.Tooltip, dx: -4000.0);

			TurnTheWheel(shown, -240);

			Assert.AreEqual(0.0, documentation.VerticalOffset);
		}
	}

	[TestMethod]
	public void TheWheelOverATooltipThatIsClosed_IsNotTaken()
	{
		(ShownPopup shown, _) = ShowWithATallDocumentation();

		using (shown)
		{
			PlacePointerOver(shown.Popup.Tooltip);

			shown.Popup.IsTooltipOpen = false;
			WpfTestHost.PumpDispatcher(shown.Editor.Dispatcher, DispatcherPriority.Background);

			Assert.IsFalse(TurnTheWheel(shown, -240), "Nothing is under the pointer that takes the wheel.");
		}
	}
}
