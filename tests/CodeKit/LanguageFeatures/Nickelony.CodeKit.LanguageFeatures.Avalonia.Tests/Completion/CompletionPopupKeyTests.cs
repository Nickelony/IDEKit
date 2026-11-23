using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>
/// Covers the keys that an open completion popup takes from the text area, sent through the key pipeline
/// of the headless platform: the platform raises the routed key event on the focused element, as it does for a person
/// at the keyboard.
/// </summary>
[AvaloniaTestClass]
public sealed class CompletionPopupKeyTests
{
	[TestMethod]
	public void Down_MovesTheSelectionToTheNextItem_AndTheEditorNeverSeesTheKey()
	{
		using Opened opened = Open("one", "oak", "oats");

		Assert.AreEqual(0, opened.SelectedIndex, "The popup opens with the best match selected.");

		opened.Press(Key.Down, PhysicalKey.ArrowDown);
		opened.Press(Key.Down, PhysicalKey.ArrowDown);

		Assert.AreEqual(2, opened.SelectedIndex);
		Assert.AreEqual(0, opened.Editor.CaretOffset, "The text area must not move its caret for a key that the list consumed.");
	}

	[TestMethod]
	public void Up_MovesTheSelectionToThePreviousItem()
	{
		using Opened opened = Open("one", "oak", "oats");

		opened.Popup.CompletionList.ListBox.SelectedIndex = 2;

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
	[DataRow(Key.Enter, PhysicalKey.Enter)]
	[DataRow(Key.Tab, PhysicalKey.Tab)]
	public void InsertionKey_BeforeThePostedInitialSelection_InsertsTheBestMatch(Key key, PhysicalKey physicalKey)
	{
		using Opened opened = Open(["one", "oak", "oats"], presentation: null, pumpInitialSelection: false);

		// The initial selection is posted after the popup opens, so the key arrives before the list has selected its best match.
		Assert.AreEqual(-1, opened.SelectedIndex);

		Assert.IsTrue(opened.Raise(key, physicalKey));

		Assert.AreEqual("one\nb", opened.Editor.Text);
		Assert.IsFalse(opened.Popup.IsOpen);
	}

	[TestMethod]
	[DataRow(Key.Enter, PhysicalKey.Enter)]
	[DataRow(Key.Tab, PhysicalKey.Tab)]
	public void InsertionKey_BeforeThePostedInitialSelection_InsertsTheBestMatchWhenItIsNotTheFirstItem(Key key, PhysicalKey physicalKey)
	{
		// The first item holds the typed word in the middle, and the second starts with it, which the list ranks higher.
		using Opened opened = Open(["aprint", "print"], presentation: null, pumpInitialSelection: false, word: "pri");

		Assert.IsTrue(opened.Raise(key, physicalKey));

		Assert.AreEqual("print\nb", opened.Editor.Text);
	}

	[TestMethod]
	[DataRow("o", new[] { "one", "oak", "oats" })]
	[DataRow("pri", new[] { "aprint", "print", "Print", "PRINT", "printf" })]
	[DataRow("Pri", new[] { "print", "aPrint", "Print", "PRINT" })]
	[DataRow("print", new[] { "Print", "printf", "print", "PRINT" })]
	[DataRow("sw", new[] { "StopWatch", "SwitchStatement", "swap", "sw", "Sw" })]
	[DataRow("PL", new[] { "PrintLine", "pl", "Plural", "xPL" })]
	[DataRow("x", new[] { "XmlNode", "ax", "xnode", "X" })]
	[DataRow("ab", new[] { "cab", "Cab", "AlphaBeta", "abc", "ABc" })]
	[DataRow("TIL", new[] { "TextInputLine", "til", "Tilde", "xtil" })]
	public void InsertionKey_BeforeThePostedInitialSelection_InsertsWhatTheListSelectsOnceItsJobRuns(string word, string[] itemTexts)
	{
		string expected;

		using (Opened pumped = Open(itemTexts, presentation: null, pumpInitialSelection: true, word))
		{
			Assert.IsNotNull(pumped.Popup.CompletionList.SelectedItem, "The list selects a best match for the word.");
			expected = pumped.Popup.CompletionList.SelectedItem.Text;
		}

		using Opened opened = Open(itemTexts, presentation: null, pumpInitialSelection: false, word);

		Assert.IsTrue(opened.Raise(Key.Enter, PhysicalKey.Enter));

		Assert.AreEqual(expected + "\nb", opened.Editor.Text);
	}

	[TestMethod]
	[DataRow("pri", new[] { "print", "printf" }, new[] { 0.0, 5.0 })]
	[DataRow("pri", new[] { "printf", "print" }, new[] { 5.0, 0.0 })]
	[DataRow("pri", new[] { "print", "printf", "prime" }, new[] { 1.0, 3.0, 3.0 })]
	[DataRow("pri", new[] { "aprint", "print" }, new[] { 9.0, 0.0 })]
	[DataRow("pri", new[] { "Print", "print" }, new[] { 9.0, 0.0 })]
	[DataRow("PL", new[] { "PrintLine", "pl", "Plural" }, new[] { 0.0, 0.0, 2.0 })]
	[DataRow("x", new[] { "xa", "xb", "xc" }, new[] { -1.0, -2.0, -3.0 })]
	public void InsertionKey_BeforeThePostedInitialSelection_InsertsWhatTheListSelectsAmongItemsOfDifferentPriorities(
		string word,
		string[] itemTexts,
		double[] priorities
	)
	{
		string expected;

		using (Opened pumped = Open(itemTexts, presentation: null, pumpInitialSelection: true, word, priorities))
		{
			Assert.IsNotNull(pumped.Popup.CompletionList.SelectedItem, "The list selects a best match for the word.");
			expected = pumped.Popup.CompletionList.SelectedItem.Text;
		}

		using Opened opened = Open(itemTexts, presentation: null, pumpInitialSelection: false, word, priorities);

		Assert.IsTrue(opened.Raise(Key.Enter, PhysicalKey.Enter));

		Assert.AreEqual(expected + "\nb", opened.Editor.Text);
	}

	[TestMethod]
	[DataRow(Key.Enter, PhysicalKey.Enter)]
	[DataRow(Key.Tab, PhysicalKey.Tab)]
	public void InsertionKey_BeforeThePostedInitialSelection_RunsNoOtherQueuedJob(Key key, PhysicalKey physicalKey)
	{
		using Opened opened = Open(["one", "oak", "oats"], presentation: null, pumpInitialSelection: false);

		bool otherJobRan = false;

		Dispatcher.UIThread.Post(() => otherJobRan = true, DispatcherPriority.Loaded);

		Assert.IsTrue(opened.Raise(key, physicalKey));

		Assert.IsFalse(otherJobRan, "The key handler must not run the queued work of the dispatcher.");
		Assert.AreEqual("one\nb", opened.Editor.Text);
	}

	[TestMethod]
	[DataRow(Key.Enter, PhysicalKey.Enter)]
	[DataRow(Key.Tab, PhysicalKey.Tab)]
	public void InsertionKey_WithNothingToCommit_ClosesThePopupAndLeavesTheKeyToTheEditor(Key key, PhysicalKey physicalKey)
	{
		// No item matches the replaced word, so the list has nothing to commit.
		using Opened opened = Open(["zeta"], presentation: null, pumpInitialSelection: false);

		_ = opened.Raise(key, physicalKey);

		Assert.IsFalse(opened.Popup.IsOpen);
		Assert.AreEqual(key == Key.Tab ? "\to\nb" : "\no\nb", opened.Editor.Text, "The editor acts on the key as it does without a popup.");
	}

	[TestMethod]
	public void Escape_ClosesThePopup_AndTheEditorNeverSeesTheKey()
	{
		using Opened opened = Open("one", "oak");

		opened.Press(Key.Escape, PhysicalKey.Escape);

		Assert.IsFalse(opened.Popup.IsOpen);
	}

	[TestMethod]
	public void ClosedPopup_LeavesDownToTheEditor()
	{
		using Opened opened = Open("one", "oak");

		opened.Session.Completion.Dismiss();
		opened.Press(Key.Down, PhysicalKey.ArrowDown);

		Assert.AreEqual(2, opened.Editor.CaretOffset, "A closed popup leaves Down to the editor, which moves its caret to the next line.");
	}

	[TestMethod]
	public void Down_InAListThatTheEngineDoesNotFilter_MovesTheSelectionThroughEveryItem()
	{
		// The list keeps the items that the kernel kept, so the engine never swaps its own filtered list in, and the list box has to be given the items.
		using Opened opened = Open(["one", "oak", "oats"], new CompletionPresentationOptions { FiltersList = false });

		Assert.AreEqual(3, opened.Popup.CompletionList.ListBox.ItemCount);

		opened.Press(Key.Down, PhysicalKey.ArrowDown);
		opened.Press(Key.Down, PhysicalKey.ArrowDown);

		Assert.AreEqual(2, opened.SelectedIndex);
	}

	private static Opened Open(params string[] itemTexts) => Open(itemTexts, presentation: null);

	private static Opened Open(
		string[] itemTexts,
		CompletionPresentationOptions? presentation,
		bool pumpInitialSelection = true,
		string word = "o",
		double[]? priorities = null
	)
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(word + "\nb");
		CompletionSession session = CreateController(editor, presentation: presentation);

		editor.TextArea.Focus();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(session.Completion.OpenOrRefresh([.. itemTexts.Select((text, index) => CreateItem(text, priority: priorities?[index] ?? 0.0))], TextRange.FromBounds(0, word.Length)));

		if (pumpInitialSelection)
			DispatcherTestHelpers.PumpUntilIdle();

		CompletionPopup popup =
			session.Completion.PopupPresenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

		return new Opened(editor, hostWindow, session, popup);
	}

