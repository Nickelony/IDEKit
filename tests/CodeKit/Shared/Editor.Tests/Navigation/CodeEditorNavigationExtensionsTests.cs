using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Identifiers;
using static Nickelony.CodeKit.Editor.Avalonia.Tests.DocumentTestHelpers;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Identifiers;
using static Nickelony.CodeKit.Editor.Wpf.Tests.DocumentTestHelpers;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CodeEditorNavigationExtensionsTests
{
	private static CodeEditor CreateEditorWithoutDocument() => new TextEditor { Document = null }.GetCodeEditor();

	[TestMethod]
	public void GetWordFromOffset_OffsetInsideWord_ReturnsWord()
	{
		TextEditor editor = TestHost.CreateEditor("one two three");
		Assert.AreEqual("two", editor.GetCodeEditor().GetWordFromOffset(5));
	}

	[TestMethod]
	public void GetWordFromOffset_OffsetInsideFirstWord_ReturnsFirstWord()
	{
		TextEditor editor = TestHost.CreateEditor("one two three");
		Assert.AreEqual("one", editor.GetCodeEditor().GetWordFromOffset(1));
	}

	[TestMethod]
	public void GetWordFromOffset_CustomPolicy_UsesTheSuppliedCharacterRules()
	{
		TextEditor editor = TestHost.CreateEditor("a-b");

		var policy = IdentifierCharacterPolicy.Create(static character => char.IsLetterOrDigit(character) || character == '-');

		// The custom policy treats the hyphen as a word character, so the whole token is returned
		// where the default policy would stop at the separator.
		Assert.AreEqual("a-b", editor.GetCodeEditor().GetWordFromOffset(2, policy));
		Assert.AreEqual("b", editor.GetCodeEditor().GetWordFromOffset(2));
	}

	[TestMethod]
	public void GetWordFromOffset_EmptyDocument_ReturnsNull()
	{
		TextEditor editor = TestHost.CreateEditor("");
		Assert.IsNull(editor.GetCodeEditor().GetWordFromOffset(0));
	}

	[TestMethod]
	public void CreateCaretLocation_LineAndColumnBeyondDocument_ClampsToLastLineEnd()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");

		NavigationLocation location = editor.GetCodeEditor().CreateCaretLocation(TestDocumentUris.Of("path.txt"), lineNumber: 99, column: 99);

		Assert.AreEqual(15, location.CaretOffset);
		Assert.AreEqual(new TextRange(15, 0), location.Selection);
		Assert.AreEqual(99, location.PreferredDocumentLine);
	}

	[TestMethod]
	public void CreateCaretLocation_ZeroBasedLineAndColumn_ClampsToFirstLineStart()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");

		NavigationLocation location = editor.GetCodeEditor().CreateCaretLocation(TestDocumentUris.Of("path.txt"), lineNumber: 0, column: 0);

		Assert.AreEqual(0, location.CaretOffset);
		Assert.AreEqual(new TextRange(0, 0), location.Selection);
		Assert.AreEqual(0, location.PreferredDocumentLine);
	}

	[TestMethod]
	public void CreateRangeLocation_ClampsEndpointsAndSpansLines()
	{
		TextEditor editor = TestHost.CreateEditor("aaaa\r\nbbbb\r\ncccc");

		NavigationLocation location = editor
			.GetCodeEditor()
			.CreateRangeLocation(documentUri: TestDocumentUris.Of("path.txt"), startLineNumber: 2, startColumn: 2, endLineNumber: 3, endColumn: 3);

		Assert.AreEqual(7, location.CaretOffset);
		Assert.AreEqual(new TextRange(7, 7), location.Selection);
		Assert.AreEqual(2, location.PreferredDocumentLine);
	}

	[TestMethod]
	public void CreateRangeLocation_ReversedEndpoints_ProducesEmptySelection()
	{
		TextEditor editor = TestHost.CreateEditor("aaaa\r\nbbbb\r\ncccc");

		NavigationLocation location = editor
			.GetCodeEditor()
			.CreateRangeLocation(documentUri: TestDocumentUris.Of("path.txt"), startLineNumber: 3, startColumn: 3, endLineNumber: 2, endColumn: 2);

		Assert.AreEqual(14, location.CaretOffset);
		Assert.AreEqual(new TextRange(14, 0), location.Selection);
	}

	[TestMethod]
	public void ApplyLocation_ClampsOutOfBoundsOffsets()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		var location = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("path.txt"),
			CaretOffset: 99,
			Selection: new TextRange(90, 50),
			PreferredDocumentLine: 99
		);

		editor.GetCodeEditor().ApplyLocation(location);

		Assert.AreEqual(15, editor.CaretOffset);
		Assert.AreEqual(15, editor.SelectionStart);
		Assert.AreEqual(0, editor.SelectionLength);
	}

	[TestMethod]
	public void ApplyLocation_SelectionWithCaretAtSelectionStart_KeepsCaretAtSelectionStart()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		var location = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("path.txt"),
			CaretOffset: 5,
			Selection: new TextRange(5, 3),
			PreferredDocumentLine: 2
		);

		editor.GetCodeEditor().ApplyLocation(location);

		// Let the engine's deferred selection validation run; the caret is inside the
		// selection, so the selection must survive.
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual("two", editor.SelectedText);
		Assert.AreEqual(5, editor.SelectionStart);
		Assert.AreEqual(3, editor.SelectionLength);
		Assert.AreEqual(5, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLocation_SelectionWithCaretAtSelectionEnd_KeepsCaretAtSelectionEnd()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		var location = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("path.txt"),
			CaretOffset: 8,
			Selection: new TextRange(5, 3),
			PreferredDocumentLine: 2
		);

		editor.GetCodeEditor().ApplyLocation(location);

		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual("two", editor.SelectedText);
		Assert.AreEqual(5, editor.SelectionStart);
		Assert.AreEqual(3, editor.SelectionLength);
		Assert.AreEqual(8, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLocation_CaretOutsideSelection_ClampsToNearestSelectionEdge()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		var location = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("path.txt"),
			CaretOffset: 99,
			Selection: new TextRange(5, 3),
			PreferredDocumentLine: 2
		);

		editor.GetCodeEditor().ApplyLocation(location);

		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		// The recorded caret is beyond the selection and clamps to its end.
		Assert.AreEqual("two", editor.SelectedText);
		Assert.AreEqual(8, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLocation_CollapsedSelection_UsesRecordedCaretOffset()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		var location = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("path.txt"),
			CaretOffset: 7,
			Selection: new TextRange(0, 0),
			PreferredDocumentLine: 2
		);

		editor.GetCodeEditor().ApplyLocation(location);

		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(7, editor.CaretOffset);
		Assert.AreEqual(7, editor.SelectionStart);
		Assert.AreEqual(0, editor.SelectionLength);
	}

	[TestMethod]
	public void ApplyLocation_OffsetsInsideCrLfTerminators_SnapToThePrecedingLineEnd()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		// Offsets 4 and 9 sit between the '\r' and the '\n' of the two terminators, where a later
		// insertion would split the pair; each snaps to the end of its preceding line.
		editor
			.GetCodeEditor()
			.ApplyLocation(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("path.txt"),
					CaretOffset: 4,
					Selection: new TextRange(4, 0),
					PreferredDocumentLine: null
				)
			);

		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(3, editor.CaretOffset);
		Assert.AreEqual(3, editor.SelectionStart);
		Assert.AreEqual(0, editor.SelectionLength);

		editor
			.GetCodeEditor()
			.ApplyLocation(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("path.txt"),
					CaretOffset: 9,
					Selection: new TextRange(9, 0),
					PreferredDocumentLine: null
				)
			);

		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(8, editor.CaretOffset);
		Assert.AreEqual(8, editor.SelectionStart);
		Assert.AreEqual(0, editor.SelectionLength);
	}

	[TestMethod]
	public void ApplyLocation_RoundTripsCapturedReversedSelection()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		// The location records a reversed selection (the caret sits at the selection start); disturb the
		// editor and restore that location.
		var captured = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("path.txt"),
			CaretOffset: 5,
			Selection: new TextRange(5, 3),
			PreferredDocumentLine: 2
		);

		editor.Select(0, 0);
		editor.CaretOffset = 0;

		editor.GetCodeEditor().ApplyLocation(captured);

		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual("two", editor.SelectedText);
		Assert.AreEqual(5, editor.SelectionStart);
		Assert.AreEqual(3, editor.SelectionLength);
		Assert.AreEqual(5, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLocation_SelectionWithCaretInsideSelection_KeepsRecordedCaret()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		var location = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("path.txt"),
			CaretOffset: 6,
			Selection: new TextRange(5, 3),
			PreferredDocumentLine: 2
		);

		editor.GetCodeEditor().ApplyLocation(location);

		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		// A caret within the selection bounds is kept where it was recorded.
		Assert.AreEqual("two", editor.SelectedText);
		Assert.AreEqual(6, editor.CaretOffset);
	}

	[TestMethod]
	public void GetWordFromOffset_NegativeOffset_ClampsToDocumentStart()
	{
		TextEditor editor = TestHost.CreateEditor("alpha beta");

		Assert.AreEqual("alpha", editor.GetCodeEditor().GetWordFromOffset(2));
		Assert.AreEqual("alpha", editor.GetCodeEditor().GetWordFromOffset(0));
		Assert.AreEqual("alpha", editor.GetCodeEditor().GetWordFromOffset(-10));
	}

	[TestMethod]
	public void GetWordFromOffset_OffsetBeyondDocument_ClampsToDocumentEnd()
	{
		TextEditor editor = TestHost.CreateEditor("alpha beta");

		Assert.AreEqual("beta", editor.GetCodeEditor().GetWordFromOffset(8));
		Assert.AreEqual("beta", editor.GetCodeEditor().GetWordFromOffset(editor.Document.TextLength));
		Assert.AreEqual("beta", editor.GetCodeEditor().GetWordFromOffset(1000));
	}

	[TestMethod]
	public void GetWordFromOffset_OffsetOnSeparator_ReturnsNull()
	{
		TextEditor editor = TestHost.CreateEditor("foo(bar, baz);");

		Assert.AreEqual("bar", editor.GetCodeEditor().GetWordFromOffset(4));
		Assert.IsNull(editor.GetCodeEditor().GetWordFromOffset(3));
		Assert.IsNull(editor.GetCodeEditor().GetWordFromOffset(7));
		Assert.IsNull(editor.GetCodeEditor().GetWordFromOffset(8));
		Assert.IsNull(editor.GetCodeEditor().GetWordFromOffset(12));
		Assert.IsNull(editor.GetCodeEditor().GetWordFromOffset(13));
	}

	[TestMethod]
	public void GetWordFromOffset_OffsetInLeadingWhitespace_ReturnsNull()
	{
		TextEditor editor = TestHost.CreateEditor("  alpha");

		Assert.IsNull(editor.GetCodeEditor().GetWordFromOffset(0));
		Assert.IsNull(editor.GetCodeEditor().GetWordFromOffset(1));
		Assert.AreEqual("alpha", editor.GetCodeEditor().GetWordFromOffset(2));
	}

	[TestMethod]
	public void GetWordFromOffset_WordWithDigitsAndUnderscores_ReturnsWholeWord()
	{
		TextEditor editor = TestHost.CreateEditor("ident_1 v2");

		Assert.AreEqual("ident_1", editor.GetCodeEditor().GetWordFromOffset(1));
		Assert.AreEqual("ident_1", editor.GetCodeEditor().GetWordFromOffset(4));
		Assert.AreEqual("ident_1", editor.GetCodeEditor().GetWordFromOffset(6));
		Assert.AreEqual("v2", editor.GetCodeEditor().GetWordFromOffset(8));
		Assert.AreEqual("v2", editor.GetCodeEditor().GetWordFromOffset(editor.Document.TextLength));
		Assert.IsNull(editor.GetCodeEditor().GetWordFromOffset(7));
	}

	[TestMethod]
	public void GetWordFromOffset_RunStartingWithADigit_ReturnsTheWholeRun()
	{
		TextEditor editor = TestHost.CreateEditor("123abc");

		// The walk consults only the part-character rule, so a run that could not start an identifier
		// under most language rules is still returned as one word.
		Assert.AreEqual("123abc", editor.GetCodeEditor().GetWordFromOffset(0));
	}

	[TestMethod]
	public void GetWordFromOffset_OffsetAtDocumentEndAfterTerminator_ReturnsNull()
	{
		TextEditor editor = TestHost.CreateEditor("abc\n");

		// The probe lands on the trailing terminator, which cannot be part of a word.
		Assert.IsNull(editor.GetCodeEditor().GetWordFromOffset(editor.Document.TextLength));
	}

	[TestMethod]
	public void ApplyLocation_PreferredDocumentLineBeyondDocument_ClampsToDocumentEnd()
	{
		TextEditor editor = TestHost.CreateEditor(string.Join("\r\n", Enumerable.Repeat("line", 400)));
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		editor.ScrollToLine(1);
		editor.UpdateLayout();

		double initialVerticalOffset = editor.TextArea.TextView.VerticalOffset;

		// Premise: the clamped scroll target must start out of view for the assertion to mean anything.
		Assert.IsFalse(IsLineVisible(editor, 400), "Expected the last line to be outside the visible range.");

		// A preferred line beyond the document is clamped to the last line instead of throwing.
		editor
			.GetCodeEditor()
			.ApplyLocation(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("path.txt"),
					CaretOffset: 0,
					Selection: new TextRange(0, 0),
					PreferredDocumentLine: 9999
				),

				focus: EditorFocusMode.LeaveUnchanged
			);

		editor.UpdateLayout();

		Assert.IsGreaterThan(initialVerticalOffset, editor.TextArea.TextView.VerticalOffset);
		Assert.IsTrue(IsLineVisible(editor, 400), "Expected the clamped last line to be scrolled into view.");
	}

	[TestMethod]
	public void ApplyLocation_WithoutPreferredDocumentLine_ScrollsToTheSelectionStartLine()
	{
		TextEditor editor = TestHost.CreateEditor(string.Join("\r\n", Enumerable.Repeat("line", 400)));
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		editor.ScrollToLine(1);
		editor.UpdateLayout();

		double initialVerticalOffset = editor.TextArea.TextView.VerticalOffset;

		Assert.IsFalse(IsLineVisible(editor, 200), "Expected line 200 to be outside the visible range.");

		// Without a preferred line, the line of the selection start is the scroll target.
		int selectionStart = editor.Document.GetLineByNumber(200).Offset;

		editor
			.GetCodeEditor()
			.ApplyLocation(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("path.txt"),
					CaretOffset: selectionStart,
					Selection: new TextRange(selectionStart, 0),
					PreferredDocumentLine: null
				),

				focus: EditorFocusMode.LeaveUnchanged
			);

		editor.UpdateLayout();

		Assert.IsGreaterThan(initialVerticalOffset, editor.TextArea.TextView.VerticalOffset);
		Assert.IsTrue(IsLineVisible(editor, 200), "Expected the selection start line to be scrolled into view.");
	}

	[TestMethod]
	public void ApplyLocation_WithoutFocus_StillScrollsToPreferredDocumentLine()
	{
		TextEditor editor = TestHost.CreateEditor(string.Join("\r\n", Enumerable.Repeat("line", 400)));
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		editor.ScrollToLine(1);
		editor.UpdateLayout();

		double initialVerticalOffset = editor.TextArea.TextView.VerticalOffset;

		Assert.IsFalse(IsLineVisible(editor, 200), "Expected line 200 to be outside the visible range.");

		editor
			.GetCodeEditor()
			.ApplyLocation(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("path.txt"),
					CaretOffset: 0,
					Selection: new TextRange(0, 0),
					PreferredDocumentLine: 200
				),

				focus: EditorFocusMode.LeaveUnchanged
			);

		editor.UpdateLayout();

		Assert.IsGreaterThan(initialVerticalOffset, editor.TextArea.TextView.VerticalOffset);
		Assert.AreEqual(0, editor.CaretOffset);
		Assert.IsTrue(IsLineVisible(editor, 200), "Expected the preferred line to be scrolled into view even without focus.");
	}

	[TestMethod]
	public void ApplyLocation_SelectionStartInsideCrLfInterior_SnapsStartOutOfThePair()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		// The selection start (offset 4) sits between the '\r' and the '\n'; it snaps back to the end
		// of the preceding line, so the selection begins before the terminator instead of inside it.
		editor
			.GetCodeEditor()
			.ApplyLocation(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("path.txt"),
					CaretOffset: 3,
					Selection: new TextRange(4, 3),
					PreferredDocumentLine: null
				)
			);

		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual("\r\nt", editor.SelectedText);
		Assert.AreEqual(3, editor.SelectionStart);
		Assert.AreEqual(3, editor.SelectionLength);
		Assert.AreEqual(3, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLocation_SelectionEndInsideCrLfInterior_SnapsEndOutOfThePair()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		// The selection ends between the '\r' and the '\n'; the snapped end shortens the selection
		// to the preceding line's content.
		editor
			.GetCodeEditor()
			.ApplyLocation(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("path.txt"),
					CaretOffset: 0,
					Selection: new TextRange(0, 4),
					PreferredDocumentLine: null
				)
			);

		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual("one", editor.SelectedText);
		Assert.AreEqual(0, editor.SelectionStart);
		Assert.AreEqual(3, editor.SelectionLength);
		Assert.AreEqual(0, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLocation_SelectionCollapsesWhenTheSnappedEndFallsBeforeTheStart()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		// The selection is the single '\r'; its end snaps out of the pair interior and lands on the
		// snapped start, so the selection collapses at the recorded caret.
		editor
			.GetCodeEditor()
			.ApplyLocation(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("path.txt"),
					CaretOffset: 3,
					Selection: new TextRange(3, 1),
					PreferredDocumentLine: null
				)
			);

		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(0, editor.SelectionLength);
		Assert.AreEqual(3, editor.SelectionStart);
		Assert.AreEqual(3, editor.CaretOffset);
	}

	[TestMethod]
	public void GetWordFromOffset_EditorWithoutDocument_Throws() =>
		Assert.ThrowsExactly<InvalidOperationException>(() => CreateEditorWithoutDocument().GetWordFromOffset(0));

	[TestMethod]
	public void CreateCaretLocation_EditorWithoutDocument_Throws()
	{
		Assert.ThrowsExactly<InvalidOperationException>(() =>
			CreateEditorWithoutDocument().CreateCaretLocation(TestDocumentUris.Of("path.txt"), lineNumber: 1, column: 1)
		);
	}

	[TestMethod]
	public void CreateRangeLocation_EditorWithoutDocument_Throws()
	{
		Assert.ThrowsExactly<InvalidOperationException>(() =>
			CreateEditorWithoutDocument()
				.CreateRangeLocation(documentUri: TestDocumentUris.Of("path.txt"), startLineNumber: 1, startColumn: 1, endLineNumber: 1, endColumn: 2)
		);
	}

	[TestMethod]
	public void ApplyLocation_EditorWithoutDocument_Throws()
	{
		Assert.ThrowsExactly<InvalidOperationException>(() =>
			CreateEditorWithoutDocument()
				.ApplyLocation(
					new NavigationLocation(
						DocumentUri: TestDocumentUris.Of("path.txt"),
						CaretOffset: 0,
						Selection: new TextRange(0, 0),
						PreferredDocumentLine: 1
					)
				)
		);
	}

	[TestMethod]
	public void ApplyLocation_NegativeCaretOffset_ClampsToTheDocumentStart()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		editor
			.GetCodeEditor()
			.ApplyLocation(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("path.txt"),
					CaretOffset: -5,
					Selection: new TextRange(0, 0),
					PreferredDocumentLine: null
				)
			);

		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(0, editor.CaretOffset);
		Assert.AreEqual(0, editor.SelectionStart);
		Assert.AreEqual(0, editor.SelectionLength);
	}

	[TestMethod]
	public void BeginJump_WithoutAnAttachedHistory_ReturnsNull()
	{
		CodeEditor editor = TestHost.CreateEditor("one\r\ntwo").GetCodeEditor();
		Assert.IsNull(editor.BeginJump(TestDocumentUris.Of("jump.txt")));
	}

	[TestMethod]
	public void BeginJump_WithAnAttachedHistory_RecordsTheCaretAndTheSelectionTheJumpLeaves()
	{
		DocumentUri documentUri = TestDocumentUris.Of("jump.txt");

		TextEditor engine = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		CodeEditor editor = engine.GetCodeEditor();

		var history = new NavigationHistory();

		using IDisposable attachment = editor.AttachNavigationHistory(history);

		engine.Select(start: 5, length: 3);

		using (NavigationStep? jump = editor.BeginJump(documentUri))
		{
			Assert.IsNotNull(jump);
			Assert.IsFalse(history.CanGoBack, "A step changes the history only when it completes.");

			jump.Complete();
		}

		Assert.IsTrue(history.CanGoBack);

		using NavigationStep? back = history.BeginBack(
			new NavigationLocation(documentUri, CaretOffset: 0, Selection: new TextRange(0, 0), PreferredDocumentLine: null)
		);

		Assert.AreEqual(
			new NavigationLocation(documentUri, CaretOffset: 8, Selection: new TextRange(5, 3), PreferredDocumentLine: null),
			back?.Target
		);
	}

	[TestMethod]
	public void BeginJump_AStepThatIsDisposedWithoutCompleting_LeavesTheHistoryAsItWas()
	{
		CodeEditor editor = TestHost.CreateEditor("one\r\ntwo").GetCodeEditor();
		var history = new NavigationHistory();

		using IDisposable attachment = editor.AttachNavigationHistory(history);

		using (editor.BeginJump(TestDocumentUris.Of("jump.txt")))
		{
			// The step is pending, so a second jump finds the history busy.
			Assert.IsNull(editor.BeginJump(TestDocumentUris.Of("jump.txt")));
		}

		Assert.IsFalse(history.CanGoBack);
		Assert.IsNotNull(editor.BeginJump(TestDocumentUris.Of("jump.txt")));
	}

	[TestMethod]
	public void BeginJump_ADocumentlessEditor_ReturnsNull()
	{
		CodeEditor editor = CreateEditorWithoutDocument();

		using IDisposable attachment = editor.AttachNavigationHistory(new NavigationHistory());

		Assert.IsNull(editor.BeginJump(TestDocumentUris.Of("jump.txt")));
	}

	[TestMethod]
	public void AttachNavigationHistory_DisposingTheAttachment_DetachesTheHistory()
	{
		CodeEditor editor = TestHost.CreateEditor("one\r\ntwo").GetCodeEditor();

		IDisposable attachment = editor.AttachNavigationHistory(new NavigationHistory());

		Assert.IsNotNull(editor.BeginJump(TestDocumentUris.Of("jump.txt")));

		attachment.Dispose();
		attachment.Dispose();

		Assert.IsNull(editor.BeginJump(TestDocumentUris.Of("jump.txt")));
	}

	[TestMethod]
	public void AttachNavigationHistory_ASecondHistory_ReplacesTheFirstAndTheFirstAttachmentKeepsTheSecond()
	{
		CodeEditor editor = TestHost.CreateEditor("one\r\ntwo").GetCodeEditor();

		var first = new NavigationHistory();
		var second = new NavigationHistory();

		IDisposable firstAttachment = editor.AttachNavigationHistory(first);
		using IDisposable secondAttachment = editor.AttachNavigationHistory(second);

		editor.BeginJump(TestDocumentUris.Of("jump.txt"))?.Complete();

		Assert.IsFalse(first.CanGoBack);
		Assert.IsTrue(second.CanGoBack);

		firstAttachment.Dispose();

		Assert.IsNotNull(editor.BeginJump(TestDocumentUris.Of("jump.txt")), "The first attachment was replaced, so disposing it detaches nothing.");
	}

	[TestMethod]
	public void AttachNavigationHistory_AnotherEditorHasItsOwnAttachment()
	{
		CodeEditor attached = TestHost.CreateEditor("one").GetCodeEditor();
		CodeEditor other = TestHost.CreateEditor("two").GetCodeEditor();

		using IDisposable attachment = attached.AttachNavigationHistory(new NavigationHistory());

		Assert.IsNull(other.BeginJump(TestDocumentUris.Of("jump.txt")));
	}

	[TestMethod]
	public void AttachNavigationHistory_BeginJump_NullArguments_Throw()
	{
		CodeEditor editor = TestHost.CreateEditor("one").GetCodeEditor();

		Assert.ThrowsExactly<ArgumentNullException>(() => CodeEditorNavigationExtensions.AttachNavigationHistory(null!, new NavigationHistory()));
		Assert.ThrowsExactly<ArgumentNullException>(() => editor.AttachNavigationHistory(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => CodeEditorNavigationExtensions.BeginJump(null!, TestDocumentUris.Of("jump.txt")));
		Assert.ThrowsExactly<ArgumentNullException>(() => editor.BeginJump(null!));
	}
}
