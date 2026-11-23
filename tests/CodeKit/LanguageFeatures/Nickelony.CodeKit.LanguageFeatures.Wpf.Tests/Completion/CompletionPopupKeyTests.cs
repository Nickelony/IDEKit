using System.Windows;
using System.Windows.Input;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPopupTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers the keys that an open completion popup takes from the text area, and the keys it leaves to the editor.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class CompletionPopupKeyTests
{
	[TestMethod]
	public void Down_MovesTheSelectionToTheNextItem_AndTheEditorNeverSeesTheKey()
	{
		using ShownPopup shown = Show(itemTexts: ["one", "two", "three"]);

		int keyDownCount = 0;
		shown.Editor.TextArea.KeyDown += (_, _) => keyDownCount++;

		CompletionInputTestHelpers.PressKey(shown.Editor, Key.Down);
		CompletionInputTestHelpers.PressKey(shown.Editor, Key.Down);

		Assert.AreEqual(1, GetSelectedIndex(shown.Popup));
		Assert.AreEqual(0, keyDownCount, "The text area must not see a key that the list consumed.");
	}

	[TestMethod]
	public void Up_MovesTheSelectionToThePreviousItem()
	{
		using ShownPopup shown = Show(itemTexts: ["one", "two", "three"]);

		shown.Popup.CompletionList.ListBox.SelectedIndex = 2;

		Assert.IsTrue(RaisePreviewKeyDown(shown.Editor, Key.Up));
		Assert.AreEqual(1, GetSelectedIndex(shown.Popup));
	}

	[TestMethod]
	public void PageDownAndEnd_SelectTheLastItem_AndPageUpAndHomeSelectTheFirst()
	{
		using ShownPopup shown = Show(itemTexts: ["one", "two", "three"]);

		Assert.IsTrue(RaisePreviewKeyDown(shown.Editor, Key.PageDown));
		Assert.AreEqual(2, GetSelectedIndex(shown.Popup));

		Assert.IsTrue(RaisePreviewKeyDown(shown.Editor, Key.PageUp));
		Assert.AreEqual(0, GetSelectedIndex(shown.Popup));

		Assert.IsTrue(RaisePreviewKeyDown(shown.Editor, Key.End));
		Assert.AreEqual(2, GetSelectedIndex(shown.Popup));

		Assert.IsTrue(RaisePreviewKeyDown(shown.Editor, Key.Home));
		Assert.AreEqual(0, GetSelectedIndex(shown.Popup));
	}

	[TestMethod]
	[DataRow(Key.Enter)]
	[DataRow(Key.Tab)]
	public void InsertionKey_InsertsTheSelectedItemOverTheRange_AndClosesThePopupFirst(Key key)
	{
		using ShownPopup shown = Show(text: "al", startOffset: 0, endOffset: 2, itemTexts: ["alpha", "beta"]);

		var selected = (RecordingCompletionData)shown.Popup.CompletionList.CompletionData[0];
		shown.Popup.CompletionList.SelectedItem = selected;

		Assert.IsTrue(RaisePreviewKeyDown(shown.Editor, key));

		Assert.AreEqual(1, selected.CompleteCount);
		Assert.AreEqual((0, 2), selected.CompletedRange);
		Assert.IsTrue(selected.WasClosedWhenCompleted, "The popup closes before the item completes, so a handler the completion pushes stays.");
		Assert.AreEqual("alpha", shown.Editor.Text);
		Assert.IsFalse(shown.Popup.IsOpen);
	}

	[TestMethod]
	[DataRow(Key.Enter)]
	[DataRow(Key.Tab)]
	public void InsertionKey_BeforeThePostedInitialSelection_InsertsTheBestMatch(Key key)
	{
		var hosted = CompletionTestHelpers.CreateHostedEditorController(text: "al");

		using (hosted.HostWindow)
		using (hosted.Completion)
		using (hosted.Controller)
		{
			Assert.IsTrue(hosted.Completion.OpenOrRefresh([CompletionTestHelpers.CreateItem("alpha"), CompletionTestHelpers.CreateItem("beta")], TextRange.FromBounds(0, 2)));

			// The initial selection is posted after the popup opens, so the key arrives before the list has selected its best match.
			Assert.IsNull(hosted.Presenter.ActivePopup!.CompletionList.SelectedItem);
			Assert.IsTrue(RaisePreviewKeyDown(hosted.Editor, key));

			Assert.AreEqual("alpha", hosted.Editor.Text);
			Assert.IsFalse(hosted.Presenter.IsPopupOpen);
		}
	}

	[TestMethod]
	[DataRow(Key.Enter)]
	[DataRow(Key.Tab)]
	public void InsertionKey_WithNothingToCommit_ClosesThePopupAndLeavesTheKeyToTheEditor(Key key)
	{
		var hosted = CompletionTestHelpers.CreateHostedEditorController(text: "sample");

		using (hosted.HostWindow)
		using (hosted.Completion)
		using (hosted.Controller)
		{
			// No item matches the replaced word, so the list has nothing to commit.
			Assert.IsTrue(hosted.Completion.OpenOrRefresh([CompletionTestHelpers.CreateItem("zeta")], TextRange.FromBounds(0, 6)));
			Assert.IsFalse(RaisePreviewKeyDown(hosted.Editor, key));

			Assert.AreEqual("sample", hosted.Editor.Text);
			Assert.IsFalse(hosted.Presenter.IsPopupOpen);
		}
	}

	[TestMethod]
	public void Escape_ClosesThePopup_AndTheEditorNeverSeesTheKey()
	{
		using ShownPopup shown = Show();

		int keyDownCount = 0;
		shown.Editor.TextArea.KeyDown += (_, _) => keyDownCount++;

		CompletionInputTestHelpers.PressKey(shown.Editor, Key.Escape);

		Assert.IsFalse(shown.Popup.IsOpen);
		Assert.AreEqual(0, keyDownCount);
	}

	[TestMethod]
	public void TypedLetter_PassesToTheEditor_AndLeavesThePopupOpen()
	{
		using ShownPopup shown = Show();

		Assert.IsFalse(RaisePreviewKeyDown(shown.Editor, Key.A));
		Assert.IsFalse(RaisePreviewKeyDown(shown.Editor, Key.Back));
		Assert.IsFalse(RaisePreviewKeyDown(shown.Editor, Key.Left));
		Assert.IsTrue(shown.Popup.IsOpen);
	}

	[TestMethod]
	public void ClosedPopup_LeavesEveryKeyToTheEditor()
	{
		using ShownPopup shown = Show();

		shown.Popup.Close();

		Assert.IsFalse(RaisePreviewKeyDown(shown.Editor, Key.Down));
		Assert.IsFalse(RaisePreviewKeyDown(shown.Editor, Key.Enter));
		Assert.IsFalse(RaisePreviewKeyDown(shown.Editor, Key.Escape));
	}

	[TestMethod]
	public void MouseWheelOverTheEditor_ScrollsTheList_AndTheEditorDoesNotScroll()
	{
		using ShownPopup shown = Show();

		int listWheelCount = 0;
		shown.Popup.CompletionList.ListBox.PreviewMouseWheel += (_, _) => listWheelCount++;

		var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.MouseWheelEvent };
		shown.Editor.TextArea.RaiseEvent(wheel);

		Assert.AreEqual(1, listWheelCount);
		Assert.IsTrue(wheel.Handled, "The wheel scrolled the list, so the editor must not scroll as well.");
	}
}
