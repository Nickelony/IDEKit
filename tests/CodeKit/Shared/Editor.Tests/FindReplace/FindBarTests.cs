using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the find bar over a hosted editor: the moves between matches, the selection scope and the replacements.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class FindBarTests
{
	private static (TextEditor Editor, FindBar Bar, HostWindow HostWindow) Show(string text, string find, bool matchCase = false)
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(text);
		var bar = new FindBar(editor);

		bar.Open(showReplace: true);
		bar.Query = new FindQuery(find, matchCase);

		return (editor, bar, hostWindow);
	}

	[TestMethod]
	public void Open_WithOneLineSelected_TakesItAsTheQueryAndSelectsTheMatchFromThere()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("foo bar foo");
		using HostWindow _ = hostWindow;

		var bar = new FindBar(editor);

		editor.Select(8, 3);
		bar.Open(showReplace: false);

		Assert.AreEqual("foo", bar.Query.Text);
		Assert.IsTrue(bar.IsOpen);
		Assert.AreEqual(1, bar.Controller.CurrentIndex);
	}

	[TestMethod]
	public void Open_WithSeveralLinesSelected_LimitsTheSearchToThem()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a\na\na\na");
		using HostWindow _ = hostWindow;

		var bar = new FindBar(editor);

		bar.Query = new FindQuery("a");
		editor.Select(2, 3);
		bar.Open(showReplace: false);

		Assert.IsTrue(bar.LimitsToSelection);
		Assert.AreEqual("a", bar.Query.Text);
		Assert.AreSequenceEqual([new TextRange(2, 1), new TextRange(4, 1)], bar.Controller.Matches);
	}

	[TestMethod]
	public void FindNext_SelectsTheNextMatchAndWrapsToTheFirst()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("a b a b a", "a");
		using HostWindow _ = hostWindow;

		editor.Select(0, 0);

		Assert.IsTrue(bar.FindNext());
		Assert.AreEqual((0, 1), (editor.SelectionStart, editor.SelectionLength));

		bar.FindNext();
		bar.FindNext();
		bar.FindNext();

		Assert.AreEqual((0, 1), (editor.SelectionStart, editor.SelectionLength));
		Assert.AreEqual(0, bar.Controller.CurrentIndex);
	}

	[TestMethod]
	public void FindPrevious_WrapsFromTheFirstMatchToTheLast()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("a b a b a", "a");
		using HostWindow _ = hostWindow;

		editor.Select(0, 1);

		Assert.IsTrue(bar.FindPrevious());
		Assert.AreEqual((8, 1), (editor.SelectionStart, editor.SelectionLength));
	}

	[TestMethod]
	public void FindNext_WithNoMatch_ReturnsFalseAndKeepsTheSelection()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("abc", "x");
		using HostWindow _ = hostWindow;

		editor.Select(1, 1);

		Assert.IsFalse(bar.FindNext());
		Assert.AreEqual((1, 1), (editor.SelectionStart, editor.SelectionLength));
	}

	[TestMethod]
	public void FindNext_WithAMalformedPattern_ReportsTheFailureOnTheController()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("abc", "x");
		using HostWindow _ = hostWindow;

		bar.Query = new FindQuery("(", UseRegex: true);

		Assert.IsFalse(bar.FindNext());
		Assert.AreEqual(FindFailureKind.InvalidPattern, bar.Controller.FailureKind);
		Assert.AreEqual("abc", editor.Text);
	}

	[TestMethod]
	public void LimitsToSelection_FindsInsideTheSelectionOnlyAndWrapsInsideIt()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("a a a a a", "a");
		using HostWindow _ = hostWindow;

		editor.Select(2, 5);
		bar.LimitsToSelection = true;

		Assert.AreSequenceEqual([new TextRange(2, 1), new TextRange(4, 1), new TextRange(6, 1)], bar.Controller.Matches);

		editor.Select(6, 1);
		bar.FindNext();

		Assert.AreEqual((2, 1), (editor.SelectionStart, editor.SelectionLength));
	}

	[TestMethod]
	public void LimitsToSelection_FollowsEditsMadeBeforeTheSelection()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("a a a a", "a");
		using HostWindow _ = hostWindow;

		editor.Select(4, 3);
		bar.LimitsToSelection = true;
		editor.Document.Insert(0, "xx");
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(new TextRange(6, 1), bar.Controller.Matches[0]);
		Assert.HasCount(2, bar.Controller.Matches);
	}

	[TestMethod]
	[DataRow("foo\nfoo\nfoo\n")]
	[DataRow("foo\r\nfoo\r\nfoo\r\n")]
	public void Query_RegexLineAnchors_MatchAtEachLine(string text)
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(text);
		using HostWindow _ = hostWindow;

		var bar = new FindBar(editor);

		bar.Open(showReplace: false);
		bar.Query = new FindQuery("^foo", UseRegex: true);

		Assert.HasCount(3, bar.Controller.Matches);

		bar.Query = new FindQuery("foo$", UseRegex: true);

		Assert.HasCount(3, bar.Controller.Matches);
	}

	[TestMethod]
	public void TextChange_WithNoQueryTyped_ReadsNoTextUntilAQueryNeedsIt()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("abc");
		using HostWindow _ = hostWindow;

		var bar = new FindBar(editor);

		bar.Open(showReplace: false);
		editor.Document.Insert(3, "d");
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual("abc", bar.Controller.Text, "With nothing to find, an edit does not copy the text of the document.");

		bar.Query = new FindQuery("d");

		Assert.AreEqual("abcd", bar.Controller.Text);
		Assert.HasCount(1, bar.Controller.Matches);
	}

	[TestMethod]
	public void Open_WithTheReplaceRow_OverAReadOnlyEditor_ShowsTheFindRowOnly()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a x a");
		using HostWindow _ = hostWindow;

		editor.IsReadOnly = true;

		var bar = new FindBar(editor);

		bar.Open(showReplace: true);

		Assert.IsTrue(bar.IsOpen);
		Assert.IsFalse(bar.IsReplaceVisible, "A read-only editor takes no replace row, whichever way the bar was opened.");

		bar.Open(showReplace: true);

		Assert.IsFalse(bar.IsReplaceVisible);
	}

	[TestMethod]
	public void TheReplaceRowOfAnOpenBar_IsHiddenByTheNextOpenOnceTheEditorIsReadOnly()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("a x a x", "a");
		using HostWindow _ = hostWindow;

		Assert.IsTrue(bar.IsReplaceVisible);

		editor.IsReadOnly = true;
		editor.Select(0, 1);

		// The open that shows the row again hides it instead, while the editor is read-only.
		bar.Open(showReplace: true);

		Assert.IsFalse(bar.IsReplaceVisible);
	}

	[TestMethod]
	public void ThePublicReplaceMembers_KeepWritingOverAReadOnlyEditor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a x a x\nend");
		using HostWindow _ = hostWindow;

		editor.IsReadOnly = true;

		var bar = new FindBar(editor);

		bar.Open(showReplace: true);
		bar.Query = new FindQuery("a");
		bar.ReplaceText = "bb";

		// The read-only state blocks the user's path, and a call of the host is the host's own decision, as the engine's document API is.
		Assert.IsTrue(bar.ReplaceCurrent());
		Assert.AreEqual("bb x a x\nend", editor.Text);
		Assert.AreEqual(1, bar.ReplaceAll());
		Assert.AreEqual("bb x bb x\nend", editor.Text);
	}

	[TestMethod]
	public async Task ThePublicAsyncReplaceMembers_KeepWritingOverAReadOnlyEditor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("a x a");
		using HostWindow _ = hostWindow;

		editor.IsReadOnly = true;

		var bar = new FindBar(editor);

		bar.Open(showReplace: false);
		bar.Query = new FindQuery("a");
		bar.ReplaceText = "c";

		Assert.IsTrue(await bar.ReplaceCurrentAsync());
		Assert.AreEqual(1, await bar.ReplaceAllAsync());
		Assert.AreEqual("c x c", editor.Text);
	}

	[TestMethod]
	public void ReplaceAll_ReplacesEveryMatchInOneUndoStepAndKeepsAnAnchor()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("a x a x\nend", "a");
		using HostWindow _ = hostWindow;

		TextAnchor anchor = editor.Document.CreateAnchor(editor.Text.IndexOf("end", StringComparison.Ordinal));
		bar.ReplaceText = "bbb";

		Assert.AreEqual(2, bar.ReplaceAll());
		Assert.AreEqual("bbb x bbb x\nend", editor.Text);
		Assert.AreEqual(editor.Text.IndexOf("end", StringComparison.Ordinal), anchor.Offset);

		editor.Undo();

		Assert.AreEqual("a x a x\nend", editor.Text);
		Assert.AreEqual(editor.Text.IndexOf("end", StringComparison.Ordinal), anchor.Offset);
	}

	[TestMethod]
	public void ReplaceAll_InsideTheSelectionScope_LeavesTheOtherMatches()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("a a a", "a");
		using HostWindow _ = hostWindow;

		editor.Select(2, 3);

		bar.LimitsToSelection = true;
		bar.ReplaceText = "b";

		Assert.AreEqual(2, bar.ReplaceAll());
		Assert.AreEqual("a b b", editor.Text);
	}

	[TestMethod]
	public void ReplaceAll_WithPreserveCase_FollowsTheCaseOfEachMatch()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("foo Foo FOO", "foo");
		using HostWindow _ = hostWindow;

		bar.ReplaceText = "bar";
		bar.PreserveCase = true;

		bar.ReplaceAll();

		Assert.AreEqual("bar Bar BAR", editor.Text);
	}

	[TestMethod]
	public void ReplaceCurrent_ReplacesTheSelectedMatchAndSelectsTheNext()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("a-a-a", "a");
		using HostWindow _ = hostWindow;

		editor.Select(0, 1);
		bar.ReplaceText = "xyz";

		Assert.IsTrue(bar.ReplaceCurrent());
		Assert.AreEqual("xyz-a-a", editor.Text);
		Assert.AreEqual((4, 1), (editor.SelectionStart, editor.SelectionLength));
	}

	[TestMethod]
	public void ReplaceCurrent_WithNoMatchSelected_SelectsTheNextMatchWithoutEditing()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("a-a", "a");
		using HostWindow _ = hostWindow;

		editor.Select(1, 0);
		bar.ReplaceText = "x";

		Assert.IsFalse(bar.ReplaceCurrent());
		Assert.AreEqual("a-a", editor.Text);
		Assert.AreEqual((2, 1), (editor.SelectionStart, editor.SelectionLength));
	}

	[TestMethod]
	public void Close_HidesTheBarAndClearsTheMatches()
	{
		(TextEditor _, FindBar bar, HostWindow hostWindow) = Show("a a", "a");
		using HostWindow _ = hostWindow;

		Assert.HasCount(2, bar.Controller.Matches);

		bar.Close();

		Assert.IsFalse(bar.IsOpen);
		Assert.IsEmpty(bar.Controller.Matches);
		Assert.AreEqual("a", bar.Query.Text);
	}

	[TestMethod]
	public void Replacing_UpdatesTheMatchListAfterTheDocumentChanged()
	{
		(TextEditor editor, FindBar bar, HostWindow hostWindow) = Show("a a", "a");
		using HostWindow _ = hostWindow;

		editor.Document.Insert(0, "a ");
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.HasCount(3, bar.Controller.Matches);
	}
}
