using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;
using Nickelony.CodeKit.LanguageFeatures.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>
/// Covers that the hover never takes the keyboard focus, so a focusable element that a host builds into its content,
/// such as a button, keeps the popup open while it is pressed.
/// </summary>
[STATestClass]
public sealed class HoverContentFocusTests
{
	[TestMethod]
	public void PressingAFocusableControlOfTheContent_KeepsThePopupOpenAndTheClickRuns()
	{
		using var host = new PopupTestHost("first line");

		int clicks = 0;

		var button = new Button { Content = "docs", Focusable = true };

		button.Click += (_, _) => clicks++;

		using var presenter = new HoverPresenter(host.Editor.TextArea, (_, _) => button);

		Assert.IsTrue(host.Editor.TextArea.Focus());

		presenter.Show(new HoverInformation("hover"), null, 0);

		Assert.IsTrue(presenter.IsOpen);

		// The popup lays out on the render tick of the headless platform, and the hit test of the press needs that layout.
		Dispatcher.UIThread.RunJobs();
		AvaloniaHeadlessPlatform.ForceRenderTimerTick();
		Dispatcher.UIThread.RunJobs();

		TopLevel topLevel = TopLevel.GetTopLevel(button)!;
		Point center = button.TranslatePoint(new Point(button.Bounds.Width / 2.0, button.Bounds.Height / 2.0), topLevel)!.Value;

		topLevel.MouseDown(center, MouseButton.Left);

		Assert.IsTrue(presenter.IsOpen, "The press moved the keyboard focus into the popup, which closed it before the release.");
		Assert.IsTrue(host.Editor.TextArea.IsKeyboardFocusWithin);

		topLevel.MouseUp(center, MouseButton.Left);

		Assert.AreEqual(1, clicks);
	}
}
