using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers the click on the quick-fix link of a hover with the real mouse, which presses the link, captures the mouse for it
/// and moves the keyboard focus the way a user's click does.
/// </summary>
/// <remarks>
/// The tests move the cursor of the desktop and press its left button, so they run on a desktop that nothing else uses, and a
/// session where the popup does not receive the cursor reports them inconclusive.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
[DoNotParallelize]
public sealed class HoverQuickFixMouseTests
{
	[TestMethod]
	public void MouseClickOnTheLink_OpensTheCodeActionMenuAndKeepsItOpen()
	{
		using var host = new HoverQuickFixTestHost();

		host.ShowRow();

		(TextBlock row, Hyperlink link, Point center) = FindLink(host);

		using (TestMouse.MoveOver(row, center, () => link.IsMouseOver))
		{
			bool isPressed = false;

			try
			{
				TestMouse.PressLeft();
				isPressed = true;

				// The press either reaches the link, which keeps the popup, or closes the popup, which a failure reports.
				DispatcherTestHelpers.PumpUntil(() => !host.Hover.IsOpen || link.IsMouseCaptured);
				DispatcherTestHelpers.PumpUntilIdle();

				Assert.IsTrue(host.Hover.IsOpen, "The press on the link closed the popup before the button was released.");

				TestMouse.ReleaseLeft();
				isPressed = false;

				DispatcherTestHelpers.PumpUntil(() => host.Menus.Count == 1);
			}
			finally
			{
				if (isPressed)
					TestMouse.ReleaseLeft();
			}

			DispatcherTestHelpers.PumpUntilIdle();

			ContextMenu menu = host.Menus.Single();

			Assert.IsFalse(host.Hover.IsOpen);
			Assert.IsTrue(menu.IsOpen);
			Assert.AreSequenceEqual(["Trim it", "Remove the line"], host.TitlesOf(menu));
		}
	}

	private static (TextBlock Row, Hyperlink Link, Point Center) FindLink(HoverQuickFixTestHost host)
	{
		var panel = (StackPanel)host.Content!;
		var row = (TextBlock)panel.Children[1];
		var link = (Hyperlink)row.Inlines.First();

		Rect start = link.ContentStart.GetCharacterRect(LogicalDirection.Forward);
		Rect end = link.ContentEnd.GetCharacterRect(LogicalDirection.Backward);

		return (row, link, new Point((start.X + end.X) / 2.0, start.Y + (start.Height / 2.0)));
	}
}
