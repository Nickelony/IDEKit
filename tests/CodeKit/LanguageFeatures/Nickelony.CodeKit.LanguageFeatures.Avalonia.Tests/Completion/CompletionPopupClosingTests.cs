using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionPopupTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>
/// Covers how an open completion popup follows its text area: the range, the filter, the repositioning and the rules
/// that close it.
/// </summary>
[STATestClass]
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
		CompletionPresenterTestHelpers.SettleDeferredSelection();

		Assert.AreEqual(1, shown.Popup.CompletionList.ListBox.ItemCount, "Only alpha contains the typed text.");
		Assert.IsTrue(shown.Popup.IsOpen);
	}

	[TestMethod]
	public void CaretBackAtTheStart_ShowsEveryItemAgain()
	{
		using ShownPopup shown = Show(text: "alpha", startOffset: 0, endOffset: 5, itemTexts: ["alpha", "beta", "gamma"]);

		shown.Editor.CaretOffset = 2;
		shown.Editor.CaretOffset = 0;

		CompletionPresenterTestHelpers.SettleDeferredSelection();

		Assert.AreEqual(3, shown.Popup.CompletionList.ListBox.ItemCount);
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
	public void TextAreaLeavesTheVisualTree_ClosesThePopup()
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

		shown.HostWindow.FocusManager?.Focus(null);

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

		shown.Editor.TextArea.AddHandler(
			InputElement.PointerPressedEvent,
			(object? _, PointerPressedEventArgs _) => reached++,
			RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
			handledEventsToo: true
		);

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

		ScrollTo(shown.Editor, 2000.0);

		DispatcherTestHelpers.PumpUntil(() => !shown.Popup.IsOpen);
	}

	[TestMethod]
	public void LineScrolledWithinView_MovesTheAnchorWithTheText()
	{
		string text = string.Join('\n', Enumerable.Range(0, 200).Select(index => "line " + index));
		int startOffset = text.IndexOf("line 5", StringComparison.Ordinal);

		using ShownPopup shown = Show(text, startOffset, endOffset: startOffset + 4);

		double before = shown.Popup.Popup.PlacementRect!.Value.Y;

		ScrollTo(shown.Editor, 20.0);

		DispatcherTestHelpers.PumpUntil(() => shown.Popup.Popup.PlacementRect!.Value.Y != before);

		Assert.IsTrue(shown.Popup.IsOpen);
		Assert.AreEqual(before - 20.0, shown.Popup.Popup.PlacementRect!.Value.Y, 0.5);
	}

	[TestMethod]
	public void LineScrolledWithinView_MovesTheOpenTooltipWithTheList()
	{
		string text = string.Join('\n', Enumerable.Range(0, 200).Select(index => "line " + index));
		int startOffset = text.IndexOf("line 5", StringComparison.Ordinal);

		using ShownPopup shown = Show(text, startOffset, endOffset: startOffset + 4);

		ToolTip tooltip = shown.Popup.Tooltip;

		tooltip.Content = new TextBlock { Text = "documentation" };
		shown.Popup.PlaceTooltip(PlacementMode.RightEdgeAlignedTop, horizontalOffset: 10.0);
		shown.Popup.IsTooltipOpen = true;

		DispatcherTestHelpers.PumpUntil(() => tooltip.Bounds.Width > 0.0);

		double ListTop() => shown.Popup.CompletionList.ListBox.TranslatePoint(default, shown.HostWindow)!.Value.Y;
		double TooltipTop() => tooltip.TranslatePoint(default, shown.HostWindow)!.Value.Y;

		DispatcherTestHelpers.PumpUntil(() => Math.Abs(TooltipTop() - ListTop()) < 1.0);

		double listBefore = ListTop();

		ScrollTo(shown.Editor, 20.0);

		DispatcherTestHelpers.PumpUntil(() => Math.Abs(ListTop() - listBefore) > 1.0);

		// The tooltip is a popup of its own, so it follows the list only when the popup places it again.
		DispatcherTestHelpers.PumpUntil(() => Math.Abs(TooltipTop() - ListTop()) < 1.0);
		Assert.IsTrue(shown.Popup.IsTooltipOpen);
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

	// The text area scrolls through its logical scroll interface, which raises the scroll event of the text view when the layout runs.
	private static void ScrollTo(TextEditor editor, double verticalOffset)
	{
		ILogicalScrollable scrollInfo = editor.TextArea;
		scrollInfo.Offset = new Vector(scrollInfo.Offset.X, verticalOffset);
	}

	[TestMethod]
	public void PointerWheelOverTheEditor_ScrollsTheListInstead()
	{
		using ShownPopup shown = Show(itemTexts: [.. Enumerable.Range(0, 40).Select(index => "item" + index)]);

		shown.Popup.CompletionList.MaxHeight = 100.0;
		shown.Popup.CompletionList.UpdateLayout();

		ScrollViewer scrollViewer = shown.Popup.CompletionList.ScrollViewer ?? throw new InvalidOperationException("The list has no scroll viewer.");
		double before = scrollViewer.Offset.Y;

		shown.HostWindow.MouseWheel(shown.Editor.TextArea.TranslatePoint(new Point(50.0, 50.0), shown.HostWindow)!.Value, new Vector(0.0, -3.0));
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsGreaterThan(before, scrollViewer.Offset.Y, "The wheel over the editor moves the list.");
	}
}
