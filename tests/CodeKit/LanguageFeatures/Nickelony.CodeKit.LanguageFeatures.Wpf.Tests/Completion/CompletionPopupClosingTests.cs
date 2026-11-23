using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPopupTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers how an open completion popup follows its text area: the range, the filter, the repositioning and the rules
/// that close it.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class CompletionPopupClosingTests
{
	[TestMethod]
	public void CaretLeavesTheRange_ClosesThePopup()
	{
		using ShownPopup shown = Show(text: "sample", startOffset: 0, endOffset: 3);

		shown.Editor.CaretOffset = 3;
		Assert.IsTrue(shown.Popup.IsOpen, "The end of the range is inside it.");

		shown.Editor.CaretOffset = 5;
		Assert.IsFalse(shown.Popup.IsOpen);
	}

	[TestMethod]
	public void CaretBeforeTheRange_ClosesThePopup()
	{
		using ShownPopup shown = Show(text: "sample", startOffset: 2, endOffset: 4);

		shown.Editor.CaretOffset = 1;

		Assert.IsFalse(shown.Popup.IsOpen);
	}

	[TestMethod]
	public void CaretInsideTheRange_FiltersTheListByTheTextBeforeTheCaret()
	{
		using ShownPopup shown = Show(text: "alpha", startOffset: 0, endOffset: 5, itemTexts: ["alpha", "beta", "gamma"]);

		shown.Editor.CaretOffset = 2;

		Assert.AreEqual(1, shown.Popup.CompletionList.ListBox.Items.Count, "Only alpha contains the typed text.");
		Assert.IsTrue(shown.Popup.IsOpen);
	}

	[TestMethod]
	public void CaretBackAtTheStart_ShowsEveryItemAgain()
	{
		using ShownPopup shown = Show(text: "alpha", startOffset: 0, endOffset: 5, itemTexts: ["alpha", "beta", "gamma"]);

		shown.Editor.CaretOffset = 2;
		shown.Editor.CaretOffset = 0;

		Assert.AreEqual(3, shown.Popup.CompletionList.ListBox.Items.Count);
		Assert.IsTrue(shown.Popup.IsOpen);
	}

	[TestMethod]
	public void RemovalEndingWhereTheRangeStarts_ClosesThePopup()
	{
		using ShownPopup shown = Show(text: "ab.", startOffset: 3, endOffset: 3);

		shown.Editor.Document.Remove(2, 1);

		Assert.IsFalse(shown.Popup.IsOpen);
	}

	[TestMethod]
	public void InsertionBeforeTheRange_MovesBothEnds()
	{
		using ShownPopup shown = Show(text: "abcd", startOffset: 1, endOffset: 3);

		shown.Editor.Document.Insert(0, "xx");

		Assert.AreEqual(3, shown.Popup.StartOffset);
		Assert.AreEqual(5, shown.Popup.EndOffset);
	}

	[TestMethod]
	public void TypingAtTheStartOfAnEmptyRange_KeepsTheStartBeforeTheTypedTextAndMovesTheEnd()
	{
		using ShownPopup shown = Show(text: "ab.", startOffset: 3, endOffset: 3);

		shown.Editor.Document.Insert(3, "z");

		Assert.AreEqual(3, shown.Popup.StartOffset);
		Assert.AreEqual(4, shown.Popup.EndOffset);
	}

	[TestMethod]
	public void DocumentReplaced_ClosesThePopup()
	{
		using ShownPopup shown = Show();

		shown.Editor.Document = new TextDocument("other");

		Assert.IsFalse(shown.Popup.IsOpen);
	}

	[TestMethod]
	public void TextAreaUnloaded_ClosesThePopup()
	{
		using ShownPopup shown = Show();

		shown.HostWindow.Content = null;

		DispatcherTestHelpers.PumpUntil(() => !shown.Popup.IsOpen);
	}

	[TestMethod]
	public void TextAreaLosesTheKeyboardFocus_ClosesThePopupAfterThePendingInput()
	{
		using ShownPopup shown = Show();

		CompletionPresenterTestHelpers.HoldFocus(shown.Popup);
		Assert.IsTrue(shown.Popup.IsOpen);

		Keyboard.ClearFocus();

		DispatcherTestHelpers.PumpUntil(() => !shown.Popup.IsOpen);
	}

	[TestMethod]
	public void PointerPressedInTheTextAreaInsideTheRange_ClosesThePopup()
	{
		using ShownPopup shown = Show(text: "sample", startOffset: 0, endOffset: 5);

		TestPointerPressEvents.RaisePress(shown.Editor.TextArea);

		// A click that moves the caret ends the completion even when the caret stays inside the range.
		Assert.IsFalse(shown.Popup.IsOpen);
	}

	[TestMethod]
	public void PointerPressedInTheList_NeverReachesTheTextArea_SoThePopupStaysOpen()
	{
		using ShownPopup shown = Show(text: "sample", startOffset: 0, endOffset: 5);

		int reached = 0;

		shown.Editor.TextArea.AddHandler(UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) => reached++), handledEventsToo: true);
		TestPointerPressEvents.RaisePress(shown.Popup.CompletionList.ListBox);

		// The popup is a window of its own that no tree joins to its text area, so a press in the list is not a press elsewhere in the editor.
		Assert.AreEqual(0, reached);
		Assert.IsTrue(shown.Popup.IsOpen);
	}

	[TestMethod]
	public void PointerPressedAfterTheCloseOfThePopup_ClosesNothingAgain()
	{
		using ShownPopup shown = Show(text: "sample", startOffset: 0, endOffset: 5);
		int closed = 0;

		shown.Popup.Closed += (_, _) => closed++;
		shown.Popup.Close();

		TestPointerPressEvents.RaisePress(shown.Editor.TextArea);

		Assert.AreEqual(1, closed);
	}

	[TestMethod]
	public void PointerPress_SubscriptionOfTheSession_LivesAsLongAsThePopup()
	{
		using ShownPopup shown = Show(text: "sample", startOffset: 0, endOffset: 5);

		// The popup lets go of its session when it closes, so the test keeps the session to ask it afterwards.
		CompletionPopupSession session = SessionOf(shown.Popup);

		Assert.IsTrue(session.IsListeningToPresses);

		shown.Popup.Close();

		Assert.IsFalse(session.IsListeningToPresses);
	}

	private static CompletionPopupSession SessionOf(CompletionPopup popup) =>
		(CompletionPopupSession)typeof(CompletionPopup).GetField("_session", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(popup)!;

	[TestMethod]
	public void FocusStaysInTheTextArea_KeepsThePopupOpen()
	{
		using ShownPopup shown = Show();

		CompletionPresenterTestHelpers.HoldFocus(shown.Popup);

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(shown.Popup.IsOpen);
	}

	[TestMethod]
	public void OwnerWindowDeactivates_ClosesThePopup()
	{
		using ShownPopup shown = Show();

		CompletionPresenterTestHelpers.HoldFocus(shown.Popup);

		TestWindowActivation.Deactivate(shown.HostWindow);

		DispatcherTestHelpers.PumpUntil(() => !shown.Popup.IsOpen);
	}

	[TestMethod]
	public void OwnerWindowMinimizes_ClosesThePopup()
	{
		using ShownPopup shown = Show();

		CompletionPresenterTestHelpers.HoldFocus(shown.Popup);

		shown.HostWindow.WindowState = WindowState.Minimized;

		DispatcherTestHelpers.PumpUntil(() => !shown.Popup.IsOpen);
	}

	[TestMethod]
	public void ActiveInputHandlerReplaced_DetachesTheKeyHandlerAndClosesThePopup()
	{
		using ShownPopup shown = Show();

		TextArea textArea = shown.Editor.TextArea;
		Assert.IsFalse(textArea.StackedInputHandlers.IsEmpty);

		textArea.ActiveInputHandler = new TextAreaInputHandler(textArea);

		Assert.IsFalse(shown.Popup.IsOpen);
		Assert.IsTrue(textArea.StackedInputHandlers.IsEmpty);
	}

	[TestMethod]
	public void LineScrolledOutOfView_ClosesThePopup()
	{
		using ShownPopup shown = Show(
			text: string.Join('\n', Enumerable.Range(0, 200).Select(index => "line " + index)),
			startOffset: 0,
			endOffset: 4
		);

		shown.Editor.ScrollToVerticalOffset(2000.0);

		DispatcherTestHelpers.PumpUntil(() => !shown.Popup.IsOpen);
	}

	[TestMethod]
	public void LineScrolledWithinView_MovesTheAnchorWithTheText()
	{
		string text = string.Join('\n', Enumerable.Range(0, 200).Select(index => "line " + index));
		int startOffset = text.IndexOf("line 5", StringComparison.Ordinal);

		using ShownPopup shown = Show(text, startOffset, endOffset: startOffset + 4);

		double before = shown.Popup.Popup.PlacementRectangle.Y;

		shown.Editor.ScrollToVerticalOffset(20.0);

		DispatcherTestHelpers.PumpUntil(() => shown.Popup.Popup.PlacementRectangle.Y != before);

		Assert.IsTrue(shown.Popup.IsOpen);
		Assert.AreEqual(before - 20.0, shown.Popup.Popup.PlacementRectangle.Y, 0.5);
	}

	[TestMethod]
	public void OwnerWindowMoves_MakesThePopupComputeItsPositionAgain()
	{
		using ShownPopup shown = Show();

		ToolTip tooltip = OpenTooltip(shown.Popup);

		double before = shown.Popup.Popup.HorizontalOffset;

		Point listBefore = shown.Popup.Frame.PointToScreen(default);
		Point tooltipBefore = tooltip.PointToScreen(default);

		shown.HostWindow.Left += 20.0;

		// A popup does not follow its window, so the session changes the offset by a shift that no pixel shows, and the toolkit places the popup again.
		DispatcherTestHelpers.PumpUntil(() => shown.Popup.Popup.HorizontalOffset != before);
		Assert.IsTrue(shown.Popup.IsOpen);

		Vector listMoved = shown.Popup.Frame.PointToScreen(default) - listBefore;
		Assert.IsGreaterThan(0.0, listMoved.X, "The premise: the list moved with its window.");

		// The tooltip is a popup of its own, so it moves with the list only when the session places it again too.
		DispatcherTestHelpers.PumpUntil(() => IsSameMove(tooltip.PointToScreen(default) - tooltipBefore, listMoved));
		Assert.IsTrue(tooltip.IsOpen);
	}

	[TestMethod]
	public void LineScrolledWithinView_MovesTheOpenTooltipWithTheList()
	{
		string text = string.Join('\n', Enumerable.Range(0, 200).Select(index => "line " + index));
		int startOffset = text.IndexOf("line 5", StringComparison.Ordinal);

		using ShownPopup shown = Show(text, startOffset, endOffset: startOffset + 4);

		ToolTip tooltip = OpenTooltip(shown.Popup);

		Point listBefore = shown.Popup.Frame.PointToScreen(default);
		Point tooltipBefore = tooltip.PointToScreen(default);

		shown.Editor.ScrollToVerticalOffset(20.0);

		DispatcherTestHelpers.PumpUntil(() => shown.Popup.Frame.PointToScreen(default) != listBefore);
		Vector listMoved = shown.Popup.Frame.PointToScreen(default) - listBefore;
		Assert.IsLessThan(0.0, listMoved.Y, "The premise: the list followed its line up.");

		DispatcherTestHelpers.PumpUntil(() => IsSameMove(tooltip.PointToScreen(default) - tooltipBefore, listMoved));
		Assert.IsTrue(tooltip.IsOpen);
	}

	[TestMethod]
	public void OwnerWindowResizesSoTheLineLeavesTheView_ClosesThePopup()
	{
		string text = string.Join('\n', Enumerable.Range(0, 200).Select(index => "line " + index));
		int startOffset = text.IndexOf("line 30", StringComparison.Ordinal);

		using ShownPopup shown = Show(text, startOffset, endOffset: startOffset + 4);

		shown.HostWindow.Height = 120.0;

		DispatcherTestHelpers.PumpUntil(() => !shown.Popup.IsOpen);
	}

	[TestMethod]
	public void Close_RemovesEverySubscription()
	{
		using ShownPopup shown = Show(text: "alpha", startOffset: 0, endOffset: 5, itemTexts: ["alpha", "beta", "gamma"]);

		shown.Popup.Close();

		// A closed popup filters nothing and moves no range.
		shown.Editor.CaretOffset = 2;
		shown.Editor.Document.Insert(0, "xx");

		Assert.AreEqual(3, shown.Popup.CompletionList.ListBox.Items.Count);
		Assert.AreEqual(0, shown.Popup.StartOffset);
		Assert.IsTrue(shown.Editor.TextArea.StackedInputHandlers.IsEmpty);
	}

	// The tooltip is placed once it is loaded, so the positions a test reads come after the wait.
	private static ToolTip OpenTooltip(CompletionPopup popup)
	{
		ToolTip tooltip = popup.Tooltip;

		tooltip.Content = new TextBlock { Text = "documentation" };
		tooltip.IsOpen = true;

		DispatcherTestHelpers.PumpUntil(() => tooltip.IsLoaded);

		return tooltip;
	}

	private static bool IsSameMove(Vector actual, Vector expected) => Math.Abs(actual.X - expected.X) < 0.5 && Math.Abs(actual.Y - expected.Y) < 0.5;
}
