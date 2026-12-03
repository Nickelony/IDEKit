using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// Covers the grip of the find bar with real pointer input: the thumb reports the distance of the pointer from itself, which moves with the bar,
/// so a drag has to give the width that the pointer shows however many moves the layout lags behind.
/// </summary>
[STATestClass]
public sealed class FindBarGripPointerTests
{
	private static void Settle()
	{
		for (int round = 0; round < 6; round++)
			TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
	}

	[TestMethod]
	public void Drag_OfTheGripWithThePointer_FollowsThePointerToTheLeftAndBack()
	{
		TextEditor editor = TestHost.CreateEditor("foo foo");
		var bar = new FindBar(editor);
		var layout = new Grid { Width = 800.0, Height = 300.0 };

		layout.Children.Add(editor);
		layout.Children.Add(bar);

		using HostWindow window = TestHost.ShowInHostWindow(layout);

		bar.Open(showReplace: false);
		Settle();

		Control grip = bar.GetVisualDescendants().OfType<Control>().Single(element => element.Name == FindBar.ResizeGripPartName);
		Point start = grip.TranslatePoint(new Point(grip.Bounds.Width / 2.0, grip.Bounds.Height / 2.0), window)!.Value;
		double minBarWidth = bar.MinBarWidth;
		int completed = 0;

		bar.ResizeCompleted += (_, _) => completed++;

		window.MouseDown(start, MouseButton.Left);

		// Several moves before the layout runs, as a fast pointer produces.
		window.MouseMove(new Point(start.X - 20.0, start.Y));
		window.MouseMove(new Point(start.X - 50.0, start.Y));
		window.MouseMove(new Point(start.X - 80.0, start.Y));
		Settle();

		Assert.AreEqual(minBarWidth + 80.0, bar.Bounds.Width, 0.5, "The bar is as much wider as the pointer went left.");

		window.MouseMove(new Point(start.X - 30.0, start.Y));
		Settle();

		window.MouseUp(new Point(start.X - 30.0, start.Y), MouseButton.Left);
		Settle();

		Assert.AreEqual(minBarWidth + 30.0, bar.Bounds.Width, 0.5, "A pointer that goes back narrows the bar.");
		Assert.AreEqual(1, completed);
	}
}