	/// <summary>
	/// A hosted editor with an open completion popup, which disposes the session before the window that hosts it.
	/// </summary>
	private sealed class Opened(TextEditor editor, HostWindow hostWindow, CompletionSession session, CompletionPopup popup) : IDisposable
	{
		public TextEditor Editor { get; } = editor;

		public CompletionSession Session { get; } = session;

		public CompletionPopup Popup { get; } = popup;

		public int SelectedIndex => Popup.CompletionList.ListBox.SelectedIndex;

		public void Press(Key key, PhysicalKey physicalKey)
		{
			hostWindow.KeyPress(key, modifiers: RawInputModifiers.None, physicalKey, keySymbol: null);
			DispatcherTestHelpers.PumpUntilIdle();
		}

		// Raises the key on the text area at once, which the key pipeline of the headless platform does not: it runs the posted work first.
		public bool Raise(Key key, PhysicalKey physicalKey)
		{
			var args = new KeyEventArgs
			{
				RoutedEvent = InputElement.KeyDownEvent,
				Key = key,
				PhysicalKey = physicalKey,
				Source = Editor.TextArea,
			};

			Editor.TextArea.RaiseEvent(args);

			return args.Handled;
		}

		public void Dispose()
		{
			Session.Dispose();
			hostWindow.Dispose();
		}
	}
}
