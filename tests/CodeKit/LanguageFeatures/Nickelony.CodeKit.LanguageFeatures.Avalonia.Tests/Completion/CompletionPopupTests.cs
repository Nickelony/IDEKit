using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionPopupTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>
/// Covers the completion popup itself: its lifetime, its placement against the text area, the focus it refuses
/// and its tooltip.
/// </summary>
[STATestClass]
public sealed class CompletionPopupTests
{
	[TestMethod]
	public void Show_OpensAPopupAgainstTheTextAreaAtTheLineOfTheStart()
	{
		using ShownPopup shown = Show(text: "first\nsecond", startOffset: 8, endOffset: 12);

		Popup popup = shown.Popup.Popup;
		TextView textView = shown.Editor.TextArea.TextView;

		Assert.IsTrue(shown.Popup.IsOpen);
		Assert.AreSame(shown.Editor.TextArea, popup.PlacementTarget);
		Assert.AreEqual(PlacementMode.BottomEdgeAlignedLeft, popup.Placement);

		Assert.IsFalse(
			popup.ShouldUseOverlayLayer,
			"The popup leaves the overlay layer to the platform, so that it can leave the window of the editor."
		);

		Assert.IsFalse(popup.IsLightDismissEnabled, "The popup must stay open until the presenter closes it, whatever the user clicks.");
		Assert.AreSame(shown.Popup.CompletionList, popup.Child);

		var position = new TextViewPosition(shown.Editor.Document.GetLocation(8));

		Point top = textView.GetVisualPosition(position, VisualYPosition.LineTop) - textView.ScrollOffset;
		Point bottom = textView.GetVisualPosition(position, VisualYPosition.LineBottom) - textView.ScrollOffset;
		Point inTextArea = TestHost.TranslatePointTo(textView, top, shown.Editor.TextArea);

		// The anchor holds the whole second line, so a popup that flips above the line clears it.
		Rect anchor = popup.PlacementRect ?? throw new InvalidOperationException("The popup has no anchor.");

		Assert.AreEqual(inTextArea.X, anchor.X, 0.5);
		Assert.AreEqual(inTextArea.Y, anchor.Y, 0.5);
		Assert.AreEqual(bottom.Y - top.Y, anchor.Height, 0.5);
	}

	[TestMethod]
	public void Show_PushesOneInputHandler_AndClosePopsIt()
	{
		using ShownPopup shown = Show();

		Assert.AreEqual(1, shown.Editor.TextArea.StackedInputHandlers.Count());

		shown.Popup.Close();

		Assert.IsTrue(shown.Editor.TextArea.StackedInputHandlers.IsEmpty);
	}

	[TestMethod]
	public void Show_OnAShownPopup_StartsNoSecondSession()
	{
		using ShownPopup shown = Show();

		shown.Popup.Show();

		Assert.AreEqual(1, shown.Editor.TextArea.StackedInputHandlers.Count());
	}

	[TestMethod]
	public void Show_AfterTheClose_Throws()
	{
		using ShownPopup shown = Show();

		shown.Popup.Close();

		Assert.ThrowsExactly<InvalidOperationException>(shown.Popup.Show);
		Assert.IsFalse(shown.Popup.IsOpen);
	}

	[TestMethod]
	public void Close_RaisesClosedOnce_AndClosesThePopupAndTheTooltip()
	{
		using ShownPopup shown = Show();

		int closedCount = 0;
		shown.Popup.Closed += (_, _) => closedCount++;

		shown.Popup.IsTooltipOpen = true;

		shown.Popup.Close();
		shown.Popup.Close();

		Assert.AreEqual(1, closedCount);
		Assert.IsFalse(shown.Popup.IsOpen);
		Assert.IsFalse(shown.Popup.Popup.IsOpen);
		Assert.IsFalse(shown.Popup.IsTooltipOpen);

		Assert.IsNull(
			shown.Popup.Popup.PlacementTarget,
			"The placement target holds a popup that the logical tree still holds, so the close releases it."
		);
	}

	[TestMethod]
	public void Close_BeforeTheShow_RaisesClosedWithoutOpeningAnything()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			var popup = new CompletionPopup(editor.TextArea);
			int closedCount = 0;
			popup.Closed += (_, _) => closedCount++;

			popup.Close();

