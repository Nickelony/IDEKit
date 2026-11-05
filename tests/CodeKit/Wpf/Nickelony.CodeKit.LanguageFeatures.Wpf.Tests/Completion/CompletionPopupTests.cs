using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPopupTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>Covers the completion popup itself: its lifetime, its placement against the text view, the focus it refuses and its tooltip.</summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class CompletionPopupTests
{
	[TestMethod]
	public void Show_OpensAToolkitPopupAgainstTheTextViewAtTheLineOfTheStart()
	{
		using ShownPopup shown = Show(text: "first\nsecond", startOffset: 8, endOffset: 12);

		Popup popup = shown.Popup.Popup;
		TextView textView = shown.Editor.TextArea.TextView;

		Assert.IsTrue(shown.Popup.IsOpen);
		Assert.AreSame(textView, popup.PlacementTarget);
		Assert.AreEqual(PlacementMode.Custom, popup.Placement);
		Assert.IsNotNull(popup.CustomPopupPlacementCallback);
		Assert.IsTrue(popup.StaysOpen, "The popup must stay open until the presenter closes it, whatever the user clicks.");
		Assert.AreSame(shown.Popup.Frame, popup.Child);

		var position = new TextViewPosition(shown.Editor.Document.GetLocation(8));

		Point top = textView.GetVisualPosition(position, VisualYPosition.LineTop);
		Point bottom = textView.GetVisualPosition(position, VisualYPosition.LineBottom);

		// The anchor holds the whole second line, so a popup that flips above the line clears it.
		Assert.AreEqual(top.Y - textView.ScrollOffset.Y, popup.PlacementRectangle.Y, 0.5);
		Assert.AreEqual(bottom.Y - top.Y, popup.PlacementRectangle.Height, 0.5);
		Assert.AreEqual(top.X, popup.PlacementRectangle.X, 0.5);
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

		shown.Popup.Tooltip.IsOpen = true;

		shown.Popup.Close();
		shown.Popup.Close();

		Assert.AreEqual(1, closedCount);
		Assert.IsFalse(shown.Popup.IsOpen);
		Assert.IsFalse(shown.Popup.Popup.IsOpen);
		Assert.IsFalse(shown.Popup.Tooltip.IsOpen);
		Assert.IsNull(shown.Popup.Popup.PlacementTarget, "The placement target holds a popup that has no parent, so the close releases it.");
	}

	[TestMethod]
	public void Close_BeforeTheShow_RaisesClosedWithoutOpeningAnything()
	{
		(ICSharpCode.AvalonEdit.TextEditor editor, HostWindow hostWindow) = WpfTestHost.ShowHostedEditor("sample");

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
	public void RefusedFocus_ALeftClickOnAnItemLeavesTheKeyboardFocusInTheTextArea()
	{
		using ShownPopup shown = Show();

		CompletionWindowTestHelpers.HoldFocus(shown.Popup);
		shown.Popup.Frame.UpdateLayout();

		ListBox listBox = shown.Popup.CompletionList.ListBox;
		DispatcherTestHelpers.PumpUntil(() => listBox.ItemContainerGenerator.ContainerFromIndex(0) is not null);

		var item = (ListBoxItem)listBox.ItemContainerGenerator.ContainerFromIndex(0);

		// The press of a list box item focuses the item first, and the selection follows only from that focus.
		Assert.IsFalse(item.Focus(), "The popup must refuse the keyboard focus.");
		Assert.IsFalse(listBox.Focus());
		Assert.IsFalse(shown.Popup.CompletionList.Focus());
		Assert.IsTrue(shown.Editor.TextArea.IsKeyboardFocused);
		Assert.IsFalse(shown.Popup.Frame.IsKeyboardFocusWithin);
	}

	[TestMethod]
	public void DoubleClickOnAnItem_InsertsTheItemAndClosesThePopup()
	{
		using ShownPopup shown = Show(text: "al", startOffset: 0, endOffset: 2, itemTexts: ["alpha"]);

		CompletionWindowTestHelpers.HoldFocus(shown.Popup);
		shown.Popup.Frame.UpdateLayout();

		ListBox listBox = shown.Popup.CompletionList.ListBox;
		DispatcherTestHelpers.PumpUntil(() => listBox.ItemContainerGenerator.ContainerFromIndex(0) is not null);

		var item = (ListBoxItem)listBox.ItemContainerGenerator.ContainerFromIndex(0);
		var recorded = (RecordingCompletionData)shown.Popup.CompletionList.CompletionData[0];

		// The first click of the double click selected the item, through the click handler of the presenter.
		shown.Popup.CompletionList.SelectedItem = recorded;

		// The input system raises the press as a bubbling event, and each control on the way raises its own left-button event from it, which is
		// where the list recognizes the double click. Only the input system sets the click count, so the test sets it where the system keeps it.
		var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent, Source = item };
		typeof(MouseButtonEventArgs).GetProperty(nameof(MouseButtonEventArgs.ClickCount))!.SetValue(press, 2);

		item.RaiseEvent(press);

		Assert.AreEqual(1, recorded.CompleteCount);
		Assert.IsFalse(shown.Popup.IsOpen);
		Assert.AreEqual("alpha", shown.Editor.Text);
	}

	[TestMethod]
	public void Show_FrameAndListNeverTakeTheFocus()
	{
		using ShownPopup shown = Show();

		Assert.IsFalse(shown.Popup.CompletionList.Focusable);
		Assert.IsFalse(shown.Popup.CompletionList.ListBox.Focusable);
	}

	[TestMethod]
	public void Tooltip_BelongsToThePopup_AndClearsItsContentOnceClosed()
	{
		using ShownPopup shown = Show();

		ToolTip tooltip = shown.Popup.Tooltip;

		Assert.AreSame(shown.Popup.Frame, tooltip.PlacementTarget);
		Assert.AreEqual(PlacementMode.Right, tooltip.Placement);

		tooltip.Content = new TextBlock { Text = "documentation" };
		tooltip.IsOpen = true;

		shown.Popup.Close();

		DispatcherTestHelpers.PumpUntil(() => tooltip.Content is null);
	}

	[TestMethod]
	public void Close_AfterTheListShowedADeprecatedItem_MakesThePopupCollectable()
	{
		(ICSharpCode.AvalonEdit.TextEditor editor, HostWindow hostWindow) = WpfTestHost.ShowHostedEditor("sample");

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

	[TestMethod]
	public void Frame_TakesTheThemeFromTheSeam()
	{
		(ICSharpCode.AvalonEdit.TextEditor editor, HostWindow hostWindow) = WpfTestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			CompletionPopup popup = CompletionSeam.CreateWindow(
				editor.TextArea,
				new CompletionWindowTheme { BorderThickness = 2.0, Foreground = Brushes.Red },
				maxHeight: 150.0
			);

			Assert.AreEqual(new Thickness(2.0), popup.Frame.BorderThickness);
			Assert.AreEqual(150.0, popup.Frame.MaxHeight);
			Assert.AreSame(Brushes.Red, TextElement.GetForeground(popup.Frame));
			Assert.AreSame(popup.CompletionList, popup.Frame.Child);
		}
	}

	[TestMethod]
	public void InsertionRequest_CompletesTheSelectedItemOverTheRange_AfterClosing()
	{
		using ShownPopup shown = Show(text: "al", startOffset: 0, endOffset: 2, itemTexts: ["alpha"]);

		var item = (RecordingCompletionData)shown.Popup.CompletionList.CompletionData[0];
		shown.Popup.CompletionList.SelectedItem = item;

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

		shown.Popup.CompletionList.RequestInsertion(EventArgs.Empty);

		Assert.IsFalse(shown.Popup.IsOpen);
		Assert.AreEqual("al", shown.Editor.Text);
	}

	// The popup is created in a frame of its own, so no local of the calling test keeps it reachable.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference ShowAndCloseWithADeprecatedItem(ICSharpCode.AvalonEdit.TextEditor editor)
	{
		var popup = new CompletionPopup(editor.TextArea);

		popup.CompletionList.CompletionData.Add(new CompletionItemAdapter(new CompletionItem("old") { Tags = [CompletionItemTag.Deprecated] }));
		popup.Show();

		ListBox listBox = popup.CompletionList.ListBox;

		// The item template binds the content of the item once the container is realized.
		DispatcherTestHelpers.PumpUntil(() => listBox.ItemContainerGenerator.ContainerFromIndex(0) is not null);
		popup.Frame.UpdateLayout();

		popup.Close();
		DispatcherTestHelpers.PumpUntilIdle();

		return new WeakReference(popup);
	}
}
