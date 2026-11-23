using System.Reflection;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;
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

	// Raises a press on the content that a popup shows, where a real press lands, and reports how many presses reached the text area through the
	// route of that event. A popup is a window of its own that no tree joins to its text area, so the answer is none, and a press in a popup is
	// never a press elsewhere in the editor.
	private static int PressesReachingTheTextAreaFromTheContentOf(PopupTestHost host, FeaturePopupPresenter popup)
	{
		int reached = 0;

#if AVALONIA
		host.Editor.TextArea.AddHandler(
			InputElement.PointerPressedEvent,
			(object? _, PointerPressedEventArgs _) => reached++,
			RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
			handledEventsToo: true
		);

		TestPointerPressEvents.RaisePress((Interactive)popup.Chrome.Content!);
#else
		host.Editor.TextArea.AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) => reached++), handledEventsToo: true);
		host.Editor.TextArea.AddHandler(UIElement.MouseDownEvent, new MouseButtonEventHandler((_, _) => reached++), handledEventsToo: true);

		TestPointerPressEvents.RaisePress((UIElement)popup.Chrome.Content!);
#endif

		return reached;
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

		Assert.AreEqual(0, PressesReachingTheTextAreaFromTheContentOf(host, presenter.Popup));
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

		Assert.AreEqual(0, PressesReachingTheTextAreaFromTheContentOf(host, presenter.Popup));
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
	public void SignatureHelp_PressSubscription_IsRemovedByEachCloseAndTakenAgainByEachShow()
	{
		using var host = new PopupTestHost("first(line)\nsecond(line)");
		using SignatureHelpPresenter presenter = CreateSignature(host);

		Assert.IsFalse(presenter.Popup.IsListeningToPresses);

		for (int show = 0; show < 3; show++)
		{
			presenter.Show(s_answer, 6);
			Assert.IsTrue(presenter.Popup.IsListeningToPresses);

			presenter.Hide();
			Assert.IsFalse(presenter.Popup.IsListeningToPresses, "A close removes the handler, so the text area keeps none for a closed popup.");
		}

		// A close by an event of the editor removes it as well.
		presenter.Show(s_answer, 6);
		TestPointerPressEvents.RaisePress(host.Editor.TextArea);

		Assert.IsFalse(presenter.Popup.IsListeningToPresses);
	}

	[TestMethod]
	public void Hover_PressSubscription_IsRemovedByEachCloseAndTakenAgainByEachShow()
	{
		using var host = new PopupTestHost("first line\nsecond line");
		using HoverPresenter presenter = CreateHover(host);

		for (int show = 0; show < 3; show++)
		{
			presenter.Show(new HoverInformation("hover"), null, 0);
			Assert.IsTrue(presenter.Popup.IsListeningToPresses);

			presenter.Hide();
			Assert.IsFalse(presenter.Popup.IsListeningToPresses);
		}
	}

	// The text view raises ScrollOffsetChanged for a layout that left its offset where it was, and the test raises the event itself, because the
	// engine raises it on a measure only.
	private static void RaiseScrollOffsetChanged(TextEditor editor)
	{
		var textView = editor.TextArea.TextView;

		FieldInfo field = typeof(TextView).GetField(nameof(TextView.ScrollOffsetChanged), BindingFlags.Instance | BindingFlags.NonPublic)
			?? throw new InvalidOperationException("The text view keeps its scroll event in no field.");

		((EventHandler?)field.GetValue(textView))?.Invoke(textView, EventArgs.Empty);
	}

	[TestMethod]
	public void Hover_ScrollEventThatLeavesTheOffsetWhereItWas_KeepsThePopupOpen()
	{
		using var host = new PopupTestHost(s_longText);
		using HoverPresenter presenter = CreateHover(host);

		host.Editor.TextArea.TextView.EnsureVisualLines();

		presenter.Show(new HoverInformation("hover"), null, 0);

		RaiseScrollOffsetChanged(host.Editor);

		Assert.IsTrue(presenter.IsOpen, "A layout is no scroll.");

		ScrollTextView(host.Editor, 40.0);

		Assert.IsFalse(presenter.IsOpen);
	}
}
