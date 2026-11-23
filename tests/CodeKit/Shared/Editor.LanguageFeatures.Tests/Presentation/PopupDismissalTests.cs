#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SignatureHelp;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the events of the editor that close the hover and the signature help popups, one test for each event:
/// a press of a pointer button, a move of the caret, a scroll, and the rules both popups share.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class PopupDismissalTests
{
	private static readonly string s_longText = string.Join('\n', Enumerable.Range(0, 200).Select(line => $"line {line}"));

	private static readonly SignatureHelpInformation s_answer = new([new SignatureInformation("first(line)")]);

	// The text view raises ScrollOffsetChanged when its offset changes, which a hidden editor allows through the engine's scroll interface.
	private static void ScrollTextView(TextEditor editor, double offset)
	{
#if AVALONIA
		((IScrollable)editor.TextArea.TextView).Offset = new Vector(0.0, offset);
#else
		// A text view outside a scroll viewer keeps its vertical offset at zero until it is allowed to scroll.
		var scrollInfo = (IScrollInfo)editor.TextArea.TextView;

		scrollInfo.CanVerticallyScroll = true;
		scrollInfo.SetVerticalOffset(offset);
#endif
	}

	private static HoverPresenter CreateHover(PopupTestHost host) =>
		new(host.Editor.TextArea, static (_, _) => new TextBlock { Text = "content" });

	private static SignatureHelpPresenter CreateSignature(PopupTestHost host) =>
		new(host.Editor.TextArea, static _ => new TextBlock { Text = "content" });

	[TestMethod]
	public void Hover_PointerPressedElsewhereInTheEditor_ClosesThePopup()
	{
		using var host = new PopupTestHost("first line\nsecond line");
		using HoverPresenter presenter = CreateHover(host);

		presenter.Show(new HoverInformation("hover"), null, 0);

		TestPointerPressEvents.RaisePress(host.Editor.TextArea);

		Assert.IsFalse(presenter.IsOpen);
	}

	[TestMethod]
	public void Hover_PointerPressedInsideThePopup_KeepsThePopupOpen()
	{
		using var host = new PopupTestHost("first line\nsecond line");
		using HoverPresenter presenter = CreateHover(host);

		presenter.Show(new HoverInformation("hover"), null, 0);

		TestPointerPressEvents.RaisePress(presenter.Popup.Chrome);

		Assert.IsTrue(presenter.IsOpen);
	}

#if !AVALONIA
	[TestMethod]
	public void Hover_PointerPressedWithAnotherButton_ClosesThePopup()
	{
		using var host = new PopupTestHost("first line\nsecond line");
		using HoverPresenter presenter = CreateHover(host);

		presenter.Show(new HoverInformation("hover"), null, 0);

		TestPointerPressEvents.RaisePress(host.Editor.TextArea, System.Windows.Input.MouseButton.Right);

		Assert.IsFalse(presenter.IsOpen);
	}
#endif // AVALONIA

	[TestMethod]
	public void Hover_CaretMoves_ClosesThePopup()
	{
		using var host = new PopupTestHost("first line\nsecond line");
		using HoverPresenter presenter = CreateHover(host);

		presenter.Show(new HoverInformation("hover"), null, 0);

		host.Editor.CaretOffset = 4;

		Assert.IsFalse(presenter.IsOpen);
	}

	[TestMethod]
	public void Hover_CaretMovedBeforeTheShow_KeepsThePopupOpen()
	{
		using var host = new PopupTestHost("first line\nsecond line");
		using HoverPresenter presenter = CreateHover(host);

		// A caret that moved before the popup opened, as the caret of a hover that the keyboard asked for, is not a reason to close it.
		host.Editor.CaretOffset = 4;
		presenter.Show(new HoverInformation("hover"), null, 4);

		Assert.IsTrue(presenter.IsOpen);

		host.Editor.CaretOffset = 4;

		Assert.IsTrue(presenter.IsOpen, "A caret that stays where it is moved nowhere.");
	}

	[TestMethod]
	public void Hover_ViewScrolls_ClosesThePopup()
	{
		using var host = new PopupTestHost(s_longText);
		using HoverPresenter presenter = CreateHover(host);

		host.Editor.TextArea.TextView.EnsureVisualLines();

		presenter.Show(new HoverInformation("hover"), null, 0);

		ScrollTextView(host.Editor, 40.0);

		Assert.IsFalse(presenter.IsOpen);
	}

	[TestMethod]
	public void Hover_ClosedByAnEvent_ClosesAgainAfterTheNextShow()
	{
		using var host = new PopupTestHost("first line\nsecond line");
		using HoverPresenter presenter = CreateHover(host);

		presenter.Show(new HoverInformation("hover"), null, 0);
		TestPointerPressEvents.RaisePress(host.Editor.TextArea);

		Assert.IsFalse(presenter.IsOpen);

		presenter.Show(new HoverInformation("hover"), null, 0);

		Assert.IsTrue(presenter.IsOpen);

		TestPointerPressEvents.RaisePress(host.Editor.TextArea);

		Assert.IsFalse(presenter.IsOpen, "The subscriptions of the second show close it as the first did.");
	}

	[TestMethod]
	public void Hover_ShowWhileOpenAfterAScroll_ClosesOnTheNextScrollOnly()
	{
		using var host = new PopupTestHost(s_longText);
		using HoverPresenter presenter = CreateHover(host);

		host.Editor.TextArea.TextView.EnsureVisualLines();

		presenter.Show(new HoverInformation("hover"), null, 0);
		presenter.Show(new HoverInformation("other"), null, 3);

		Assert.IsTrue(presenter.IsOpen, "A show over an open popup is not a scroll.");

		ScrollTextView(host.Editor, 40.0);

		Assert.IsFalse(presenter.IsOpen);
	}

	[TestMethod]
	public void SignatureHelp_PointerPressedElsewhereInTheEditor_ClosesThePopupAndRaisesDismissed()
	{
		using var host = new PopupTestHost("first(line)\nsecond(line)");
		using SignatureHelpPresenter presenter = CreateSignature(host);

		int dismissed = 0;

		presenter.Dismissed += (_, _) => dismissed++;
		presenter.Show(s_answer, 6);

		TestPointerPressEvents.RaisePress(host.Editor.TextArea);

		Assert.IsFalse(presenter.IsOpen);
		Assert.AreEqual(1, dismissed);
	}

	[TestMethod]
	public void SignatureHelp_PointerPressedInsideThePopup_KeepsThePopupOpen()
	{
		using var host = new PopupTestHost("first(line)\nsecond(line)");
		using SignatureHelpPresenter presenter = CreateSignature(host);

		presenter.Show(s_answer, 6);

		TestPointerPressEvents.RaisePress(presenter.Popup.Chrome);

		Assert.IsTrue(presenter.IsOpen);
	}

	[TestMethod]
	public void SignatureHelp_CaretMoves_LeavesThePopupToTheController()
	{
		using var host = new PopupTestHost("first(line)\nsecond(line)");
		using SignatureHelpPresenter presenter = CreateSignature(host);

		presenter.Show(s_answer, 6);

		host.Editor.CaretOffset = 8;

		// The call goes on while the caret moves inside it, so the controller decides, and the presenter alone closes nothing.
		Assert.IsTrue(presenter.IsOpen);
	}

	[TestMethod]
	public void SignatureHelp_ViewScrolls_KeepsThePopupOpenAndFollowsTheText()
	{
		using var host = new PopupTestHost(s_longText);
		using SignatureHelpPresenter presenter = CreateSignature(host);

		host.Editor.TextArea.TextView.EnsureVisualLines();

		presenter.Show(s_answer, 60);

		ScrollTextView(host.Editor, 20.0);

		Assert.IsTrue(presenter.IsOpen);
	}

	[TestMethod]
	public void SignatureHelp_PressSubscriptionOfAClosedPopup_IsRemoved()
	{
		using var host = new PopupTestHost("first(line)\nsecond(line)");
		using SignatureHelpPresenter presenter = CreateSignature(host);

		int dismissed = 0;

		presenter.Dismissed += (_, _) => dismissed++;
		presenter.Show(s_answer, 6);
		presenter.Hide();

		TestPointerPressEvents.RaisePress(host.Editor.TextArea);

		Assert.AreEqual(0, dismissed, "A hide of the host raises nothing, and a press after it closes nothing a second time.");
	}
}
