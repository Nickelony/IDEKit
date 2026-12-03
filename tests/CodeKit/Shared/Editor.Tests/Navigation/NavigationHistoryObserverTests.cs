#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Navigation;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.Editor.Wpf.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the observer in its binding: the caret moves and the document changes that reach the history, the focus rule,
/// the observed document and the end of the observation. The focus is a flag of the test, because a headless run holds
/// no keyboard focus.
/// </summary>
[STATestClass]
public sealed class NavigationHistoryObserverTests
{
	// Every line is seven characters and a line feed.
	private static readonly string s_text = string.Join('\n', Enumerable.Range(0, 100).Select(line => $"line {line:00}"));

	private static readonly DocumentUri s_documentUri = DocumentUri.FromLocalPath(
		System.IO.Path.Combine(System.IO.Path.GetTempPath(), "observed.lua")
	);

	private static int OffsetOf(int line) => line * 8;

	private sealed class Session
	{
		internal Session(bool focused = true)
		{
			Focused = focused;
			Editor = TestHost.CreateEditor(s_text);
			Observer = new NavigationHistoryObserver(Editor, documentUri: s_documentUri, History, hasFocus: () => Focused);
		}

		internal bool Focused { get; set; }

		internal TextEditor Editor { get; }

		internal NavigationHistory History { get; } = new();

		internal NavigationHistoryObserver Observer { get; }

		/// <summary>
		/// Moves the caret to three lines in turn, so the history holds the first two and the caret stands
		/// at the third.
		/// </summary>
		internal void WalkTheCaret()
		{
			Editor.CaretOffset = OffsetOf(10);
			Editor.CaretOffset = OffsetOf(50);
			Editor.CaretOffset = OffsetOf(90);
		}

		internal NavigationLocation? GoBack()
		{
			using NavigationStep? step = History.BeginBack(Observer.CaptureLocation());
			return step?.Target;
		}
	}

	[TestMethod]
	public void Constructor_NullArguments_Throw()
	{
		TextEditor editor = TestHost.CreateEditor(s_text);
		var history = new NavigationHistory();

		Assert.ThrowsExactly<ArgumentNullException>(() => new NavigationHistoryObserver(null!, s_documentUri, history));
		Assert.ThrowsExactly<ArgumentNullException>(() => new NavigationHistoryObserver(editor, null!, history));
		Assert.ThrowsExactly<ArgumentNullException>(() => new NavigationHistoryObserver(editor, s_documentUri, null!));
	}

	[TestMethod]
	public void CaretMoves_WhileFocused_ReachTheHistory()
	{
		var session = new Session();

		session.WalkTheCaret();

		Assert.AreEqual(OffsetOf(50), session.GoBack()?.CaretOffset);
		Assert.AreEqual(s_documentUri, session.GoBack()?.DocumentUri);
	}

	[TestMethod]
	public void CaretMoves_WhileNotFocused_AreNoNavigation()
	{
		var session = new Session(focused: false);

		session.WalkTheCaret();

		Assert.IsFalse(session.History.CanGoBack);
	}

	[TestMethod]
	public void TextChanges_MoveThePlacesOfTheHistory()
	{
		var session = new Session();

		session.WalkTheCaret();
		session.Editor.Document.Insert(0, "abc");

		Assert.AreEqual(OffsetOf(50) + 3, session.GoBack()?.CaretOffset);
		Assert.IsFalse(session.History.CanGoForward);
	}

	[TestMethod]
	public void TextChanges_SeveralChangesOfOneUpdateMoveThePlacesInOrder()
	{
		var session = new Session();

		session.WalkTheCaret();

		// Two changes above the place in one update: the second addresses the text the first left.
		session.Editor.Document.BeginUpdate();
		session.Editor.Document.Insert(0, "abc");
		session.Editor.Document.Remove(10, 2);
		session.Editor.Document.EndUpdate();

		Assert.AreEqual(OffsetOf(50) + 1, session.GoBack()?.CaretOffset);
	}

	[TestMethod]
	public void HandleActivated_ReportsTheCaretWhetherOrNotTheEditorHoldsTheFocus()
	{
		var session = new Session(focused: false);
		var other = DocumentUri.FromLocalPath(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "other.lua"));

		session.History.Observe(
			new NavigationLocation(DocumentUri: other, CaretOffset: 0, Selection: default, PreferredLineNumber: null),
			new StringTextSnapshot("text")
		);

		session.Editor.CaretOffset = OffsetOf(30);

		Assert.IsFalse(session.History.CanGoBack, "A caret move of an editor without the focus is no navigation.");

		session.Observer.HandleActivated();

