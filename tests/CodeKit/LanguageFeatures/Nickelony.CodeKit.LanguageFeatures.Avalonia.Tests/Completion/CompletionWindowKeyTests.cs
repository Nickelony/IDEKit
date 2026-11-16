using Avalonia.Headless;
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>
/// Covers the keys that an open completion window takes from the text area, sent through the key pipeline
/// of the headless platform: the platform raises the routed key event on the focused element, as it does for a person
/// at the keyboard.
/// </summary>
[AvaloniaTestClass]
public sealed class CompletionWindowKeyTests
{
	[TestMethod]
	public void Down_MovesTheSelectionToTheNextItem_AndTheEditorNeverSeesTheKey()
	{
		using Opened opened = Open("one", "oak", "oats");

		Assert.AreEqual(0, opened.SelectedIndex, "The window opens with the best match selected.");

		opened.Press(Key.Down, PhysicalKey.ArrowDown);
		opened.Press(Key.Down, PhysicalKey.ArrowDown);

		Assert.AreEqual(2, opened.SelectedIndex);
		Assert.AreEqual(0, opened.Editor.CaretOffset, "The text area must not move its caret for a key that the list consumed.");
	}

	[TestMethod]
	public void Up_MovesTheSelectionToThePreviousItem()
	{
		using Opened opened = Open("one", "oak", "oats");

		opened.Window.CompletionList.ListBox.SelectedIndex = 2;

		opened.Press(Key.Up, PhysicalKey.ArrowUp);

		Assert.AreEqual(1, opened.SelectedIndex);
	}

	[TestMethod]
	public void PageDownAndEnd_SelectTheLastItem_AndPageUpAndHomeSelectTheFirst()
	{
		using Opened opened = Open("one", "oak", "oats");

		opened.Press(Key.PageDown, PhysicalKey.PageDown);
		Assert.AreEqual(2, opened.SelectedIndex);

		opened.Press(Key.PageUp, PhysicalKey.PageUp);
		Assert.AreEqual(0, opened.SelectedIndex);

		opened.Press(Key.End, PhysicalKey.End);
		Assert.AreEqual(2, opened.SelectedIndex);

		opened.Press(Key.Home, PhysicalKey.Home);
		Assert.AreEqual(0, opened.SelectedIndex);
	}

	[TestMethod]
	public void Escape_ClosesTheWindow_AndTheEditorNeverSeesTheKey()
	{
		using Opened opened = Open("one", "oak");

		opened.Press(Key.Escape, PhysicalKey.Escape);

		Assert.IsFalse(opened.Window.IsOpen);
	}

	[TestMethod]
	public void ClosedWindow_LeavesDownToTheEditor()
	{
		using Opened opened = Open("one", "oak");

		opened.Session.Completion.Dismiss();
		opened.Press(Key.Down, PhysicalKey.ArrowDown);

		Assert.AreEqual(2, opened.Editor.CaretOffset, "A closed window leaves Down to the editor, which moves its caret to the next line.");
	}

	[TestMethod]
	public void Down_InAListThatTheEngineDoesNotFilter_MovesTheSelectionThroughEveryItem()
	{
		// The list keeps the items that the kernel kept, so the engine never swaps its own filtered list in, and the list box has to be given the items.
		using Opened opened = Open(["one", "oak", "oats"], new CompletionPresentationOptions { FiltersList = false });

		Assert.AreEqual(3, opened.Window.CompletionList.ListBox.ItemCount);

		opened.Press(Key.Down, PhysicalKey.ArrowDown);
		opened.Press(Key.Down, PhysicalKey.ArrowDown);

		Assert.AreEqual(2, opened.SelectedIndex);
	}

	private static Opened Open(params string[] itemTexts) => Open(itemTexts, presentation: null);

	private static Opened Open(string[] itemTexts, CompletionPresentationOptions? presentation)
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("o\nb");
		CompletionSession session = CreateController(editor, presentation: presentation);

		editor.TextArea.Focus();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(session.Completion.OpenOrRefresh([.. itemTexts.Select(text => CreateItem(text))], TextRange.FromBounds(0, 1)));

		DispatcherTestHelpers.PumpUntilIdle();

		CompletionPopup window =
			session.Completion.WindowPresenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

		return new Opened(editor, hostWindow, session, window);
	}

	/// <summary>
	/// A hosted editor with an open completion window, which disposes the session before the window that hosts it.
	/// </summary>
	private sealed class Opened(TextEditor editor, HostWindow hostWindow, CompletionSession session, CompletionPopup window) : IDisposable
	{
		public TextEditor Editor { get; } = editor;

		public CompletionSession Session { get; } = session;

		public CompletionPopup Window { get; } = window;

		public int SelectedIndex => Window.CompletionList.ListBox.SelectedIndex;

		public void Press(Key key, PhysicalKey physicalKey)
		{
			hostWindow.KeyPress(key, modifiers: RawInputModifiers.None, physicalKey, keySymbol: null);
			DispatcherTestHelpers.PumpUntilIdle();
		}

		public void Dispose()
		{
			Session.Dispose();
			hostWindow.Dispose();
		}
	}
}