			Assert.AreEqual(1, closedCount);
			Assert.IsFalse(popup.IsOpen);
			Assert.IsTrue(editor.TextArea.StackedInputHandlers.IsEmpty);
		}
	}

	[TestMethod]
	public void RefusedFocus_TheListAndItsItemsNeverTakeTheKeyboardFocus()
	{
		using ShownPopup shown = Show();

		CompletionPresenterTestHelpers.HoldFocus(shown.Popup);
		shown.Popup.CompletionList.UpdateLayout();

		ListBox listBox = shown.Popup.CompletionList.ListBox;
		DispatcherTestHelpers.PumpUntil(() => listBox.ContainerFromIndex(0) is not null);

		Control item = listBox.ContainerFromIndex(0)!;

		Assert.IsFalse(item.Focusable, "An item that cannot take the focus cannot take it from the text area.");
		Assert.IsFalse(item.Focus());
		Assert.IsFalse(shown.Popup.CompletionList.Focusable);
		Assert.IsTrue(shown.Editor.TextArea.IsFocused);
	}

	[TestMethod]
	public void Tooltip_BelongsToThePopup_AndClearsItsContentOnceClosed()
	{
		using ShownPopup shown = Show();

		ToolTip tooltip = shown.Popup.Tooltip;

		tooltip.Content = new TextBlock { Text = "documentation" };
		shown.Popup.IsTooltipOpen = true;

		Assert.IsTrue(shown.Popup.IsTooltipOpen);

		shown.Popup.Close();

		DispatcherTestHelpers.PumpUntil(() => tooltip.Content is null);
		Assert.IsFalse(shown.Popup.IsTooltipOpen);
	}

	[TestMethod]
	public void Tooltip_WhileOpen_CarriesTheOpenPseudoClassThatThemesFadeItInUnder()
	{
		using ShownPopup shown = Show();

		shown.Popup.Tooltip.Content = new TextBlock { Text = "documentation" };
		shown.Popup.IsTooltipOpen = true;

		DispatcherTestHelpers.PumpUntil(() => shown.Popup.Tooltip.Classes.Contains(":open"));

		shown.Popup.IsTooltipOpen = false;

		DispatcherTestHelpers.PumpUntil(() => !shown.Popup.Tooltip.Classes.Contains(":open"));
	}

	[TestMethod]
	public void CreatePopup_TakesTheStyleClassAndTheHeightCapFromTheSeam()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			CompletionPopup popup = CompletionSeam.CreatePopup(editor.TextArea, maxHeight: 150.0);

			Assert.AreEqual(150.0, popup.CompletionList.MaxHeight);
			Assert.Contains(LanguageFeaturesResourceKeys.CompletionPresenterPopupStyleClass, popup.CompletionList.Classes);
			Assert.Contains(LanguageFeaturesResourceKeys.CompletionPresenterTooltipStyleClass, popup.Tooltip.Classes);
		}
	}

	[TestMethod]
	public void DoubleTapOnAnItem_InsertsTheItemOnceAndClosesThePopup()
	{
		using ShownPopup shown = Show(text: "al", startOffset: 0, endOffset: 2, itemTexts: ["alpha"]);

		var item = (RecordingCompletionData)shown.Popup.CompletionList.CompletionData[0];
		shown.Popup.CompletionList.ListBox.SelectedItem = item;

		CompletionPresenterTestHelpers.RaiseItemContainerDoubleTapped(shown.Popup, 0);

		Assert.AreEqual(1, item.CompleteCount);
		Assert.IsFalse(shown.Popup.IsOpen);
		Assert.AreEqual("alpha", shown.Editor.Text);
	}

	[TestMethod]
	public void InsertionRequest_AfterTheClose_InsertsNothing()
	{
		using ShownPopup shown = Show(text: "al", startOffset: 0, endOffset: 2, itemTexts: ["alpha"]);

		var item = (RecordingCompletionData)shown.Popup.CompletionList.CompletionData[0];
		shown.Popup.CompletionList.ListBox.SelectedItem = item;

		shown.Popup.Close();
		shown.Popup.CompletionList.RequestInsertion(EventArgs.Empty);

		Assert.AreEqual(0, item.CompleteCount);
		Assert.AreEqual("al", shown.Editor.Text);
	}

	[TestMethod]
	public void InsertionRequest_CompletesTheSelectedItemOverTheRange_AfterClosing()
	{
		using ShownPopup shown = Show(text: "al", startOffset: 0, endOffset: 2, itemTexts: ["alpha"]);

		var item = (RecordingCompletionData)shown.Popup.CompletionList.CompletionData[0];
		shown.Popup.CompletionList.ListBox.SelectedItem = item;

		shown.Popup.CompletionList.RequestInsertion(EventArgs.Empty);

		Assert.AreEqual(1, item.CompleteCount);
		Assert.AreEqual((0, 2), item.CompletedRange);
		Assert.IsTrue(item.WasClosedWhenCompleted);
		Assert.AreEqual("alpha", shown.Editor.Text);
	}

	[TestMethod]
	public void InsertionRequest_WithoutASelectedItem_ClosesThePopupAndInsertsNothing()
	{
		using ShownPopup shown = Show(text: "al", startOffset: 0, endOffset: 2, itemTexts: ["alpha"]);

		shown.Popup.CompletionList.ListBox.SelectedItem = null;
		shown.Popup.CompletionList.RequestInsertion(EventArgs.Empty);

		Assert.IsFalse(shown.Popup.IsOpen);
		Assert.AreEqual("al", shown.Editor.Text);
	}

	[TestMethod]
	public void Close_AfterTheListShowedADeprecatedItem_MakesThePopupCollectable()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			WeakReference popupReference = ShowAndCloseWithADeprecatedItem(editor);

			// The deprecated item caches an element that the closed list still holds, so a binding that registered the item in a static table
			// would keep the item, the element, the list and the popup reachable.
			GC.Collect();
			GC.WaitForPendingFinalizers();
			DispatcherTestHelpers.PumpUntilIdle();
			GC.Collect();

			Assert.IsFalse(popupReference.IsAlive);

			GC.KeepAlive(editor);
		}
	}

	// The popup is created in a frame of its own, so no local of the calling test keeps it reachable.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference ShowAndCloseWithADeprecatedItem(TextEditor editor)
	{
		var popup = new CompletionPopup(editor.TextArea);

		popup.CompletionList.CompletionData.Add(new CompletionItemAdapter(new CompletionItem("old") { Tags = [CompletionItemTag.Deprecated] }));
		popup.Show();

		ListBox listBox = popup.CompletionList.ListBox;

		// The item template binds the content of the item once the container is realized.
		DispatcherTestHelpers.PumpUntil(() => listBox.ContainerFromIndex(0) is not null);
		popup.CompletionList.UpdateLayout();

		popup.Close();
		DispatcherTestHelpers.PumpUntilIdle();

		return new WeakReference(popup);
	}
}