		// The person chose the tab of the editor, so the place they left in the other document is a place to go back to.
		Assert.IsTrue(session.History.CanGoBack);
		Assert.AreEqual(other, session.GoBack()?.DocumentUri);
	}

	[TestMethod]
	public void TextChanges_WhileFocused_AreRecordedAsEditPlaces()
	{
		var session = new Session();

		session.Editor.Document.Insert(OffsetOf(30), "x");

		Assert.IsTrue(session.History.CanGoToPreviousEdit);

		using NavigationStep? step = session.History.BeginPreviousEdit(session.Observer.CaptureLocation(), new StringTextSnapshot(session.Editor.Text));

		Assert.AreEqual(OffsetOf(30) + 1, step?.Target?.CaretOffset);
	}

	[TestMethod]
	public void TextChanges_WhileNotFocused_MoveThePlacesButRecordNoEdit()
	{
		var session = new Session();

		session.WalkTheCaret();

		session.Focused = false;
		session.Editor.Document.Insert(0, "abc");
		session.Focused = true;

		Assert.IsFalse(session.History.CanGoToPreviousEdit);
		Assert.AreEqual(OffsetOf(50) + 3, session.GoBack()?.CaretOffset);
	}

	[TestMethod]
	public void ReportTextChanges_False_LeavesTheTextToAnotherObserver()
	{
		var session = new Session();

		session.Observer.ReportTextChanges = false;
		session.WalkTheCaret();
		session.Editor.Document.Insert(OffsetOf(5), "abc");

		Assert.IsFalse(session.History.CanGoToPreviousEdit);

		// The history was not told of the insertion above the place, so the place still holds its first offset.
		Assert.AreEqual(OffsetOf(50), session.GoBack()?.CaretOffset);
	}

	[TestMethod]
	public void AnotherDocumentInTheEditor_EndsTheObservationOfTheOldOne()
	{
		var session = new Session();
		TextDocument old = session.Editor.Document;

		session.WalkTheCaret();
		session.Editor.Document = new TextDocument(s_text);

		old.Insert(0, "abc");

		// The observer left the old document, so a change of it moves nothing.
		Assert.IsFalse(session.History.CanGoToPreviousEdit);

		session.Editor.Document.Insert(0, "abc");

		Assert.IsTrue(session.History.CanGoToPreviousEdit);
	}

	[TestMethod]
	public void AnEditorWithoutADocument_StartsObservingWhenItGetsOne()
	{
		var history = new NavigationHistory();
		var editor = new TextEditor { Document = null };

		using var observer = new NavigationHistoryObserver(editor, documentUri: s_documentUri, history, hasFocus: () => true);

		editor.Document = new TextDocument(s_text);
		editor.Document.Insert(OffsetOf(20), "x");

		Assert.IsTrue(history.CanGoToPreviousEdit);
	}

	[TestMethod]
	public void Dispose_StopsReportingAndIsIdempotent()
	{
		var session = new Session();

		session.Observer.Dispose();
		session.Observer.Dispose();

		session.WalkTheCaret();
		session.Editor.Document.Insert(OffsetOf(20), "x");

		Assert.IsFalse(session.History.CanGoBack);
		Assert.IsFalse(session.History.CanGoToPreviousEdit);
	}

	[TestMethod]
	public void CaptureLocation_ReadsTheCaretAndTheSelection()
	{
		var session = new Session();

		session.Editor.Select(OffsetOf(3) + 2, 4);

		NavigationLocation location = session.Observer.CaptureLocation();

		Assert.AreEqual(s_documentUri, location.DocumentUri);
		Assert.AreEqual(new TextRange(OffsetOf(3) + 2, 4), location.Selection);
		Assert.AreEqual(OffsetOf(3) + 6, location.CaretOffset);
		Assert.IsNull(location.PreferredLineNumber);
	}

	[TestMethod]
	public void CaptureLocation_WithoutASelection_IsACaret()
	{
		var session = new Session();

		session.Editor.CaretOffset = OffsetOf(7);

		Assert.AreEqual(new TextRange(OffsetOf(7), 0), session.Observer.CaptureLocation().Selection);
	}

	[TestMethod]
	public void TheObserver_AttachesItsHistoryToTheEditor_UntilItIsDisposed()
	{
		var session = new Session();
		CodeEditor editor = session.Editor.GetCodeEditor();

		using (NavigationStep? jump = editor.BeginJump(s_documentUri))
		{
			Assert.IsNotNull(jump);
			jump.Complete();
		}

		Assert.IsTrue(session.History.CanGoBack);

		session.Observer.Dispose();

		Assert.IsNull(editor.BeginJump(s_documentUri));
	}

	[TestMethod]
	public void DocumentUri_AfterARename_NamesTheDocumentOfTheNextReport()
	{
		var session = new Session();
		var renamed = DocumentUri.FromLocalPath(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "renamed.lua"));

		session.History.HandleDocumentRenamed(s_documentUri, renamed);
		session.Observer.DocumentUri = renamed;

		session.WalkTheCaret();

		Assert.AreEqual(renamed, session.GoBack()?.DocumentUri);
		Assert.AreEqual(renamed, session.Observer.DocumentUri);
		Assert.ThrowsExactly<ArgumentNullException>(() => session.Observer.DocumentUri = null!);
	}
}
