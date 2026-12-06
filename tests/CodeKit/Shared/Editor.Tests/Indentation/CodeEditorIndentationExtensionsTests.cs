#if AVALONIA
using Avalonia;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Nickelony.CodeKit.Editor.Indentation;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.Wpf.Indentation;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class CodeEditorIndentationExtensionsTests
{
	private const string SpaceIndented = "function f()\n    if x then\n        print(\"a\tb\")\n    end\nend\n";

	private static string ToTabs(string text) => WhitespaceOperations.ConvertIndentationToTabs(text, 4);

	private static TextEditor CreateEditor(string text)
	{
		TextEditor editor = TestHost.CreateEditor(text);
		editor.Options.IndentationSize = 4;
		editor.Document.UndoStack.ClearAll();

		return editor;
	}

	private static string BigSpaceIndented(int lineCount) => string.Join("\n", Enumerable.Range(1, lineCount).Select(i => "    line " + i));

	[TestMethod]
	public void ConvertIndentationToTabs_ChangesTheLeadingWhitespaceOfEveryIndentedLine()
	{
		TextEditor editor = CreateEditor(SpaceIndented);

		bool changed = editor.GetCodeEditor().ConvertIndentationToTabs().Edits.Count > 0;

		Assert.IsTrue(changed);
		Assert.AreEqual("function f()\n\tif x then\n\t\tprint(\"a\tb\")\n\tend\nend\n", editor.Text);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_UsesTheIndentationSizeOfTheEditor()
	{
		TextEditor editor = CreateEditor("a\n  b\n    c\n");
		editor.Options.IndentationSize = 2;

		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual("a\n\tb\n\t\tc\n", editor.Text);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_MakesTheEditorInsertTabs_EvenWhenNoLineChanges()
	{
		TextEditor editor = CreateEditor("a\nb\n");
		editor.Options.ConvertTabsToSpaces = true;

		bool changed = editor.GetCodeEditor().ConvertIndentationToTabs().Edits.Count > 0;

		Assert.IsFalse(changed);
		Assert.IsFalse(editor.Options.ConvertTabsToSpaces);
	}

	[TestMethod]
	public void ConvertIndentationToSpaces_MakesTheEditorInsertSpaces_EvenWhenNoLineChanges()
	{
		TextEditor editor = CreateEditor("a\n    b\n");
		editor.Options.ConvertTabsToSpaces = false;

		bool changed = editor.GetCodeEditor().ConvertIndentationToSpaces().Edits.Count > 0;

		Assert.IsFalse(changed);
		Assert.IsTrue(editor.Options.ConvertTabsToSpaces);
	}

	[TestMethod]
	public void ConvertIndentationToSpaces_KeepsTheTabsAfterTheFirstCharacter()
	{
		TextEditor editor = CreateEditor("\tprint(\"a\tb\")\t-- note\n");

		editor.GetCodeEditor().ConvertIndentationToSpaces();

		Assert.AreEqual("    print(\"a\tb\")\t-- note\n", editor.Text);
		Assert.IsTrue(editor.Options.ConvertTabsToSpaces);
	}

	[TestMethod]
	public void ResizeIndentation_GivesTheLevelsTheNewSize_AndSetsTheOptions()
	{
		TextEditor editor = CreateEditor("a\n  b\n    c\n   d\n");
		editor.Options.ConvertTabsToSpaces = false;

		bool changed = editor.GetCodeEditor().ResizeIndentation(currentSize: 2, newSize: 3).Edits.Count > 0;

		Assert.IsTrue(changed);
		Assert.AreEqual("a\n   b\n      c\n    d\n", editor.Text);
		Assert.IsTrue(editor.Options.ConvertTabsToSpaces);
		Assert.AreEqual(3, editor.Options.IndentationSize);
	}

	[TestMethod]
	[DataRow(0, 4)]
	[DataRow(2, 0)]
	[DataRow(1001, 4)]
	[DataRow(2, 1001)]
	public void ResizeIndentation_SizeOutsideTheLimits_ThrowsAndChangesNothing(int currentSize, int newSize)
	{
		TextEditor editor = CreateEditor("a\n  b\n");

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => editor.GetCodeEditor().ResizeIndentation(currentSize, newSize));

		Assert.AreEqual("a\n  b\n", editor.Text);
		Assert.AreEqual(4, editor.Options.IndentationSize);
	}

	[TestMethod]
	[DataRow("\n")]
	[DataRow("\r\n")]
	[DataRow("\r")]
	public void ConvertIndentationToTabs_KeepsTheLineTerminators(string terminator)
	{
		string text = SpaceIndented.Replace("\n", terminator, StringComparison.Ordinal);
		TextEditor editor = CreateEditor(text);

		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual(ToTabs(text), editor.Text);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_RaisesOneChange_AndAnOffsetChangeEntryPerChangedLineThatNamesOnlyItsIndentation()
	{
		TextEditor editor = CreateEditor("a\n    b\n        c\n    d\ne\n");
		var entries = new List<(int Offset, int Removed, int Inserted)>();
		int changeCount = 0;

		editor.Document.Changed += (_, e) =>
		{
			changeCount++;
			entries.AddRange(e.OffsetChangeMap.Select(entry => (entry.Offset, entry.RemovalLength, entry.InsertionLength)));
		};

		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual("a\n\tb\n\t\tc\n\td\ne\n", editor.Text);
		Assert.AreEqual(1, changeCount);

		// The entries run from the highest offset to the lowest, and each one replaces the indentation of one line and nothing else.
		Assert.AreSequenceEqual([(18, 4, 1), (8, 8, 2), (2, 4, 1)], entries);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_IsOneUndoStep()
	{
		TextEditor editor = CreateEditor(SpaceIndented);

		editor.GetCodeEditor().ConvertIndentationToTabs();

		editor.Document.UndoStack.Undo();

		Assert.AreEqual(SpaceIndented, editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);

		editor.Document.UndoStack.Redo();

		Assert.AreEqual(ToTabs(SpaceIndented), editor.Text);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_UndoRestoresTheTextButNotTheOptions()
	{
		TextEditor editor = CreateEditor(SpaceIndented);

		editor.GetCodeEditor().ConvertIndentationToTabs();
		editor.Document.UndoStack.Undo();

		Assert.AreEqual(SpaceIndented, editor.Text);
		Assert.IsFalse(editor.Options.ConvertTabsToSpaces);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_AnchorsInTheContentFollowTheirText()
	{
		TextEditor editor = CreateEditor(SpaceIndented);
		string[] markers = ["function", "if x", "print", "end\nend"];

		TextAnchor[] anchors = [.. markers.Select(marker => editor.Document.CreateAnchor(SpaceIndented.IndexOf(marker, StringComparison.Ordinal)))];

		editor.GetCodeEditor().ConvertIndentationToTabs();

		for (int index = 0; index < markers.Length; index++)
			Assert.AreEqual(editor.Text.IndexOf(markers[index], StringComparison.Ordinal), anchors[index].Offset, markers[index]);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_KeepsTheCaretOnItsText()
	{
		TextEditor editor = CreateEditor(SpaceIndented);

		// The caret sits behind the "x" of "if x then".
		editor.CaretOffset = SpaceIndented.IndexOf("x then", StringComparison.Ordinal) + 1;

		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual(editor.Text.IndexOf("x then", StringComparison.Ordinal) + 1, editor.CaretOffset);
	}

	[TestMethod]
	[DataRow(2, 2)]
	[DataRow(3, 4)]
	[DataRow(4, 4)]
	[DataRow(10, 4)]
	public void ConvertIndentationToTabs_CaretInsideAReplacedIndentation_MapsAsTheEngineMapsAnAnchor(int caret, int expected)
	{
		TextEditor editor = CreateEditor("a\n        b\n");

		// The second line starts at 2 and its eight spaces end at 10; they become two tabs, and the engine moves a caret inside
		// them behind the new indentation.
		editor.CaretOffset = caret;

		editor.GetCodeEditor().ConvertIndentationToTabs(caretMode: IndentationCaretMode.Anchored);

		Assert.AreEqual("a\n\t\tb\n", editor.Text);
		Assert.AreEqual(expected, editor.CaretOffset);
		Assert.AreEqual(0, editor.SelectionLength);
	}

	[TestMethod]
	[DataRow(2, 2)]
	[DataRow(3, 2)]
	[DataRow(6, 3)]
	[DataRow(8, 3)]
	[DataRow(10, 4)]
	public void ConvertIndentationToTabs_VisualColumn_CaretInsideAReplacedIndentation_KeepsItsColumn(int caret, int expected)
	{
		TextEditor editor = CreateEditor("a\n        b\n");

		editor.CaretOffset = caret;

		editor.GetCodeEditor().ConvertIndentationToTabs(caretMode: IndentationCaretMode.VisualColumn);

		Assert.AreEqual("a\n\t\tb\n", editor.Text);
		Assert.AreEqual(expected, editor.CaretOffset);
		Assert.AreEqual(0, editor.SelectionLength);
	}

	[TestMethod]
	[DataRow(2, 2)]
	[DataRow(3, 6)]
	[DataRow(4, 10)]
	public void ConvertIndentationToSpaces_VisualColumn_CaretInsideAReplacedIndentation_KeepsItsColumn(int caret, int expected)
	{
		TextEditor editor = CreateEditor("a\n\t\tb\n");

		editor.CaretOffset = caret;

		editor.GetCodeEditor().ConvertIndentationToSpaces(caretMode: IndentationCaretMode.VisualColumn);

		Assert.AreEqual("a\n        b\n", editor.Text);
		Assert.AreEqual(expected, editor.CaretOffset);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_VisualColumn_KeepsTheColumnOfBothSelectionEnds()
	{
		TextEditor editor = CreateEditor("a\n        b\n    c\n");

		// From column 4 of the second line to column 4 of the third.
		editor.Select(6, 10);

		editor.GetCodeEditor().ConvertIndentationToTabs(caretMode: IndentationCaretMode.VisualColumn);

		Assert.AreEqual("a\n\t\tb\n\tc\n", editor.Text);
		Assert.AreEqual(3, editor.SelectionStart);
		Assert.AreEqual(editor.Text.IndexOf('c'), editor.SelectionStart + editor.SelectionLength);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_VisualColumn_KeepsTheCaretAtTheStartOfABackwardsSelection()
	{
		TextEditor editor = CreateEditor("a\n        b\n    c\n");

		editor.Select(6, 10);
		editor.CaretOffset = 6;

		editor.GetCodeEditor().ConvertIndentationToTabs(caretMode: IndentationCaretMode.VisualColumn);

		Assert.AreEqual(editor.SelectionStart, editor.CaretOffset);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_VisualColumn_IsOneUndoStep()
	{
		TextEditor editor = CreateEditor(SpaceIndented);

		editor.GetCodeEditor().ConvertIndentationToTabs(caretMode: IndentationCaretMode.VisualColumn);
		editor.Document.UndoStack.Undo();

		Assert.AreEqual(SpaceIndented, editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_VisualColumn_NoChange_LeavesTheSelectionUntouched()
	{
		TextEditor editor = CreateEditor("a\nb\n");

		editor.Select(1, 2);

		bool changed = editor.GetCodeEditor().ConvertIndentationToTabs(caretMode: IndentationCaretMode.VisualColumn).Edits.Count > 0;

		Assert.IsFalse(changed);
		Assert.AreEqual(1, editor.SelectionStart);
		Assert.AreEqual(2, editor.SelectionLength);
		Assert.IsFalse(editor.Options.ConvertTabsToSpaces);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_VisualColumn_RectangleSelection_StaysARectangle()
	{
		TextEditor editor = CreateEditor("a\n        b\n        c\n");
		TextArea textArea = editor.TextArea;

		textArea.Selection = new RectangleSelection(textArea, new TextViewPosition(2, 6), new TextViewPosition(3, 8));

		editor.GetCodeEditor().ConvertIndentationToTabs(caretMode: IndentationCaretMode.VisualColumn);

		Assert.IsInstanceOfType<RectangleSelection>(textArea.Selection);
	}

	[TestMethod]
	public void ConvertIndentation_VisualColumn_ThroughAnEditTarget_AppliesTheEditToTheTarget()
	{
		TextEditor editor = CreateEditor("a\n        b\n");
		var target = new FakeEditTarget(editor);

		editor.CaretOffset = 6;

		editor.GetCodeEditor().ConvertIndentationToTabs(caretMode: IndentationCaretMode.VisualColumn, editTarget: target);

		Assert.AreEqual("a\n\t\tb\n", editor.Text);
		Assert.AreEqual(3, editor.CaretOffset);
		Assert.HasCount(1, target.Operations.Where(operation => !operation.IsNoOp).ToArray());
	}

	[TestMethod]
	public void ConvertIndentation_AnUnknownCaretMode_Throws()
	{
		TextEditor editor = CreateEditor("a\n    b\n");

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			editor.GetCodeEditor().ConvertIndentationToTabs(caretMode: (IndentationCaretMode)9)
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			editor.GetCodeEditor().ConvertIndentationToSpaces(caretMode: (IndentationCaretMode)9)
		);
	}

	[TestMethod]
	public void ConvertIndentation_AnchoredCaretMode_LeavesTheCaretWhereTheEngineMapsIt()
	{
		TextEditor editor = CreateEditor("a\n        b\n");

		editor.CaretOffset = 6;

		editor.GetCodeEditor().ConvertIndentationToTabs(caretMode: IndentationCaretMode.Anchored);

		Assert.AreEqual(4, editor.CaretOffset);
	}

	[TestMethod]
	public void ConvertIndentation_WithoutACaretMode_KeepsTheVisualColumnOfTheCaret()
	{
		TextEditor editor = CreateEditor("a\n        b\n");

		// Six columns into the eight spaces: a column inside a tab of the new indentation stays before that tab, where the engine
		// would have moved the caret behind the whole indentation.
		editor.CaretOffset = 6;

		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual(3, editor.CaretOffset);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_SelectionThatBeginsAndEndsInsideReplacedIndentations_KeepsTheTextBetweenThem()
	{
		TextEditor editor = CreateEditor("a\n        b\n    c\n");

		// From inside the indentation of the second line to inside the indentation of the third.
		editor.Select(3, 12);

		editor.GetCodeEditor().ConvertIndentationToTabs(caretMode: IndentationCaretMode.Anchored);

		Assert.AreEqual("a\n\t\tb\n\tc\n", editor.Text);
		Assert.AreEqual("b\n", editor.SelectedText);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_KeepsASelectionInsideTheContent()
	{
		TextEditor editor = CreateEditor(SpaceIndented);

		int start = SpaceIndented.IndexOf("x then", StringComparison.Ordinal);
		int end = SpaceIndented.IndexOf("end\nend", StringComparison.Ordinal) + 3;

		editor.Select(start, end - start);

		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual("x then\n\t\tprint(\"a\tb\")\n\tend", editor.SelectedText);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_SelectAll_KeepsEverythingSelected()
	{
		TextEditor editor = CreateEditor(SpaceIndented);

		editor.SelectAll();

		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual(editor.Text, editor.SelectedText);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_SelectedLinesBeginningAtTheirStart_StaySelected()
	{
		TextEditor editor = CreateEditor(SpaceIndented);

		int start = SpaceIndented.IndexOf("    if", StringComparison.Ordinal);
		int end = SpaceIndented.IndexOf("    end", StringComparison.Ordinal);

		editor.Select(start, end - start);

		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual("\tif x then\n\t\tprint(\"a\tb\")\n", editor.SelectedText);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_RectangleSelection_StaysARectangle()
	{
		TextEditor editor = CreateEditor("function f()\n    alpha\n    beta\n    gamma\nend\n");
		TextArea textArea = editor.TextArea;

		textArea.Selection = new RectangleSelection(textArea, new TextViewPosition(2, 6), new TextViewPosition(4, 8));

		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual("function f()\n\talpha\n\tbeta\n\tgamma\nend\n", editor.Text);
		Assert.IsInstanceOfType<RectangleSelection>(textArea.Selection);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_NoChange_LeavesTheDocumentTheUndoStackAndTheSelectionUntouched()
	{
		TextEditor editor = CreateEditor("a\n\tb\n  c\n");
		int changeCount = 0;

		editor.Select(3, 4);
		editor.Document.Changed += (_, _) => changeCount++;

		bool changed = editor.GetCodeEditor().ConvertIndentationToTabs().Edits.Count > 0;

		Assert.IsFalse(changed);
		Assert.AreEqual("a\n\tb\n  c\n", editor.Text);
		Assert.AreEqual(0, changeCount);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
		Assert.AreEqual(3, editor.SelectionStart);
		Assert.AreEqual(4, editor.SelectionLength);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_EmptyDocument_ChangesNothing()
	{
		TextEditor editor = CreateEditor(string.Empty);

		bool changed = editor.GetCodeEditor().ConvertIndentationToTabs().Edits.Count > 0;

		Assert.IsFalse(changed);
		Assert.IsEmpty(editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_WhitespaceOnlyLines_ConvertToo()
	{
		TextEditor editor = CreateEditor("a\n    \nb");

		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual("a\n\t\nb", editor.Text);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_LastLineWithoutATerminator_Converts()
	{
		TextEditor editor = CreateEditor("a\n    b");

		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual("a\n\tb", editor.Text);
	}

	[TestMethod]
	public void ConvertIndentation_NullEditor_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CodeEditorIndentationExtensions.ConvertIndentationToTabs(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => CodeEditorIndentationExtensions.ConvertIndentationToSpaces(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => CodeEditorIndentationExtensions.ResizeIndentation(null!, 2, 4));
		Assert.ThrowsExactly<ArgumentNullException>(() => CodeEditorIndentationExtensions.ApplyDetectedIndentation(null!, true, 4));
	}

	[TestMethod]
	public void ConvertIndentation_EditorWithoutDocument_Throws()
	{
		var editor = new TextEditor { Document = null };

		Assert.ThrowsExactly<InvalidOperationException>(() => editor.GetCodeEditor().ConvertIndentationToTabs());
		Assert.ThrowsExactly<InvalidOperationException>(() => editor.GetCodeEditor().ApplyDetectedIndentation(true, 4));
	}

	[TestMethod]
	public void ConvertIndentationToTabs_WithFakeEditTarget_AppliesOneBatchAndPublishesTheEditorDocument()
	{
		TextEditor editor = CreateEditor(SpaceIndented);
		var target = new FakeEditTarget(editor);

		editor.GetCodeEditor().ConvertIndentationToTabs(editTarget: target);

		Assert.AreEqual(ToTabs(SpaceIndented), editor.Text);
		Assert.AreEqual(editor.Text, target.Text);
		Assert.HasCount(3, target.Operations);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_TargetWithOtherContent_ThrowsAndLeavesTheDocument()
	{
		TextEditor editor = CreateEditor(SpaceIndented);
		var target = new RecordingEditTarget("other");

		Assert.ThrowsExactly<InvalidOperationException>(() => editor.GetCodeEditor().ConvertIndentationToTabs(editTarget: target));

		Assert.AreEqual(SpaceIndented, editor.Text);
		Assert.AreEqual(0, target.ApplyCalls);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_ScrolledEditor_KeepsTheScrollPosition()
	{
		TextEditor editor = TestHost.CreateEditor(BigSpaceIndented(200));
		editor.Options.IndentationSize = 4;

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		editor.Document.UndoStack.ClearAll();

		EditorViewTestHelpers.ScrollAwayFromOrigin(editor);

		Vector scrollBefore = editor.TextArea.TextView.ScrollOffset;

		// Premise: the vertical scroll offset must be genuinely nonzero, or the preservation assertion would be vacuous.
		Assert.IsGreaterThan(0.0, scrollBefore.Y);

		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual(scrollBefore.Y, editor.TextArea.TextView.ScrollOffset.Y, 1.0);
		Assert.StartsWith("\tline 1\n", editor.Text);
	}

	[TestMethod]
	public void ConvertIndentationToTabs_OfThousandsOfLines_RaisesOneChange()
	{
		const int lineCount = 8_000;

		(int changeCount, IReadOnlyList<int> marked) = ConvertAndTrack(lineCount);

		Assert.AreEqual(1, changeCount);
		Assert.HasCount(lineCount, marked);
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public void ConvertIndentationToTabs_OfThousandsOfLines_ScalesWithTheLineCount()
	{
		const int lineCount = 8_000;

		// Four times the lines cost about fourteen times the time, because the change markers of every changed line add to the cost,
		// so the bound allows the square of the lines (sixteen times) and catches a conversion or a tracker that grows faster.
		TestMeasurements.AssertScalingBound(
			smallerWorkload: () => ConvertAndTrack(lineCount / 4),
			largerWorkload: () => ConvertAndTrack(lineCount),
			failureMessageFormat: "The conversion of " + lineCount + " lines took {0}, against {1} for a quarter of them.",
			maxFactor: 30
		);
	}

	private static (int ChangeCount, IReadOnlyList<int> Marked) ConvertAndTrack(int lineCount)
	{
		string text = BigSpaceIndented(lineCount);
		TextEditor editor = CreateEditor(text);

		var tracker = new UnsavedChangesTracker(() => editor.Document);
		int changeCount = 0;

		tracker.SetSavedText(text);

		// The first read attaches the tracker to the document.
		Assert.IsEmpty(tracker.GetMarkedLineNumbers());

		editor.Document.Changed += (_, _) => changeCount++;

		editor.GetCodeEditor().ConvertIndentationToTabs();

		return (changeCount, tracker.GetMarkedLineNumbers());
	}

	[TestMethod]
	public void ApplyDetectedIndentation_SpaceText_SetsTheOptionsAndReturnsWhatTheTextShowed()
	{
		TextEditor editor = CreateEditor("a\n  b\n    c\n  d\ne\n");
		editor.Options.ConvertTabsToSpaces = false;

		IndentationDetection detection = editor.GetCodeEditor().ApplyDetectedIndentation(defaultInsertSpaces: false, defaultSize: 8);

		Assert.AreEqual(new IndentationDetection(InsertSpaces: true, Size: 2, InsertSpacesDetected: true, SizeDetected: true), detection);
		Assert.IsTrue(editor.Options.ConvertTabsToSpaces);
		Assert.AreEqual(2, editor.Options.IndentationSize);
	}

	[TestMethod]
	public void ApplyDetectedIndentation_TabText_SetsTabsAndTheDefaultSize()
	{
		TextEditor editor = CreateEditor("a\n\tb\n\t\tc\n\td\ne\n");

		IndentationDetection detection = editor.GetCodeEditor().ApplyDetectedIndentation(defaultInsertSpaces: true, defaultSize: 3);

		Assert.AreEqual(new IndentationDetection(InsertSpaces: false, Size: 3, InsertSpacesDetected: true, SizeDetected: false), detection);
		Assert.IsFalse(editor.Options.ConvertTabsToSpaces);
		Assert.AreEqual(3, editor.Options.IndentationSize);
	}

	[TestMethod]
	public void ApplyDetectedIndentation_TextThatShowsNothing_AppliesTheDefaults()
	{
		TextEditor editor = CreateEditor("print(1)\n");
		editor.Options.ConvertTabsToSpaces = false;

		IndentationDetection detection = editor.GetCodeEditor().ApplyDetectedIndentation(defaultInsertSpaces: true, defaultSize: 6);

		Assert.IsFalse(detection.InsertSpacesDetected);
		Assert.IsFalse(detection.SizeDetected);
		Assert.IsTrue(editor.Options.ConvertTabsToSpaces);
		Assert.AreEqual(6, editor.Options.IndentationSize);
	}

	[TestMethod]
	public void ApplyDetectedIndentation_ReadsOnlyTheLinesTheDetectorCaps_AndLeavesTheText()
	{
		string unindented = string.Concat(Enumerable.Repeat("x\n", IndentationDetector.MaxScannedLines));
		string indented = "a\n    b\n    c\n        d\n    e\n";

		TextEditor late = CreateEditor(unindented + indented);
		TextEditor early = CreateEditor(indented + unindented);

		IndentationDetection lateDetection = late.GetCodeEditor().ApplyDetectedIndentation(true, 2);
		IndentationDetection earlyDetection = early.GetCodeEditor().ApplyDetectedIndentation(true, 2);

		Assert.IsFalse(lateDetection.SizeDetected);
		Assert.AreEqual(2, late.Options.IndentationSize);
		Assert.IsTrue(earlyDetection.SizeDetected);
		Assert.AreEqual(4, early.Options.IndentationSize);
		Assert.AreEqual(unindented + indented, late.Text);
	}

	[TestMethod]
	public void ApplyDetectedIndentation_OfAHugeDocument_CopiesOnlyTheLinesTheDetectorReads()
	{
		TextEditor editor = CreateEditor(BigSpaceIndented(100_000));

		_ = editor.GetCodeEditor().ApplyDetectedIndentation(true, 4);

		long before = GC.GetAllocatedBytesForCurrentThread();
		_ = editor.GetCodeEditor().ApplyDetectedIndentation(true, 4);
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		// The whole text is about 3.6 MB of UTF-16; the first 10,000 lines are about a tenth of it.
		Assert.IsLessThan(1_000_000L, allocated, "The detection allocated " + allocated + " bytes.");
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(1001)]
	public void ApplyDetectedIndentation_DefaultSizeOutsideTheLimits_Throws(int defaultSize)
	{
		TextEditor editor = CreateEditor("a");
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => editor.GetCodeEditor().ApplyDetectedIndentation(true, defaultSize));
	}

	[TestMethod]
	public void ApplyDetectedIndentation_ThenConvert_RoundTripsThroughTheOptions()
	{
		TextEditor editor = CreateEditor("a\n  b\n    c\n  d\ne\n");

		editor.GetCodeEditor().ApplyDetectedIndentation(true, 4);
		editor.GetCodeEditor().ConvertIndentationToTabs();

		Assert.AreEqual("a\n\tb\n\t\tc\n\td\ne\n", editor.Text);
		Assert.IsFalse(editor.Options.ConvertTabsToSpaces);
	}
}
